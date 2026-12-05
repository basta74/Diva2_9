using Diva2Maui.Models;
using Diva2Maui.Services;

namespace Diva2Maui.Views;

public partial class MyPage : ContentPage
{
    private readonly Diva2ApiClient apiClient;

    public MyPage(Diva2ApiClient apiClient, string displayName)
    {
        InitializeComponent();
        this.apiClient = apiClient;
        IdentityHeader.DisplayName = displayName;
        IdentityHeader.TenantName = apiClient.SelectedTenant?.Name ?? string.Empty;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        CreditsContainer.Clear();
        try
        {
            var allCredits = await apiClient.GetMyCreditsAsync();
            Controls.IdentityHeader.UpdateCredits(allCredits);
            foreach (var credits in allCredits)
            {
                AddCredits(credits);
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Moje kredity", ex.Message, "OK");
        }
    }

    public void RefreshSynchronizedData()
    {
        CreditsContainer.Clear();
        Controls.IdentityHeader.UpdateCredits(apiClient.Data.Credits);
        foreach (var credits in apiClient.Data.Credits)
        {
            AddCredits(credits);
        }
    }

    private void AddCredits(BranchCreditsInfo credits)
    {
        var values = new Grid
        {
            ColumnSpacing = 12,
            RowSpacing = 5,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };
        var row = 0;
        if (credits.ShowUnlimitedCredits)
        {
            values.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            values.Add(new Label { Text = "Neomezené", FontSize = 14, TextColor = (Color)Application.Current!.Resources["TextSecondary"] }, 0, row);
            values.Add(new Label { Text = credits.UnlimitedCredits.ToString(), FontSize = 15, FontFamily = "OpenSansSemibold" }, 1, row++);
        }

        if (credits.ShowTimeCredits && credits.TimeCredits.Count > 0)
        {
            var timeValues = new VerticalStackLayout { Spacing = 3 };
            foreach (var timeCredit in credits.TimeCredits)
            {
                timeValues.Add(new Label
                {
                    Text = $"{timeCredit.Credits}   {timeCredit.ValidityText}",
                    FontSize = 14,
                    TextColor = (Color)Application.Current!.Resources["TextPrimary"]
                });
            }

            values.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            values.Add(new Label { Text = "Časové", FontSize = 14, TextColor = (Color)Application.Current!.Resources["TextSecondary"] }, 0, row);
            values.Add(timeValues, 1, row++);
        }

        if (row == 0)
        {
            return;
        }

        var creditContent = new VerticalStackLayout { Spacing = 4 };
        if (!string.IsNullOrWhiteSpace(credits.BranchName))
        {
            creditContent.Add(new Label
            {
                Text = credits.BranchName,
                FontAttributes = FontAttributes.Bold,
                FontSize = 16
            });
        }

        creditContent.Add(values);
        CreditsContainer.Add(new Border
        {
            Style = (Style)Application.Current!.Resources["Card"],
            Content = creditContent
        });
    }

    private async void OnLogoutClicked(object? sender, EventArgs e)
    {
        if (!await DisplayAlertAsync("Odhlásit se", "Opravdu se chcete odhlásit? Pro další použití aplikace se budete muset znovu přihlásit.", "Odhlásit", "Zrušit"))
        {
            return;
        }
        apiClient.Logout();
        Controls.IdentityHeader.UpdateCredits(null);
        if (Window is not null)
        {
            Window.Page = new AppShell();
        }
    }

    private async void OnChangeTenantClicked(object? sender, EventArgs e)
    {
        var tenantName = apiClient.SelectedTenant?.Name ?? "tohoto provozovatele";
        if (!await DisplayAlertAsync("Změnit provozovatele", $"Opravdu chcete změnit provozovatele? Budete odhlášeni z {tenantName} a vyberete si nového provozovatele.", "Změnit", "Zrušit"))
        {
            return;
        }
        apiClient.Logout();
        Controls.IdentityHeader.UpdateCredits(null);
        Preferences.Default.Remove("selected_tenant");
        if (Window is not null)
        {
            Window.Page = new AppShell();
        }
    }
}
