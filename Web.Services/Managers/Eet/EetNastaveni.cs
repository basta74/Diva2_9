using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;

namespace Diva2.Services.Managers.Eet;

/// <summary>
/// Nastavení EET jednoho zákazníka (databáze). Soubor:
/// {TenantDataPath}\{databáze}\eet\eet.json, certifikát ve stejné složce.
/// </summary>
public class EetNastaveni
{
    public bool Zapnuto { get; set; }

    /// <summary>playground nebo produkce</summary>
    public string Prostredi { get; set; } = "playground";

    /// <summary>EIČ poplatníka, např. CZ12345678</summary>
    public string Eic { get; set; }

    /// <summary>Název souboru .p12 ve složce eet</summary>
    public string CertifikatSoubor { get; set; }

    public string CertifikatHeslo { get; set; }

    public List<EetPobocka> Pobocky { get; set; } = new();

    public bool JeProdukce => string.Equals(Prostredi, "produkce", System.StringComparison.OrdinalIgnoreCase);

    public EetPobocka GetPobocka(int pobockaId) => Pobocky?.FirstOrDefault(p => p.PobockaId == pobockaId);
}

public class EetPobocka
{
    public int PobockaId { get; set; }

    /// <summary>Číslo evidenční jednotky z DIS+</summary>
    public int IdJednotky { get; set; }

    /// <summary>Označení pokladního zařízení (1-20 znaků)</summary>
    public string IdPokl { get; set; } = "1";
}

/// <summary>
/// Načítá nastavení a certifikát EET ze složky zákazníka. Soubory se načtou znovu,
/// když se změní (podle data poslední změny).
/// </summary>
public class EetNastaveniStore
{
    private readonly string rootPath;
    private readonly ConcurrentDictionary<string, (System.DateTime Stamp, EetNastaveni Value)> nastaveni = new();
    private readonly ConcurrentDictionary<string, (System.DateTime Stamp, X509Certificate2 Value)> certifikaty = new();

    public EetNastaveniStore(IConfiguration configuration)
    {
        rootPath = configuration["TenantDataPath"];
    }

    public string GetSlozka(string databaze)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || string.IsNullOrWhiteSpace(databaze))
        {
            return null;
        }
        return Path.Combine(rootPath, databaze, "eet");
    }

    /// <summary>Vrátí nastavení, nebo null když soubor neexistuje.</summary>
    public EetNastaveni Load(string databaze)
    {
        var slozka = GetSlozka(databaze);
        if (slozka == null)
        {
            return null;
        }
        var soubor = Path.Combine(slozka, "eet.json");
        if (!File.Exists(soubor))
        {
            return null;
        }
        var stamp = File.GetLastWriteTimeUtc(soubor);
        if (nastaveni.TryGetValue(soubor, out var cached) && cached.Stamp == stamp)
        {
            return cached.Value;
        }
        var value = JsonConvert.DeserializeObject<EetNastaveni>(File.ReadAllText(soubor));
        nastaveni[soubor] = (stamp, value);
        return value;
    }

    public X509Certificate2 LoadCertifikat(string databaze, EetNastaveni n)
    {
        var slozka = GetSlozka(databaze);
        if (slozka == null || string.IsNullOrWhiteSpace(n?.CertifikatSoubor))
        {
            throw new FileNotFoundException("Neni nastaven certifikat EET");
        }
        var soubor = Path.Combine(slozka, n.CertifikatSoubor);
        var stamp = File.GetLastWriteTimeUtc(soubor);
        if (certifikaty.TryGetValue(soubor, out var cached) && cached.Stamp == stamp)
        {
            return cached.Value;
        }
        var cert = X509CertificateLoader.LoadPkcs12FromFile(soubor, n.CertifikatHeslo, X509KeyStorageFlags.EphemeralKeySet);
        certifikaty[soubor] = (stamp, cert);
        return cert;
    }
}
