using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using fsi_checklist.Models;
using fsi_checklist.Services;

namespace fsi_checklist.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    private readonly UserService _users;
    private readonly FirebaseAuthService _firebase;
    private readonly SessionService _session;

    public LoginViewModel(UserService users, FirebaseAuthService firebase, SessionService session)
    {
        _users = users;
        _firebase = firebase;
        _session = session;
    }

    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private bool rememberMe;
    [ObservableProperty] private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordToggleText))]
    private bool isPasswordHidden = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string errorMessage = string.Empty;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public string PasswordToggleText => IsPasswordHidden ? "Show" : "Hide";

    // Called by LoginPage.OnAppearing: prefill the remembered email and, once per app run, sign in automatically.
    public async Task InitializeAsync()
    {
        try
        {
            string? rememberedEmail = _session.GetRememberedEmail();
            if (rememberedEmail is not null && string.IsNullOrEmpty(Email))
            {
                Email = rememberedEmail;
                RememberMe = true;
            }

            if (_session.AutoLoginAttempted)
                return;
            _session.AutoLoginAttempted = true;

            int? userId = _session.GetRememberedUserId();
            if (userId is null)
                return;

            var user = await _users.GetUserByIdAsync(userId.Value);
            if (user is null)
            {
                AppLog.Info("[Login] remembered user no longer exists, clearing it");
                _session.ForgetRemembered();
                return;
            }

            AppLog.Info($"[Login] auto sign-in from remembered session (id={user.Id})");
            await Task.Yield();   // let the page finish appearing before navigating
            await CompleteLoginAsync(user, remember: true);
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Login] InitializeAsync failed");
        }
    }

    [RelayCommand]
    private Task LoginAsync() => RunAsync("Login", async () =>
    {
        if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Please enter your email and password.";
            return;
        }

        string normalizedEmail = Email.Trim().ToLowerInvariant();
        string typedPassword = Password;

        var user = await _users.GetUserByEmailAsync(normalizedEmail);

        // ---------------------------------------------------------------
        // WALAY LOCAL ACCOUNT (bag-ong install):
        // Firebase una -> i-save sa local -> login
        // ---------------------------------------------------------------
        if (user is null)
        {
            AppLog.Info("[Login] no local account, checking Firebase");

            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            {
                ErrorMessage = "No account on this device yet. Connect to the internet to log in for the first time.";
                return;
            }

            var session = await TrySignInFirebaseAsync(normalizedEmail, typedPassword);
            if (session is null)
            {
                ErrorMessage = "Incorrect email or password, or no account exists. Tap Sign Up if you're new.";
                return;
            }

            if (!session.EmailVerified)
            {
                ErrorMessage = "Please verify your email first (open the link we sent), then log in again.";
                return;
            }

            var (hash, salt) = await Task.Run(() => PasswordHasher.Hash(typedPassword));

            // Kuhaa ang profile sa Firestore (null kung wala pa)
            FirebaseProfile? profile = null;
            try { profile = await _firebase.GetProfileAsync(session.Uid, session.IdToken); }
            catch (Exception ex) { AppLog.Info($"[Login] profile fetch failed: {ex.Message}"); }

            user = await _users.AddFromFirebaseAsync(
                normalizedEmail, session.Uid,
                profile?.FirstName ?? "", profile?.LastName ?? "",
                profile?.ContactNumber ?? "", profile?.FireStation ?? "",
                hash, salt);

            Preferences.Default.Set($"profile_synced_{normalizedEmail}", true);
            AppLog.Info("[Login] Firebase account saved to local database");
            _ = BackfillProfileAsync(user, typedPassword);   // fire-and-forget, hindi mo-block sa login
            await CompleteLoginAsync(user, RememberMe);
            return;
        }

        // ---------------------------------------------------------------
        // NAAY LOCAL ACCOUNT: offline login
        // ---------------------------------------------------------------
        // PBKDF2 is slow on purpose, so keep it off the UI thread.
        bool passwordOk = await Task.Run(() =>
            PasswordHasher.Verify(typedPassword, user.PasswordHash, user.PasswordSalt));

        // Offline check failed. Kung nag-reset ug password sa Firebase, luma pa ang local hash.
        // Kung naay internet, i-verify sa Firebase ug i-update ang local hash.
        if (!passwordOk && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
        {
            AppLog.Info("[Login] offline check failed, trying Firebase (maybe password was reset)");

            var session = await TrySignInFirebaseAsync(normalizedEmail, typedPassword);
            if (session is not null)
            {
                var (newHash, newSalt) = await Task.Run(() => PasswordHasher.Hash(typedPassword));
                await _users.UpdatePasswordAsync(normalizedEmail, newHash, newSalt);

                user.PasswordHash = newHash;
                user.PasswordSalt = newSalt;
                passwordOk = true;

                if (session.EmailVerified && !user.IsEmailVerified)
                {
                    await _users.MarkEmailVerifiedAsync(normalizedEmail);
                    user.IsEmailVerified = true;
                }

                AppLog.Info("[Login] local password synced from Firebase");
            }
        }

        if (!passwordOk)
        {
            AppLog.Info("[Login] wrong password");
            ErrorMessage = "Incorrect email or password.";
            return;
        }

        // Normally every local user is already verified (signup saves only after verification),
        // but if a row is not, check Firebase once (needs internet).
        if (!user.IsEmailVerified)
        {
            AppLog.Info("[Login] local user not verified, checking Firebase");
            var session = await TrySignInFirebaseAsync(normalizedEmail, typedPassword);
            if (session is null || !session.EmailVerified)
            {
                ErrorMessage = "Please verify your email first (open the link we sent), then log in again.";
                return;
            }

            await _users.MarkEmailVerifiedAsync(normalizedEmail);
            user.IsEmailVerified = true;
        }

        await CompleteLoginAsync(user, RememberMe);
    });
    // Kausa ra kada device: kung wala pa ang profile sa Firestore, i-upload gikan sa local
    private async Task BackfillProfileAsync(User user, string password)
    {
        try
        {
            string key = $"profile_synced_{user.Email}";
            if (Preferences.Default.Get(key, false)) return;
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;

            var session = await _firebase.SignInAsync(user.Email, password);
            var existing = await _firebase.GetProfileAsync(session.Uid, session.IdToken);
            if (existing is null)
            {
                await _firebase.SaveProfileAsync(session.Uid, session.IdToken,
                    new FirebaseProfile(user.FirstName, user.LastName, user.ContactNumber, user.FireStation),
                    user.Email);
            }

            Preferences.Default.Set(key, true);
        }
        catch (Exception ex)
        {
            AppLog.Info($"[Login] profile backfill skipped: {ex.Message}");
        }
    }
    // Helper: ibalik ang session kung molampos; null kung sayop ang password,
    // walay account, o walay internet (FirebaseAuthException o bisan unsa nga error).
    private async Task<FirebaseSession?> TrySignInFirebaseAsync(string email, string password)
    {
        try
        {
            return await _firebase.SignInAsync(email, password);
        }
        catch (Exception ex)
        {
            AppLog.Info($"[Login] Firebase sign-in failed: {ex.Message}");
            return null;
        }
    }


    private async Task CompleteLoginAsync(User user, bool remember)
    {
        _session.CurrentUser = user;

        if (remember)
            _session.Remember(user);
        else
            _session.ForgetRemembered();

        await _users.UpdateLastLoginAsync(user.Id);

        Password = string.Empty;
        ErrorMessage = string.Empty;

        AppLog.Info($"[Login] signed in (id={user.Id}), going to MainPage");
        await Shell.Current.GoToAsync("//MainPage");
    }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordHidden = !IsPasswordHidden;

    [RelayCommand]
    private void ToggleRememberMe() => RememberMe = !RememberMe;

    [RelayCommand]
    private async Task GoToSignUpAsync()
    {
        try
        {
            ErrorMessage = string.Empty;
            await Shell.Current.GoToAsync(nameof(Views.SignUpPage));
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Login] navigation to SignUpPage failed");
            ErrorMessage = "Could not open the sign-up page.";
        }
    }

    // Busy flag + logging + try/catch/finally for every command body.
    private async Task RunAsync(string action, Func<Task> work)
    {
        if (IsBusy)
        {
            AppLog.Info($"[Login] {action} ignored (already busy)");
            return;
        }

        ErrorMessage = string.Empty;
        IsBusy = true;
        try
        {
            AppLog.Info($"[Login] {action} started");
            await work();
            AppLog.Info($"[Login] {action} finished");
        }
        catch (FirebaseAuthException ex)
        {
            AppLog.Info($"[Login] {action} stopped by Firebase error: {ex.Code}");
            ErrorMessage = FirebaseAuthService.ToFriendlyMessage(ex.Code);
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, $"[Login] {action} failed unexpectedly");
            ErrorMessage = "Something went wrong. Please try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ForgotPasswordAsync()
    {
        try
        {
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            {
                await Dialogs.ShowAsync("No internet", "Resetting your password needs an internet connection.");
                return;
            }

            string? email = await Shell.Current.DisplayPromptAsync(
                "Reset password",
                "Enter your registered email. We'll send a reset link.",
                accept: "Send",
                cancel: "Cancel",
                placeholder: "Email",
                keyboard: Keyboard.Email,
                initialValue: Email?.Trim() ?? "");

            if (string.IsNullOrWhiteSpace(email))
                return;

            IsBusy = true;
           
            await _firebase.SendPasswordResetAsync(email.Trim());

            await Dialogs.ShowAsync("Check your email",
                $"If an account exists for {email.Trim()}, a password reset link has been sent. Check your Spam folder too.");
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            ErrorMessage = AppLog.Describe(ex);
            
        }
        finally
        {
            IsBusy = false;
        }
    }
}