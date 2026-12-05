using System.Collections.ObjectModel;
using System.Globalization;

namespace Diva2Maui.Models;
public sealed class LessonInfo
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Lector { get; set; } = "";
    public DateTimeOffset StartsAt { get; set; }
    public int Capacity { get; set; }
    public int Occupied { get; set; }
    public bool IsReservedByCurrentUser { get; set; }
    public string? ReservationStatus { get; set; }
    public bool CanCancelReservation { get; set; }
    public bool CanOfferReservation { get; set; }
    public int LessonTypeId { get; set; }
    public string LessonTypeName { get; set; } = "";
    public bool ShowLessonType { get; set; }
    public bool ShowCapacity { get; set; } = true;
    public bool CanShowParticipants { get; set; }
    public string AvailabilityText { get; set; } = "";
    public bool ShowReservationStatus => !string.IsNullOrWhiteSpace(ReservationStatus);
    public string ReservationStatusText => ReservationStatus == "waitingList" ? "Náhradník" : "Objednáno";
    public Color CardColor => ReservationStatus switch
    {
        "customer" => Color.FromArgb("#DDF5E3"),
        "waitingList" => Color.FromArgb("#FFF0CC"),
        _ => Colors.Transparent
    };
    public string ReservationPossibilityText => ReservationStatus switch
    {
        "customer" => "Jste přihlášen jako zákazník.",
        "waitingList" => "Jste přihlášen jako náhradník.",
        _ when StartsAt.DateTime <= DateTime.Now => "Na tuto hodinu se již nelze přihlásit.",
        _ => "Na tuto hodinu se můžete přihlásit."
    };
    public bool ShowName => !string.IsNullOrWhiteSpace(Name);
    public string DateText => StartsAt.DateTime.ToString("ddd d. M.");
    public string TimeText => StartsAt.DateTime.ToString("HH:mm");
    public string CapacityText => $"Obsazeno {Occupied} z {Capacity}";

    /// <summary>Hlavní text řádku v rozvrhu: typ lekce, jinak název, jinak lektor.</summary>
    public string TitleText => ShowLessonType && !string.IsNullOrWhiteSpace(LessonTypeName) ? LessonTypeName
        : ShowName ? Name : Lector;

    /// <summary>Druhý řádek v rozvrhu: lektor a případně název, pokud není v titulku.</summary>
    public string SubtitleText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Lector) && TitleText != Lector)
            {
                parts.Add(Lector);
            }
            if (ShowName && TitleText != Name)
            {
                parts.Add(Name);
            }
            return string.Join(" · ", parts);
        }
    }

    public bool HasSubtitle => !string.IsNullOrWhiteSpace(SubtitleText);

    public string PillText => ReservationStatus switch
    {
        "customer" => "Objednáno",
        "waitingList" => "Náhradník",
        _ when !ShowCapacity => "",
        _ => AvailabilityText.Replace("Volné: ", "Volno ")
    };

    public bool ShowPill => !string.IsNullOrWhiteSpace(PillText);

    public Color PillBackground => ReservationStatus switch
    {
        "customer" => Color.FromArgb("#E8EFF9"),
        "waitingList" => Color.FromArgb("#FFF3D9"),
        _ when Occupied >= Capacity => Color.FromArgb("#EEF1F5"),
        _ => Color.FromArgb("#E4F4E9")
    };

    public Color PillTextColor => ReservationStatus switch
    {
        "customer" => Color.FromArgb("#315B9D"),
        "waitingList" => Color.FromArgb("#8A5B00"),
        _ when Occupied >= Capacity => Color.FromArgb("#5D6778"),
        _ => Color.FromArgb("#1C7A3E")
    };
}

public sealed class LessonDayGroup : ObservableCollection<LessonInfo>
{
    public DateTime Date { get; }
    public string DateText { get; }

    public LessonDayGroup(DateTime date, IEnumerable<LessonInfo> lessons) : base(lessons)
    {
        Date = date;
        DateText = $"{date.ToString("dddd d. M.", CultureInfo.GetCultureInfo("cs-CZ"))} / {Count}";
    }
}
