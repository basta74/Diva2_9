using Diva2Maui.Models;

namespace Diva2Maui.Controls;

/// <summary>Hlavička nahoře na každé stránce: jméno, provozovatel, kredity, linka a nadpis stránky.</summary>
public partial class IdentityHeader : ContentView
{
    private static int? currentCredits;
    private static int? currentTimeCredits;
    private static int currentInactiveTimeCredits;
    private static event Action? CreditsChanged;

    public static readonly BindableProperty DisplayNameProperty = BindableProperty.Create(
        nameof(DisplayName), typeof(string), typeof(IdentityHeader), string.Empty,
        propertyChanged: (bindable, _, _) => ((IdentityHeader)bindable).OnPropertyChanged(nameof(Initials)));

    public static readonly BindableProperty TenantNameProperty = BindableProperty.Create(
        nameof(TenantName), typeof(string), typeof(IdentityHeader), string.Empty);

    public static readonly BindableProperty TitleProperty = BindableProperty.Create(
        nameof(Title), typeof(string), typeof(IdentityHeader), string.Empty,
        propertyChanged: (bindable, _, _) => ((IdentityHeader)bindable).OnPropertyChanged(nameof(HasTitle)));

    public static readonly BindableProperty ShowBackProperty = BindableProperty.Create(
        nameof(ShowBack), typeof(bool), typeof(IdentityHeader), false);

    public IdentityHeader()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            CreditsChanged -= OnCreditsChanged;
            CreditsChanged += OnCreditsChanged;
            OnCreditsChanged();
        };
        Unloaded += (_, _) => CreditsChanged -= OnCreditsChanged;
    }

    public string DisplayName
    {
        get => (string)GetValue(DisplayNameProperty);
        set => SetValue(DisplayNameProperty, value);
    }

    public string TenantName
    {
        get => (string)GetValue(TenantNameProperty);
        set => SetValue(TenantNameProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public bool ShowBack
    {
        get => (bool)GetValue(ShowBackProperty);
        set => SetValue(ShowBackProperty, value);
    }

    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);
    public bool HasCredits => currentCredits.HasValue;
    public string CreditsText => $"kr: {currentCredits}";
    public bool HasTimeCredits => currentTimeCredits.HasValue;

    /// <summary>Aktivní časové kredity; neaktivované se zobrazí s příponou N (např. „kč: 10N“, „kč: 5 + 10N“).</summary>
    public string TimeCreditsText => currentInactiveTimeCredits switch
    {
        > 0 when currentTimeCredits > 0 => $"kč: {currentTimeCredits} + {currentInactiveTimeCredits}N",
        > 0 => $"kč: {currentInactiveTimeCredits}N",
        _ => $"kč: {currentTimeCredits}"
    };

    /// <summary>Iniciály pro kolečko v hlavičce (první písmena prvních dvou slov jména).</summary>
    public string Initials
    {
        get
        {
            var parts = (DisplayName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var initials = string.Concat(parts.Take(2).Select(part => char.ToUpperInvariant(part[0])));
            return initials.Length == 0 ? "?" : initials;
        }
    }

    /// <summary>
    /// Kredity v hlavičce (kr = kredit, kč = kredit časový, součet za všechny pobočky):
    /// bez časových kreditů jen kr; s časovými vždy kč a kr jen když není nulový.
    /// </summary>
    public static void UpdateCredits(IEnumerable<BranchCreditsInfo>? credits)
    {
        currentCredits = null;
        currentTimeCredits = null;
        currentInactiveTimeCredits = 0;
        var list = credits?.ToList() ?? [];
        if (list.Count > 0)
        {
            var credit = list.Sum(item => item.UnlimitedCredits);
            if (list.Any(item => item.ShowTimeCredits))
            {
                var timeCredits = list.Where(item => item.ShowTimeCredits).SelectMany(item => item.TimeCredits).ToList();
                currentTimeCredits = timeCredits.Where(time => time.IsActive).Sum(time => time.Credits);
                currentInactiveTimeCredits = timeCredits.Where(time => !time.IsActive).Sum(time => time.Credits);
                if (credit != 0)
                {
                    currentCredits = credit;
                }
            }
            else if (list.Any(item => item.ShowUnlimitedCredits))
            {
                currentCredits = credit;
            }
        }
        MainThread.BeginInvokeOnMainThread(() => CreditsChanged?.Invoke());
    }

    private void OnCreditsChanged()
    {
        OnPropertyChanged(nameof(HasCredits));
        OnPropertyChanged(nameof(CreditsText));
        OnPropertyChanged(nameof(HasTimeCredits));
        OnPropertyChanged(nameof(TimeCreditsText));
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        Element? element = this;
        while (element is not null and not Page)
        {
            element = element.Parent;
        }
        if (element is Page page && page.Navigation.NavigationStack.Count > 1)
        {
            await page.Navigation.PopAsync();
        }
    }
}
