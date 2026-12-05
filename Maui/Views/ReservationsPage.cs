using System.Collections.ObjectModel;
using Diva2Maui.Models;
using Diva2Maui.Services;

namespace Diva2Maui.Views;

public partial class ReservationsPage : ContentPage
{
    private readonly Diva2ApiClient apiClient;
    private readonly ObservableCollection<MyReservationInfo> reservations = [];
    private readonly Action<int> updateBadge;
    private bool isLoading;

    public ReservationsPage(Diva2ApiClient apiClient, Action<int> updateBadge)
    {
        InitializeComponent();
        IdentityHeader.DisplayName = apiClient.DisplayName;
        IdentityHeader.TenantName = apiClient.SelectedTenant?.Name ?? string.Empty;
        this.apiClient = apiClient;
        this.updateBadge = updateBadge;
        ReservationsView.ItemsSource = reservations;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadReservationsAsync();
    }

    public void RefreshSynchronizedData()
    {
        reservations.Clear();
        foreach (var reservation in MyReservationInfo.GroupByLesson(apiClient.Data.Reservations))
        {
            if (string.IsNullOrWhiteSpace(reservation.LessonName)
                && apiClient.Data.Lessons.TryGetValue(reservation.BranchId, out var lessons))
            {
                apiClient.Data.BranchConfigurations.TryGetValue(reservation.BranchId, out var configuration);
                reservation.LessonName = LessonNameFor(reservation, lessons, configuration);
            }
            reservations.Add(reservation);
        }
        updateBadge(reservations.Sum(item => item.EntryCount));
    }

    /// <summary>API u některých objednávek neposílá název; doplní se z rozvrhu (název, typ lekce, lektor).</summary>
    private async Task FillMissingLessonNamesAsync(IEnumerable<MyReservationInfo> items)
    {
        foreach (var branchGroup in items.Where(item => string.IsNullOrWhiteSpace(item.LessonName)).GroupBy(item => item.BranchId))
        {
            try
            {
                var lessons = await apiClient.GetLessonsAsync(branchGroup.Key);
                var configuration = await apiClient.GetBranchConfigurationAsync(branchGroup.Key);
                foreach (var reservation in branchGroup)
                {
                    reservation.LessonName = LessonNameFor(reservation, lessons, configuration);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Název lekce pro objednávku se nepodařilo doplnit: {ex.Message}");
            }
        }
    }

    private static string LessonNameFor(MyReservationInfo reservation, IEnumerable<LessonInfo> lessons, BranchConfiguration? configuration)
    {
        var lesson = lessons.FirstOrDefault(item => item.Id == reservation.LessonId);
        if (lesson is null)
        {
            return reservation.LessonName;
        }
        if (!string.IsNullOrWhiteSpace(lesson.Name))
        {
            return lesson.Name;
        }
        var typeName = configuration?.LessonTypes.FirstOrDefault(type => type.Id == lesson.LessonTypeId)?.Name;
        return string.IsNullOrWhiteSpace(typeName) ? lesson.Lector : typeName;
    }

    private async Task LoadReservationsAsync()
    {
        if (isLoading)
        {
            return;
        }

        isLoading = true;
        try
        {
            var currentReservations = await apiClient.GetMyReservationsAsync();
            var grouped = MyReservationInfo.GroupByLesson(currentReservations).ToList();
            await FillMissingLessonNamesAsync(grouped);
            reservations.Clear();
            foreach (var reservation in grouped)
            {
                reservations.Add(reservation);
            }

            updateBadge(reservations.Sum(item => item.EntryCount));
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Moje objednávky", ex.Message, "OK");
        }
        finally
        {
            isLoading = false;
        }
    }

    public async Task<int> GetReservationCountAsync()
    {
        var currentReservations = await apiClient.GetMyReservationsAsync();
        return currentReservations.Count;
    }

    private async void OnReservationSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not MyReservationInfo reservation)
        {
            return;
        }

        ReservationsView.SelectedItem = null;
        try
        {
            var currentReservation = MyReservationInfo.GroupByLesson(await apiClient.GetMyReservationsAsync())
                .FirstOrDefault(item => item.LessonId == reservation.LessonId && item.BranchId == reservation.BranchId);
            if (currentReservation is null)
            {
                reservations.Remove(reservation);
                updateBadge(reservations.Sum(item => item.EntryCount));
                await DisplayAlertAsync("Objednávka zrušena", "Na této hodině už nejste přihlášeni. Seznam byl aktualizován.", "OK");
                return;
            }

            reservation = currentReservation;
            var lesson = (await apiClient.GetLessonsAsync(reservation.BranchId))
                .FirstOrDefault(item => item.Id == reservation.LessonId);
            if (lesson is null)
            {
                await DisplayAlertAsync("Detail hodiny", "Hodinu se nepodařilo najít v aktuálním rozvrhu.", "OK");
                return;
            }

            var configuration = await apiClient.GetBranchConfigurationAsync(reservation.BranchId);
            var lessonTypes = configuration.LessonTypes.ToDictionary(type => type.Id);
            lesson.BranchId = reservation.BranchId;
            lesson.ReservationStatus = reservation.ReservationStatus;
            lesson.IsReservedByCurrentUser = true;
            lesson.CanCancelReservation = reservation.CanCancel;
            lesson.CanOfferReservation = reservation.CanOffer;
            lesson.ShowCapacity = configuration.IsEnabled("rozvrhUkazPocet");
            lesson.CanShowParticipants = configuration.IsEnabled("lekceUkazZakazniky");
            lesson.ShowLessonType = configuration.IsEnabled("rozvrhUkazTyp") && lessonTypes.ContainsKey(lesson.LessonTypeId);
            lesson.LessonTypeName = lessonTypes.TryGetValue(lesson.LessonTypeId, out var type) ? type.Name : "";
            lesson.AvailabilityText = CreateAvailabilityText(
                lesson,
                configuration.GetInt("lekceUkazLimitOd", 1),
                configuration.IsEnabled("public_rozvrh_ukaz_kapacitu"));
            await Navigation.PushAsync(new LessonDetailPage(apiClient, lesson));
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Detail hodiny", ex.Message, "OK");
        }
    }

    private static string CreateAvailabilityText(LessonInfo lesson, int limit, bool showTotalCapacity)
    {
        var free = lesson.Capacity - lesson.Occupied;
        if (free <= 0)
        {
            return "Obsazeno";
        }

        var freeText = limit > 0 && free > limit ? $"{limit} a více" : free.ToString();
        return showTotalCapacity ? $"Volné: {freeText} z {lesson.Capacity}" : $"Volné: {freeText}";
    }
}
