using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Diva2.Core.Main.Eet;
using Diva2.Core.Main.Trans;
using Diva2.Data;
using Diva2.Data.Infrastructure;

namespace Diva2.Services.Managers.Eet;

public class EetVysledek
{
    /// <summary>EET je pro zákazníka zapnuté a tržba se evidovala</summary>
    public bool Evidovano { get; set; }

    public EetTrzba Trzba { get; set; }

    /// <summary>Text pro obsluhu</summary>
    public string Zprava { get; set; }

    public bool JeChyba { get; set; }
}

public interface I_EetService
{
    /// <summary>
    /// Zaeviduje nákup kreditu hotově / kartou z formuláře Vkládání kreditu.
    /// Kladná částka = nabití kreditu (urceno_cerp_zuct), záporná = storno.
    /// </summary>
    EetVysledek ZaevidujNakupKreditu(UserTransakce transakce, int pobockaId);

    /// <summary>
    /// Storno časového kreditu (záporná částka). Odešle se jen tehdy, když se do EET
    /// evidoval i původní nákup - storno platby na účet do EET nepatří.
    /// </summary>
    EetVysledek ZaevidujStornoKreditu(UserTransakce storno, int puvodniPlatbaId, DateTime puvodniNakup, int pobockaId);

    /// <summary>
    /// Kontrola nastavení EET pro pobočku. Vrátí null, když je vše v pořádku,
    /// jinak text pro obsluhu, proč se tržba do EET neodešle.
    /// </summary>
    string ChybaNastaveni(int pobockaId);
}

public class EetService : I_EetService
{
    /// <summary>Mezní doba odezvy při platbě (zákon: nejméně 2 s)</summary>
    public static readonly TimeSpan TimeoutPriPlatbe = TimeSpan.FromSeconds(4);

    private readonly IRepository<EetTrzba> repTrzba;
    private readonly IRepository<UserTransakce> repTrans;
    private readonly IDomainService domainService;
    private readonly EetNastaveniStore store;

    public EetService(IRepository<EetTrzba> repTrzba, IRepository<UserTransakce> repTrans, IDomainService domainService, EetNastaveniStore store)
    {
        this.repTrzba = repTrzba;
        this.repTrans = repTrans;
        this.domainService = domainService;
        this.store = store;
    }

    /// <summary>EET je v eet.json záměrně vypnuté (zákazník EET nepoužívá)</summary>
    public const string ChybaVypnuto = "EET je v nastavení vypnuté.";

    public string ChybaNastaveni(int pobockaId)
    {
        var databaze = domainService.Domain?.db;
        EetNastaveni n;
        try
        {
            n = store.Load(databaze);
        }
        catch (Exception ex)
        {
            return "Soubor eet.json nejde načíst (" + ex.Message + ").";
        }

        if (n == null)
        {
            return "EET není nastaveno (chybí soubor eet.json).";
        }
        if (!n.Zapnuto)
        {
            return ChybaVypnuto;
        }
        if (string.IsNullOrWhiteSpace(n.Eic))
        {
            return "V nastavení EET chybí EIČ.";
        }
        var pobocka = n.GetPobocka(pobockaId);
        if (pobocka == null || pobocka.IdJednotky <= 0)
        {
            return "Pobočka nemá v nastavení EET číslo provozovny.";
        }
        try
        {
            store.LoadCertifikat(databaze, n);
        }
        catch (Exception ex)
        {
            return "Certifikát EET nejde načíst (" + ex.Message + ").";
        }
        return null;
    }

    private EetNastaveni LoadBezpecne(string databaze)
    {
        try
        {
            return store.Load(databaze);
        }
        catch
        {
            // poskozeny eet.json nesmi shodit ulozenou platbu
            return null;
        }
    }

    public EetVysledek ZaevidujStornoKreditu(UserTransakce storno, int puvodniPlatbaId, DateTime puvodniNakup, int pobockaId)
    {
        var n = LoadBezpecne(domainService.Domain?.db);
        if (n == null || !n.Zapnuto)
        {
            return new EetVysledek { Evidovano = false };
        }

        // původní nákup: poslední kladná transakce stejného uživatele a platby do vzniku kreditu
        var doCasu = puvodniNakup.AddMinutes(1);
        var puvodniId = repTrans.Table
            .Where(d => d.UserId == storno.UserId && d.PlatbaId == puvodniPlatbaId && d.Castka > 0 && d.Timestamp <= doCasu)
            .OrderByDescending(d => d.Timestamp)
            .Select(d => d.Id)
            .FirstOrDefault();
        var bylVEet = puvodniId > 0 && repTrzba.Table.Any(d => d.TransakceId == puvodniId && d.Stav != EetStav.Chyba);
        if (!bylVEet)
        {
            return new EetVysledek { Evidovano = false };
        }

        return ZaevidujNakupKreditu(storno, pobockaId);
    }

    public EetVysledek ZaevidujNakupKreditu(UserTransakce transakce, int pobockaId)
    {
        var databaze = domainService.Domain?.db;
        var n = LoadBezpecne(databaze);
        if (n == null || !n.Zapnuto)
        {
            return new EetVysledek { Evidovano = false };
        }

        var castka = transakce.Castka ?? 0;
        if (castka == 0)
        {
            return new EetVysledek { Evidovano = false };
        }

        var pobocka = n.GetPobocka(pobockaId);
        if (pobocka == null || pobocka.IdJednotky <= 0 || string.IsNullOrWhiteSpace(n.Eic))
        {
            return new EetVysledek
            {
                Evidovano = false,
                JeChyba = true,
                Zprava = "EET: pobočka nemá v nastavení EET vyplněné EIČ nebo číslo provozovny, tržba se neodeslala."
            };
        }

        var t = new EetTrzba
        {
            TransakceId = transakce.Id,
            UserId = transakce.UserId,
            PobockaId = pobockaId,
            Eic = n.Eic.Trim(),
            IdJednotky = pobocka.IdJednotky,
            IdPokl = string.IsNullOrWhiteSpace(pobocka.IdPokl) ? "1" : pobocka.IdPokl.Trim(),
            PoradCis = transakce.Id.ToString(),
            DatTrzby = EetClient.TedPraha(),
            CelkTrzba = castka,
            // nabití kreditu = platba určená k následnému čerpání; storno jen zápornou celkovou částkou
            UrcenoCerpZuct = castka > 0 ? castka : null,
            Prostredi = n.JeProdukce ? "produkce" : "playground",
            Stav = EetStav.Ceka,
            CreatedAt = DateTime.Now
        };
        repTrzba.Insert(t);

        try
        {
            var cert = store.LoadCertifikat(databaze, n);
            EetOdesilac.OdeslatAsync(t, cert, n.JeProdukce, TimeoutPriPlatbe).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            // certifikat / podpis - zustava cekat, zkusi se znovu na pozadi
            t.Attempts++;
            t.LastAttemptAt = DateTime.Now;
            t.Error = "Chyba pred odeslanim: " + ex.Message;
        }
        repTrzba.Update(t);

        return new EetVysledek
        {
            Evidovano = true,
            Trzba = t,
            JeChyba = t.Stav != EetStav.Odeslano,
            Zprava = t.Stav switch
            {
                EetStav.Odeslano => $"EET: odesláno, POK {t.Pok}" + (t.Prostredi == "playground" ? " (testovací prostředí)" : ""),
                EetStav.Chyba => $"EET: tržbu odmítlo ({t.KodChyby}: {t.Error}). Zkontrolujte nastavení EET.",
                _ => $"EET: zatím neodesláno ({t.Error}). Odešle se automaticky znovu."
            }
        };
    }
}

/// <summary>Jeden pokus o odeslání a zápis výsledku do EetTrzba (bez uložení).</summary>
public static class EetOdesilac
{
    public static async Task OdeslatAsync(EetTrzba t, System.Security.Cryptography.X509Certificates.X509Certificate2 cert,
        bool produkce, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var prvni = t.Attempts == 0;
        var odpoved = await EetClient.OdeslatAsync(t, prvni, cert, produkce, timeout, cancellationToken);

        t.Attempts++;
        t.LastAttemptAt = DateTime.Now;
        t.Uuid = odpoved.Uuid;
        t.Varovani = odpoved.Varovani;

        if (!string.IsNullOrEmpty(odpoved.Pok))
        {
            t.Stav = EetStav.Odeslano;
            t.Pok = odpoved.Pok;
            t.PrijatoAt = odpoved.Prijato;
            t.KodChyby = null;
            t.Error = null;
        }
        else
        {
            t.Stav = odpoved.Docasna ? EetStav.Ceka : EetStav.Chyba;
            t.KodChyby = odpoved.KodChyby;
            t.Error = odpoved.Chyba;
        }
    }
}
