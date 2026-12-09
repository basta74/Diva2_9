namespace Diva2.Core.Model.Money;

/// <summary>
/// Jeden řádek přehledu tržeb (den nebo měsíc) rozdělený podle způsobu platby.
/// </summary>
public class TrzbaRadek
{
    /// <summary>Den (yyyy-MM-dd) nebo měsíc (yyyy-MM)</summary>
    public string Datum { get; set; }

    public int Hotove { get; set; }

    public int Karta { get; set; }

    /// <summary>Převod na účet a platební brána Pays</summary>
    public int Ucet { get; set; }

    /// <summary>Transakce bez způsobu platby (doPokladny = 0, ZBanky = 0)</summary>
    public int Ostatni { get; set; }

    public int Celkem => Hotove + Karta + Ucet + Ostatni;

    /// <summary>Hotově + kartou, tedy částka, která jde do EET</summary>
    public int Eet => Hotove + Karta;
}
