using System.Net.Mail;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using fsi_checklist.Models;
using fsi_checklist.Services;

namespace fsi_checklist.ViewModels;

public partial class SignUpViewModel : ObservableObject
{
    private readonly FirebaseAuthService _firebase;
    private readonly UserService _users;

    public SignUpViewModel(FirebaseAuthService firebase, UserService users)
    {
        try
        {
            _firebase = firebase;
            _users = users;
            AppLog.Info("[SignUp] ViewModel initialized");
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[SignUp] ViewModel initialization failed");
            throw;
        }
    }

    [ObservableProperty] private string lastName = string.Empty;
    [ObservableProperty] private string firstName = string.Empty;
    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string contactNumber = string.Empty;
    [ObservableProperty] private string? fireStation;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private string confirmPassword = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string errorMessage = string.Empty;

    [ObservableProperty] private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFormVisible))]
    private bool isAwaitingVerification;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool IsFormVisible => !IsAwaitingVerification;

    private string NormalizedEmail => Email.Trim().ToLowerInvariant();
    private string MaskedEmail => FirebaseAuthService.MaskEmail(NormalizedEmail);

    // Runs a command body with busy flag, logging and try/catch/finally.
    private async Task RunAsync(string action, Func<Task> work)
    {
        if (IsBusy)
        {
            AppLog.Info($"[SignUp] {action} ignored (already busy)");
            return;
        }

        ErrorMessage = string.Empty;
        IsBusy = true;
        try
        {
            AppLog.Info($"[SignUp] {action} started for {MaskedEmail}");
            await work();
            AppLog.Info($"[SignUp] {action} finished");
        }
        catch (FirebaseAuthException ex)
        {
            AppLog.Error(ex, $"[SignUp] {action} stopped by Firebase error: {ex.Code}");
            ErrorMessage = FirebaseAuthService.ToFriendlyMessage(ex.Code);
        }
        catch (Exception ex)
        {
            // Anything else: database errors, navigation errors, etc.
            AppLog.Error(ex, $"[SignUp] {action} failed unexpectedly");
            ErrorMessage = "Something went wrong. Please try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // STEP 1: validate, create the Firebase account, send the verification email.
    // Nothing is saved to SQLite here.
    [RelayCommand]
    private async Task VeryEmailAsync()
    {
        try
        {
            await RunAsync("Verify email (step 1)", async () =>
            {
                if (string.IsNullOrWhiteSpace(LastName) ||
                    string.IsNullOrWhiteSpace(FirstName) ||
                    string.IsNullOrWhiteSpace(Email) ||
                    string.IsNullOrWhiteSpace(ContactNumber) ||
                    string.IsNullOrWhiteSpace(FireStation))
                {
                    ErrorMessage = "Please fill in all fields.";
                    return;
                }

                if (!MailAddress.TryCreate(Email.Trim(), out _))
                {
                    ErrorMessage = "Please enter a valid email address.";
                    return;
                }

                if (Password.Length < 6)
                {
                    ErrorMessage = "Password must be at least 6 characters.";
                    return;
                }

                if (Password != ConfirmPassword)
                {
                    ErrorMessage = "Passwords do not match.";
                    return;
                }

                if (await _users.EmailExistsAsync(NormalizedEmail))
                {
                    AppLog.Info("[SignUp] email already exists in local database");
                    ErrorMessage = "This email is already registered on this device. Please log in.";
                    return;
                }

                FirebaseSession session;
                try
                {
                    session = await _firebase.SignUpAsync(NormalizedEmail, Password);
                    AppLog.Info("[SignUp] Firebase account created");
                }
                catch (FirebaseAuthException ex) when (ex.Code.StartsWith("EMAIL_EXISTS"))
                {
                    // Account exists in Firebase but not in SQLite (abandoned sign-up, new phone, reset database).
                    AppLog.Info("[SignUp] Firebase account already exists, trying to resume with sign-in");
                    session = await _firebase.SignInAsync(NormalizedEmail, Password);

                    if (session.EmailVerified)
                    {
                        AppLog.Info("[SignUp] existing account is already verified, saving locally");
                        await SaveLocalAndFinishAsync(session.Uid);
                        return;
                    }
                }

                await _firebase.SendVerificationEmailAsync(session.IdToken);
                AppLog.Info("[SignUp] verification email sent, waiting for the user");
                IsAwaitingVerification = true;
            });
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[SignUp] VerifyEmail command failed unexpectedly");
            ErrorMessage = "Something went wrong. Please try again.";
        }
    }

    // STEP 2: the user clicked the link in the email and taps "I've verified my email".
    // Ask Firebase; only if verified, save to SQLite.
    [RelayCommand]
    private async Task CheckVerificationAsync()
    {
        try
        {
            await RunAsync("Check verification (step 2)", async () =>
            {
                var session = await _firebase.SignInAsync(NormalizedEmail, Password);

                if (!session.EmailVerified)
                {
                    AppLog.Info("[SignUp] email not verified yet");
                    ErrorMessage = "Your email is not verified yet. Open the link we sent (check Spam too), then try again.";
                    return;
                }

                await SaveLocalAndFinishAsync(session.Uid);
            });
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[SignUp] CheckVerification command failed unexpectedly");
            ErrorMessage = "Something went wrong. Please try again.";
        }
    }

    [RelayCommand]
    private async Task ResendEmailAsync()
    {
        try
        {
            await RunAsync("Resend verification email", async () =>
            {
                var session = await _firebase.SignInAsync(NormalizedEmail, Password);
                await _firebase.SendVerificationEmailAsync(session.IdToken);
                await Shell.Current.DisplayAlertAsync("Sent", "Verification email sent again.", "OK");
            });
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[SignUp] ResendEmail command failed unexpectedly");
            ErrorMessage = "Something went wrong. Please try again.";
        }
    }

    [RelayCommand]
    private void CancelVerification()
    {
        try
        {
            ErrorMessage = string.Empty;
            IsAwaitingVerification = false;
            AppLog.Info("[SignUp] verification cancelled, back to the form");
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[SignUp] CancelVerification failed");
        }
    }

    // Only called after Firebase says the email is verified.
    private async Task SaveLocalAndFinishAsync(string firebaseUid)
    {
        try
        {
            var (hash, salt) = PasswordHasher.Hash(Password);

            int id = await _users.InsertUserAsync(new User
            {
                LastName = LastName.Trim(),
                FirstName = FirstName.Trim(),
                Email = NormalizedEmail,
                ContactNumber = ContactNumber.Trim(),
                FireStation = FireStation!,
                PasswordHash = hash,
                PasswordSalt = salt,
                FirebaseUid = firebaseUid,
                IsEmailVerified = true,
                VerifiedAt = DateTime.UtcNow,
            });
            AppLog.Info($"[SignUp] user saved to SQLite (id={id})");

            // Wala na kinahanglan ang password sa memory human ma-save.
            Password = string.Empty;
            ConfirmPassword = string.Empty;

            await Shell.Current.DisplayAlertAsync("Success", "Email verified. You can now log in.", "OK");
            await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[SignUp] Saving user and finishing sign-up failed");
            throw;
        }
    }

    [RelayCommand]
    private async Task BackToLoginAsync()
    {
        try
        {
            await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[SignUp] BackToLogin navigation failed");
        }
    }
}