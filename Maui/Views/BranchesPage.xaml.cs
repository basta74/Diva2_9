using System.Collections.ObjectModel;
using Diva2Maui.Models;
using Diva2Maui.Services;

namespace Diva2Maui.Views;

public partial class BranchesPage : ContentPage
{
    private readonly Diva2ApiClient apiClient;
    private readonly Action<string>? setTabTitle;
    private readonly ObservableCollection<LessonDayGroup> days = [];
    private readonly List<Border> branchTabs = [];
    private bool loaded;
    private int loadedReservationVersion = -1;
    private BranchInfo? selectedBranch;
    private int selectedBranchIndex;

    public BranchesPage(Diva2ApiClient apiClient, string displayName, Action<string>? setTabTitle = null)
    {
        InitializeComponent();
        IdentityHeader.DisplayName = displayName;
        IdentityHeader.TenantName = apiClient.SelectedTenant?.Name ?? string.Empty;
        Shell.SetNavBarIsVisible(this, false);
        this.apiClient = apiClient;
        this.setTabTitle = setTabTitle;
        LessonsView.ItemsSource = days;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (loaded)
        {
            if (loadedReservationVersion != apiClient.ReservationVersion && apiClient.Data.Timestamp is not null)
            {
                await RefreshSynchronizedDataAsync();
                return;
            }
            if (loadedReservationVersion != apiClient.ReservationVersion && selectedBranch is not null)
            {
                await SelectBranchAsync(selectedBranch, selectedBranchIndex);
            }

            return;
        }
        loaded = true;
        try
        {
            var branches = FilterBranches(await apiClient.GetBranchesAsync());
            CreateTabs(branches);
            if (branches.Count > 0)
            {
                await SelectBranchAsync(branches[0], 0);
            }
            else
            {
                EmptyText.Text = "Nejsou dostupné žádné pobočky.";
            }
        }
        catch (Exception ex)
        {
            EmptyText.Text = "Pobočky se nepodařilo načíst.";
            await DisplayAlertAsync("Chyba připojení", ex.Message, "OK");
        }
    }

    public async Task RefreshSynchronizedDataAsync()
    {
        var branches = FilterBranches(apiClient.Data.Branches);
        var selectedId = selectedBranch?.Id;
        CreateTabs(branches);
        loaded = true;
        var index = branches.FindIndex(branch => branch.Id == selectedId);
        if (branches.Count > 0)
        {
            index = Math.Max(0, index);
            await SelectBranchAsync(branches[index], index, useSnapshot: true);
        }
        else
        {
            days.Clear();
            selectedBranch = null;
            EmptyText.Text = "Nejsou dostupné žádné pobočky.";
        }
    }

    internal static List<BranchInfo> FilterBranches(IEnumerable<BranchInfo> branches) => branches
        .Where(branch => !branch.Name.Contains("video", StringComparison.OrdinalIgnoreCase))
        .Take(3).ToList();

    private static Color Resource(string key) => (Color)Application.Current!.Resources[key];

    /// <summary>Přepínač poboček; s jedinou pobočkou se skryje a záložka se jmenuje Rozvrh.</summary>
    private void CreateTabs(IReadOnlyList<BranchInfo> branches)
    {
        BranchTabs.Clear();
        BranchTabs.ColumnDefinitions.Clear();
        branchTabs.Clear();
        BranchSegment.IsVisible = branches.Count > 1;
        var title = branches.Count == 1 ? "Rozvrh" : "Lekce";
        IdentityHeader.Title = title;
        setTabTitle?.Invoke(title);
        for (var index = 0; index < branches.Count; index++)
        {
            BranchTabs.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var branch = branches[index];
            var branchIndex = index;
            var tab = new Border
            {
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                StrokeThickness = 0,
                Padding = new Thickness(8, 9),
                Content = new Label
                {
                    Text = branch.Name,
                    FontSize = 14,
                    HorizontalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.TailTruncation
                }
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await SelectBranchAsync(branch, branchIndex);
            tab.GestureRecognizers.Add(tap);
            Grid.SetColumn(tab, index);
            BranchTabs.Add(tab);
            branchTabs.Add(tab);
        }
    }

    private void HighlightBranchTab(int index)
    {
        for (var i = 0; i < branchTabs.Count; i++)
        {
            var selected = i == index;
            var tab = branchTabs[i];
            tab.BackgroundColor = selected ? Colors.White : Colors.Transparent;
            if (tab.Content is Label label)
            {
                label.FontFamily = selected ? "OpenSansSemibold" : "OpenSansRegular";
                label.TextColor = Resource(selected ? "TextPrimary" : "TextSecondary");
            }
        }
    }

    private async Task SelectBranchAsync(BranchInfo branch, int index, bool useSnapshot = false)
    {
        selectedBranch = branch;
        selectedBranchIndex = index;
        HighlightBranchTab(index);
        days.Clear();
        EmptyText.Text = "Načítám…";
        LoadingIndicator.IsVisible = LoadingIndicator.IsRunning = true;
        try
        {
            var configuration = useSnapshot ? apiClient.Data.BranchConfigurations[branch.Id]
                : await apiClient.GetBranchConfigurationAsync(branch.Id);
            var lessonTypes = configuration.LessonTypes.ToDictionary(type => type.Id);
            var showCapacity = configuration.IsEnabled("rozvrhUkazPocet");
            var showLessonType = configuration.IsEnabled("rozvrhUkazTyp");
            var showParticipants = configuration.IsEnabled("lekceUkazZakazniky");
            var availabilityLimit = configuration.GetInt("lekceUkazLimitOd", 1);
            var showTotalCapacity = configuration.IsEnabled("public_rozvrh_ukaz_kapacitu");
            var lessons = await apiClient.GetLessonsAsync(branch.Id);
            var reservationStatuses = (useSnapshot ? apiClient.Data.Reservations : await apiClient.GetMyReservationsAsync())
                .Where(item => item.BranchId == branch.Id)
                .GroupBy(item => item.LessonId)
                .ToDictionary(group => group.Key, group => group.First());
            foreach (var lesson in lessons)
            {
                lesson.BranchId = branch.Id;
                var reservation = reservationStatuses.GetValueOrDefault(lesson.Id);
                lesson.ReservationStatus = reservation?.ReservationStatus;
                lesson.IsReservedByCurrentUser = reservation is not null;
                lesson.CanCancelReservation = reservation?.CanCancel == true;
                lesson.CanOfferReservation = reservation?.CanOffer == true;
                lesson.ShowCapacity = showCapacity;
                lesson.CanShowParticipants = showParticipants;
                lesson.AvailabilityText = CreateAvailabilityText(lesson, availabilityLimit, showTotalCapacity);
                lesson.ShowLessonType = showLessonType && lessonTypes.ContainsKey(lesson.LessonTypeId);
                lesson.LessonTypeName = lessonTypes.TryGetValue(lesson.LessonTypeId, out var type) ? type.Name : "";
            }
#if DEBUG
            System.Diagnostics.Debug.WriteLine($"DIVA2 MAUI pobočka {branch.Id}: API objednávky {reservationStatuses.Count}, podbarvené lekce {lessons.Count(item => item.ReservationStatus is not null)}");
            var debugReservations = (await apiClient.GetMyReservationsAsync()).Where(item => item.BranchId == branch.Id).ToList();
            foreach (var reservation in debugReservations)
            {
                var matchedLesson = lessons.FirstOrDefault(item => item.Id == reservation.LessonId);
                System.Diagnostics.Debug.WriteLine(
                    $"DIVA2 MATCH branch={reservation.BranchId} lesson={reservation.LessonId} " +
                    $"objednávka='{reservation.LessonName}' {reservation.StartsAt:O} -> " +
                    (matchedLesson is null
                        ? "LEKCE NENALEZENA"
                        : $"lekce='{matchedLesson.Name}' {matchedLesson.StartsAt:O}"));
            }
#endif
            if (!ReferenceEquals(selectedBranch, branch))
            {
                return;
            }
            foreach (var group in lessons.OrderBy(lesson => lesson.StartsAt).GroupBy(lesson => lesson.StartsAt.DateTime.Date))
            {
                days.Add(new LessonDayGroup(group.Key, group));
            }
            EmptyText.Text = days.Count == 0 ? "Nejsou vypsané žádné budoucí hodiny." : "";
            loadedReservationVersion = apiClient.ReservationVersion;
        }
        catch (Exception ex)
        {
            EmptyText.Text = "Rozvrh se nepodařilo načíst.";
            await DisplayAlertAsync("Chyba připojení", ex.Message, "OK");
        }
        finally { LoadingIndicator.IsRunning = LoadingIndicator.IsVisible = false; }
    }

    internal static string CreateAvailabilityText(LessonInfo lesson, int limit, bool showTotalCapacity)
    {
        var free = lesson.Capacity - lesson.Occupied;
        if (free <= 0)
        {
            return "Obsazeno";
        }

        var freeText = limit > 0 && free > limit ? $"{limit} a více" : free.ToString();
        return showTotalCapacity ? $"Volné: {freeText} z {lesson.Capacity}" : $"Volné: {freeText}";
    }

    private async void OnLessonSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not LessonInfo lesson)
        {
            return;
        }
        LessonsView.SelectedItem = null;
        await Navigation.PushAsync(new LessonDetailPage(apiClient, lesson));
    }
}
