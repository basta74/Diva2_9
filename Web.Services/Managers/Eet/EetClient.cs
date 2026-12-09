using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Diva2.Core.Main.Eet;

namespace Diva2.Services.Managers.Eet;

public class EetOdpoved
{
    public string Uuid { get; set; }
    public string Pok { get; set; }
    public int? KodChyby { get; set; }
    public string Chyba { get; set; }
    public string Varovani { get; set; }
    public DateTime? Prijato { get; set; }

    /// <summary>Bez odpovědi nebo dočasná chyba (-1) - poslat znovu</summary>
    public bool Docasna { get; set; }
}

/// <summary>
/// Odeslání datové zprávy EET 2.0 (SOAP v4, podpis WS-Security RSA-SHA256, exc-c14n).
/// </summary>
public static class EetClient
{
    public const string PlaygroundUrl = "https://pg.trzbyeet.gov.cz/eet/services/EETServiceSOAP/v4";
    public const string ProdukceUrl = "https://trzbyeet.gov.cz/eet/services/EETServiceSOAP/v4";

    private const string SoapNs = "http://schemas.xmlsoap.org/soap/envelope/";
    private const string EetNs = "http://fs.gov.cz/eet/schema/v4";
    private const string WsseNs = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
    private const string WsuNs = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
    private const string Base64Type = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary";
    private const string X509Type = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-x509-token-profile-1.0#X509v3";
    private const string Sha256Digest = "http://www.w3.org/2001/04/xmlenc#sha256";

    private static readonly HttpClient http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

    private static readonly TimeZoneInfo praha = FindPraha();

    private static TimeZoneInfo FindPraha()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague"); }
        catch { return TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time"); }
    }

    /// <summary>Místní čas Prahy ve tvaru 2027-01-09T16:45:36+01:00</summary>
    public static string FormatDatum(DateTime mistni)
    {
        var offset = praha.GetUtcOffset(DateTime.SpecifyKind(mistni, DateTimeKind.Unspecified));
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        return mistni.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)
            + sign + offset.Duration().ToString("hh\\:mm", CultureInfo.InvariantCulture);
    }

    public static DateTime TedPraha() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, praha);

    public static string FormatCastka(decimal castka) => castka.ToString("0.00", CultureInfo.InvariantCulture);

    public static async Task<EetOdpoved> OdeslatAsync(EetTrzba t, bool prvniZaslani, X509Certificate2 cert,
        bool produkce, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var uuid = Guid.NewGuid().ToString();
        var xml = SestavPodepsanouZpravu(t, uuid, prvniZaslani, cert);
        var odpoved = new EetOdpoved { Uuid = uuid };

        using var request = new HttpRequestMessage(HttpMethod.Post, produkce ? ProdukceUrl : PlaygroundUrl)
        {
            Content = new StringContent(xml, new UTF8Encoding(false), "text/xml")
        };
        request.Headers.Add("SOAPAction", "\"http://fs.gov.cz/eet/OdeslaniTrzby\"");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        string body;
        try
        {
            using var response = await http.SendAsync(request, cts.Token);
            body = await response.Content.ReadAsStringAsync(cts.Token);
            if (response.Headers.TryGetValues("X-Global-Transaction-Id", out var ids))
            {
                odpoved.Varovani = "X-Global-Transaction-Id: " + ids.FirstOrDefault();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException)
        {
            odpoved.Docasna = true;
            odpoved.Chyba = ex is HttpRequestException ? "Spojeni s EET selhalo: " + ex.Message : "EET neodpovedelo vcas";
            return odpoved;
        }

        PrectiOdpoved(body, odpoved);
        return odpoved;
    }

    private static void PrectiOdpoved(string body, EetOdpoved odpoved)
    {
        var doc = new XmlDocument();
        try
        {
            doc.LoadXml(body);
        }
        catch (XmlException)
        {
            odpoved.Docasna = true;
            odpoved.Chyba = "Neplatna odpoved EET";
            return;
        }

        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("eet", EetNs);
        ns.AddNamespace("soap", SoapNs);

        var potvrzeni = doc.SelectSingleNode("//eet:Odpoved/eet:Potvrzeni", ns) as XmlElement;
        var chyba = doc.SelectSingleNode("//eet:Odpoved/eet:Chyba", ns) as XmlElement;
        var hlavicka = doc.SelectSingleNode("//eet:Odpoved/eet:Hlavicka", ns) as XmlElement;
        var varovani = doc.SelectNodes("//eet:Odpoved/eet:Varovani", ns);

        if (varovani != null && varovani.Count > 0)
        {
            var texty = varovani.Cast<XmlElement>().Select(v => $"{v.GetAttribute("kod_varov")}: {v.InnerText.Trim()}");
            odpoved.Varovani = string.Join("; ", texty) + (odpoved.Varovani != null ? "; " + odpoved.Varovani : "");
        }

        if (potvrzeni != null)
        {
            odpoved.Pok = potvrzeni.GetAttribute("pok");
            var prijato = hlavicka?.GetAttribute("dat_prij");
            if (!string.IsNullOrEmpty(prijato) && DateTimeOffset.TryParse(prijato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                odpoved.Prijato = TimeZoneInfo.ConvertTimeFromUtc(dt.UtcDateTime, praha);
            }
            return;
        }

        if (chyba != null)
        {
            int.TryParse(chyba.GetAttribute("kod"), out var kod);
            odpoved.KodChyby = kod;
            odpoved.Chyba = chyba.InnerText.Trim();
            odpoved.Docasna = kod == -1;
            return;
        }

        var fault = doc.SelectSingleNode("//soap:Fault/faultstring", ns);
        odpoved.Docasna = true;
        odpoved.Chyba = fault != null ? "SOAP fault: " + fault.InnerText.Trim() : "Neznama odpoved EET";
    }

    /// <summary>Sestaví SOAP obálku s e-tržbou a podepíše element Body.</summary>
    public static string SestavPodepsanouZpravu(EetTrzba t, string uuid, bool prvniZaslani, X509Certificate2 cert)
    {
        var doc = new XmlDocument { PreserveWhitespace = true };
        var envelope = doc.CreateElement("soapenv", "Envelope", SoapNs);
        envelope.SetAttribute("xmlns:v4", EetNs);
        doc.AppendChild(envelope);

        var header = doc.CreateElement("soapenv", "Header", SoapNs);
        envelope.AppendChild(header);
        var security = doc.CreateElement("wsse", "Security", WsseNs);
        security.SetAttribute("xmlns:wsu", WsuNs);
        header.AppendChild(security);

        var tokenId = "X509-" + Guid.NewGuid().ToString("N");
        var token = doc.CreateElement("wsse", "BinarySecurityToken", WsseNs);
        token.SetAttribute("EncodingType", Base64Type);
        token.SetAttribute("ValueType", X509Type);
        token.SetAttribute("Id", WsuNs, tokenId);
        token.InnerText = Convert.ToBase64String(cert.RawData);
        security.AppendChild(token);

        var bodyId = "id-" + Guid.NewGuid().ToString("N");
        var body = doc.CreateElement("soapenv", "Body", SoapNs);
        body.SetAttribute("xmlns:wsu", WsuNs);
        body.SetAttribute("Id", WsuNs, bodyId);
        envelope.AppendChild(body);

        var trzba = doc.CreateElement("v4", "Trzba", EetNs);
        body.AppendChild(trzba);

        var hlavicka = doc.CreateElement("v4", "Hlavicka", EetNs);
        hlavicka.SetAttribute("uuid_zpravy", uuid);
        hlavicka.SetAttribute("dat_odesl", FormatDatum(TedPraha()));
        hlavicka.SetAttribute("prvni_zaslani", prvniZaslani ? "true" : "false");
        trzba.AppendChild(hlavicka);

        var data = doc.CreateElement("v4", "Data", EetNs);
        data.SetAttribute("eic_popl", t.Eic);
        data.SetAttribute("id_jednotky", t.IdJednotky.ToString(CultureInfo.InvariantCulture));
        data.SetAttribute("id_pokl", t.IdPokl);
        data.SetAttribute("porad_cis", t.PoradCis);
        data.SetAttribute("dat_trzby", FormatDatum(t.DatTrzby));
        data.SetAttribute("celk_trzba", FormatCastka(t.CelkTrzba));
        if (t.UrcenoCerpZuct.HasValue)
        {
            data.SetAttribute("urceno_cerp_zuct", FormatCastka(t.UrcenoCerpZuct.Value));
        }
        if (t.CerpZuct.HasValue)
        {
            data.SetAttribute("cerp_zuct", FormatCastka(t.CerpZuct.Value));
        }
        trzba.AppendChild(data);

        using var rsa = cert.GetRSAPrivateKey() ?? throw new CryptographicException("Certifikat EET nema privatni klic RSA");

        var signed = new WsuSignedXml(doc) { SigningKey = rsa };
        signed.SignedInfo.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        // stejne jako vzorova zprava MF (InclusiveNamespaces)
        ((XmlDsigExcC14NTransform)signed.SignedInfo.CanonicalizationMethodObject).InclusiveNamespacesPrefixList = "soapenv v4";
        signed.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;

        var reference = new Reference("#" + bodyId) { DigestMethod = Sha256Digest };
        reference.AddTransform(new XmlDsigExcC14NTransform("v4"));
        signed.AddReference(reference);

        var str = doc.CreateElement("wsse", "SecurityTokenReference", WsseNs);
        var strRef = doc.CreateElement("wsse", "Reference", WsseNs);
        strRef.SetAttribute("URI", "#" + tokenId);
        strRef.SetAttribute("ValueType", X509Type);
        str.AppendChild(strRef);
        var keyInfo = new KeyInfo();
        keyInfo.AddClause(new KeyInfoNode(str));
        signed.KeyInfo = keyInfo;

        signed.ComputeSignature();
        security.AppendChild(doc.ImportNode(signed.GetXml(), true));

        return doc.OuterXml;
    }

    /// <summary>SignedXml, který najde i element podle atributu wsu:Id.</summary>
    private sealed class WsuSignedXml : SignedXml
    {
        public WsuSignedXml(XmlDocument doc) : base(doc) { }

        public override XmlElement GetIdElement(XmlDocument document, string idValue)
        {
            var element = base.GetIdElement(document, idValue);
            if (element != null)
            {
                return element;
            }
            foreach (XmlElement e in document.GetElementsByTagName("*"))
            {
                if (e.GetAttribute("Id", WsuNs) == idValue)
                {
                    return e;
                }
            }
            return null;
        }
    }
}
