namespace Diva2.Core.Main.Trans;

/// <summary>
/// Způsob platby transakce, uložený ve sloupci doPokladny.
/// </summary>
public enum ZpusobPlatby
{
    /// <summary>Transakce bez peněz (lekce, čerpání kreditu)</summary>
    Zadna = 0,
    /// <summary>Hotově do pokladny</summary>
    Hotove = 1,
    Karta = 2,
    /// <summary>Převod na účet nebo platební brána Pays</summary>
    Ucet = 3
}
