using System;

namespace Diva2.Core.Main.Eet;

public enum EetStav
{
    /// <summary>Ještě neodesláno nebo bez odpovědi - odešle se znovu na pozadí</summary>
    Ceka = 0,
    /// <summary>Přijato, máme POK</summary>
    Odeslano = 1,
    /// <summary>EET zprávu odmítlo (chyba dat, podpisu...) - znovu se neodesílá</summary>
    Chyba = 2
}

/// <summary>
/// Jedna evidovaná tržba EET. Údaje oblasti Data se uloží při vzniku a při
/// opakovaném odeslání se nemění (mění se jen UUID a datum odeslání).
/// </summary>
public class EetTrzba : BaseEntity
{
    /// <summary>spin_user_transakce.ID</summary>
    public int TransakceId { get; set; }

    public int UserId { get; set; }

    public int PobockaId { get; set; }

    // ---- oblast Data ----
    public string Eic { get; set; }

    public int IdJednotky { get; set; }

    public string IdPokl { get; set; }

    public string PoradCis { get; set; }

    /// <summary>Místní čas (Praha), do zprávy se doplní časová zóna</summary>
    public DateTime DatTrzby { get; set; }

    public decimal CelkTrzba { get; set; }

    public decimal? UrcenoCerpZuct { get; set; }

    public decimal? CerpZuct { get; set; }

    // ---- stav odeslání ----
    /// <summary>playground nebo produkce</summary>
    public string Prostredi { get; set; }

    public EetStav Stav { get; set; }

    /// <summary>Potvrzovací kód (39 znaků)</summary>
    public string Pok { get; set; }

    /// <summary>UUID posledního pokusu o odeslání</summary>
    public string Uuid { get; set; }

    public int Attempts { get; set; }

    public int? KodChyby { get; set; }

    public string Error { get; set; }

    public string Varovani { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? LastAttemptAt { get; set; }

    /// <summary>Datum přijetí z potvrzení EET</summary>
    public DateTime? PrijatoAt { get; set; }
}
