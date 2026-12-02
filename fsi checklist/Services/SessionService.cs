using CommunityToolkit.Mvvm.ComponentModel;
using fsi_checklist.Models;

namespace fsi_checklist.Services;

// Holds the signed-in user for the whole app run, and the "remember me" data.
public sealed partial class SessionService : ObservableObject
{
    private const string UserIdKey = "session.remembered_user_id";
    private const string EmailKey = "session.remembered_email";

    [ObservableProperty] private User? currentUser;

    // true after the first auto sign-in check of this app run (so logging out doesn't log you back in)
    public bool AutoLoginAttempted { get; set; }

    public int? GetRememberedUserId()
    {
        try
        {
            int id = Preferences.Default.Get(UserIdKey, 0);
            return id > 0 ? id : null;
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Session] reading remembered user failed");
            return null;
        }
    }

    public string? GetRememberedEmail()
    {
        try
        {
            string email = Preferences.Default.Get(EmailKey, string.Empty);
            return email.Length > 0 ? email : null;
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Session] reading remembered email failed");
            return null;
        }
    }

    public void Remember(User user)
    {
        try
        {
            Preferences.Default.Set(UserIdKey, user.Id);
            Preferences.Default.Set(EmailKey, user.Email);
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Session] Remember failed");
        }
    }

    public void ForgetRemembered()
    {
        try
        {
            Preferences.Default.Remove(UserIdKey);
            Preferences.Default.Remove(EmailKey);
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Session] ForgetRemembered failed");
        }
    }

    // For a future Logout button: clears the session and the auto sign-in (keeps the email prefilled).
    public void SignOut()
    {
        CurrentUser = null;
        try
        {
            Preferences.Default.Remove(UserIdKey);
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Session] SignOut failed");
        }
    }
}