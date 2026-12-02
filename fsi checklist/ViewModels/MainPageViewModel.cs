// =====================================================================
// ViewModel sa Main page: ang 'Inspections' button moabli sa Dashboard, ang 'Settings' sa Settings page.
// =====================================================================
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using fsi_checklist.Services;
using fsi_checklist.Views;

namespace fsi_checklist.ViewModels
{
    public partial class MainPageViewModel : ObservableObject
    {
        private readonly SessionService _session;

        public MainPageViewModel(SessionService session)
        {
            _session = session;
        }

        // "Hello: Juan Dela Cruz" (empty if nobody is signed in)
        public string WelcomeText => _session.CurrentUser is { } user
            ? $"Hello! {user.FirstName} {user.LastName}"
            : string.Empty;

        // Called from MainPage.OnAppearing, in case the page was created before the login finished.
        public void Refresh() => OnPropertyChanged(nameof(WelcomeText));

        [RelayCommand]
        private async Task OpenInspectionPageAsync()
        {
            try
            {
                await Nav.GoAsync(nameof(DashboardPage));
            }
            catch (Exception ex)
            {
                AppLog.Error(ex, "[Main] opening DashboardPage failed");
            }
        }

        [RelayCommand]
        private async Task OpenSettingsAsync()
        {
            try
            {
                await Nav.GoAsync(nameof(SettingsPage));
            }
            catch (Exception ex)
            {
                AppLog.Error(ex, "[Main] opening SettingsPage failed");
            }
        }
        [RelayCommand]
        private async Task LogoutAsync()
        {
            try
            {
                _session.SignOut();                     // clears CurrentUser + remembered user id
                AppLog.Info("[Main] user signed out");

                // Go back to Login page (absolute route)
                await Shell.Current.GoToAsync("//Login");
            }
            catch (Exception ex)
            {
                AppLog.Error(ex, "[Main] Logout failed");
                // Optional: show an error message if you have an ErrorMessage property
            }
        }
    }
}