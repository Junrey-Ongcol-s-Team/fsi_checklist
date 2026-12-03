using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace fsi_checklist.Services;

public sealed record FirebaseSession(string Uid, string IdToken, bool EmailVerified, string? DisplayName = null);
public sealed record FirebaseProfile(string FirstName, string LastName, string ContactNumber, string FireStation);

public sealed class FirebaseAuthException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class FirebaseAuthService
{
    // Keep your existing Web API key on this line (I left a placeholder here only so I don't repeat it).
    private const string ApiKey = "AIzaSyATonW9M0gruOpCAnEe6eCItWqffafJub0";
    private const string BaseUrl = "https://identitytoolkit.googleapis.com/v1/accounts:";
    private const string ProjectId = "fsi-checklist";
    private static string DocUrl(string uid) =>
    $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents/users/{uid}";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Creates the Firebase account. Throws EMAIL_EXISTS if it already exists.</summary>
    public Task<FirebaseSession> SignUpAsync(string email, string password) =>
        GuardAsync("SignUp", MaskEmail(email), async () =>
        {
            var r = await PostAsync("signUp", new { email, password, returnSecureToken = true });
            return new FirebaseSession(
                r.GetProperty("localId").GetString()!,
                r.GetProperty("idToken").GetString()!,
                false);
        });

    /// <summary>Signs in and reads the current emailVerified flag from Firebase.</summary>
    public Task<FirebaseSession> SignInAsync(string email, string password) =>
        GuardAsync("SignIn", MaskEmail(email), async () =>
        {
            var r = await PostAsync("signInWithPassword", new { email, password, returnSecureToken = true });
            string idToken = r.GetProperty("idToken").GetString()!;
            string uid = r.GetProperty("localId").GetString()!;

            var lookup = await PostAsync("lookup", new { idToken });
            var u = lookup.GetProperty("users")[0];
            bool verified = u.GetProperty("emailVerified").GetBoolean();
            string? displayName = u.TryGetProperty("displayName", out var dn) ? dn.GetString() : null;

            AppLog.Info($"[Firebase] SignIn emailVerified={verified}");
            return new FirebaseSession(uid, idToken, verified, displayName);
        });

    public Task SendVerificationEmailAsync(string idToken) =>
        GuardAsync("SendVerificationEmail", "current session", async () =>
        {
            await PostAsync("sendOobCode", new { requestType = "VERIFY_EMAIL", idToken });
            return true;
        });

    // ---------------------------------------------------------------
    // Guard: logs start/result/timing and turns ANY unexpected exception
    // (bad JSON, missing property, etc.) into FirebaseAuthException.
    // ---------------------------------------------------------------
    private static async Task<T> GuardAsync<T>(string operation, string who, Func<Task<T>> work)
    {
        var sw = Stopwatch.StartNew();
        AppLog.Info($"[Firebase] {operation} started for {who}");
        try
        {
            var result = await work();
            AppLog.Info($"[Firebase] {operation} OK for {who} ({sw.ElapsedMilliseconds} ms)");
            return result;
        }
        catch (FirebaseAuthException ex)
        {
            // Already described in PostAsync; just record that this operation failed.
            AppLog.Info($"[Firebase] {operation} FAILED for {who}: {ex.Code} ({sw.ElapsedMilliseconds} ms)");
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, $"[Firebase] {operation} unexpected error for {who} ({sw.ElapsedMilliseconds} ms)");
            throw new FirebaseAuthException("UNEXPECTED_RESPONSE");
        }
    }

    private async Task<JsonElement> PostAsync(string method, object body)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var response = await _http.PostAsJsonAsync($"{BaseUrl}{method}?key={ApiKey}", body);
            string raw = await response.Content.ReadAsStringAsync();
            int status = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                string? code = ExtractErrorCode(raw);
                if (code is null)
                {
                    // Error bodies don't contain tokens, so a short snippet is safe to log.
                    AppLog.Info($"[Firebase] POST {method} -> HTTP {status}, unreadable body: {Truncate(raw, 200)}");
                    code = $"HTTP_{status}";
                }
                else
                {
                    AppLog.Info($"[Firebase] POST {method} -> HTTP {status}, error={code} ({sw.ElapsedMilliseconds} ms)");
                }

                throw new FirebaseAuthException(code);
            }

            AppLog.Info($"[Firebase] POST {method} -> HTTP {status} ({sw.ElapsedMilliseconds} ms)");
            return JsonSerializer.Deserialize<JsonElement>(raw);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            AppLog.Error(ex, $"[Firebase] POST {method} network failure ({sw.ElapsedMilliseconds} ms): {ex.GetType().Name}");
            throw new FirebaseAuthException("NO_INTERNET");
        }
    }

    private static string? ExtractErrorCode(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("error", out var err) &&
                err.TryGetProperty("message", out var msg))
            {
                return msg.GetString();
            }
        }
        catch (JsonException)
        {
            // not JSON: caller handles it
        }

        return null;
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";

    /// <summary>ju***@gmail.com: safe to put in logs.</summary>
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "(empty)";
        int at = email.IndexOf('@');
        if (at < 0) return "***";
        return (at <= 1 ? "***" : email[..2] + "***") + email[at..];
    }

    public static string ToFriendlyMessage(string? code)
    {
        code ??= "UNKNOWN";
        return code switch
        {
            var c when c.StartsWith("EMAIL_EXISTS") => "This email is already registered.",
            var c when c.StartsWith("INVALID_EMAIL") => "Please enter a valid email address.",
            var c when c.StartsWith("WEAK_PASSWORD") => "Password is too weak (at least 6 characters).",
            var c when c.StartsWith("INVALID_PASSWORD") ||
                       c.StartsWith("INVALID_LOGIN_CREDENTIALS") ||
                       c.StartsWith("EMAIL_NOT_FOUND") => "Incorrect email or password.",
            var c when c.StartsWith("TOO_MANY_ATTEMPTS") => "Too many attempts. Please try again later.",
            var c when c.StartsWith("OPERATION_NOT_ALLOWED") => "Email/password sign-in is not enabled in Firebase.",
            "NO_INTERNET" => "No internet connection. Please connect and try again.",
            "UNEXPECTED_RESPONSE" => "Unexpected response from the server. Please try again.",
            _ => $"Firebase error: {code}",
        };
    }

    public async Task SendPasswordResetAsync(string email)
    {
        try
        {
            var url = $"https://identitytoolkit.googleapis.com/v1/accounts:sendOobCode?key={ApiKey}";
            var payload = new { requestType = "PASSWORD_RESET", email };

            var response = await _http.PostAsJsonAsync(url, payload);
            var body = await response.Content.ReadAsStringAsync();
            Debug.WriteLine($"[Firebase] PasswordReset {(int)response.StatusCode}: {body}");

            if (!response.IsSuccessStatusCode)
            {
                string code = "UNKNOWN";
                try
                {
                    using var doc = JsonDocument.Parse(body);
                    code = doc.RootElement.GetProperty("error").GetProperty("message").GetString() ?? code;
                }
                catch { /* body wasn't JSON */ }

                // EMAIL_NOT_FOUND: ayaw ipakita sa user para dili ma-guess ang mga registered email
                if (code.StartsWith("EMAIL_NOT_FOUND"))
                    return;

                throw new InvalidOperationException(code switch
                {
                    var c when c.StartsWith("INVALID_EMAIL") => "That email address isn't valid.",
                    var c when c.StartsWith("TOO_MANY_ATTEMPTS") => "Too many requests. Please try again later.",
                    _ => $"Couldn't send the reset email ({code})."
                });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Firebase] SendPasswordResetAsync failed: {ex}");
            throw;
        }
    }

    /// <summary>Create or overwrite users/{uid} in Firestore.</summary>
    public Task SaveProfileAsync(string uid, string idToken, FirebaseProfile p, string email) =>
        GuardAsync("SaveProfile", MaskEmail(email), async () =>
        {
            var body = new
            {
                fields = new
                {
                    email = new { stringValue = email },
                    firstName = new { stringValue = p.FirstName },
                    lastName = new { stringValue = p.LastName },
                    contactNumber = new { stringValue = p.ContactNumber },
                    fireStation = new { stringValue = p.FireStation },
                    updatedAt = new { timestampValue = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") },
                }
            };

            using var req = new HttpRequestMessage(HttpMethod.Patch, DocUrl(uid))
            {
                Content = JsonContent.Create(body)
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", idToken);

            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                string raw = await res.Content.ReadAsStringAsync();
                AppLog.Info($"[Firebase] Firestore PATCH -> HTTP {(int)res.StatusCode}: {Truncate(raw, 200)}");
                throw new FirebaseAuthException($"FIRESTORE_HTTP_{(int)res.StatusCode}");
            }
            return true;
        });

    /// <summary>Read users/{uid}. Returns null if the document doesn't exist yet.</summary>
    public Task<FirebaseProfile?> GetProfileAsync(string uid, string idToken) =>
        GuardAsync<FirebaseProfile?>("GetProfile", "current session", async () =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, DocUrl(uid));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", idToken);

            using var res = await _http.SendAsync(req);
            if (res.StatusCode == HttpStatusCode.NotFound)
                return null;

            string raw = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
            {
                AppLog.Info($"[Firebase] Firestore GET -> HTTP {(int)res.StatusCode}: {Truncate(raw, 200)}");
                throw new FirebaseAuthException($"FIRESTORE_HTTP_{(int)res.StatusCode}");
            }

            using var doc = JsonDocument.Parse(raw);
            var f = doc.RootElement.GetProperty("fields");

            string S(string name) =>
                f.TryGetProperty(name, out var v) && v.TryGetProperty("stringValue", out var s)
                    ? s.GetString() ?? "" : "";

            return new FirebaseProfile(S("firstName"), S("lastName"), S("contactNumber"), S("fireStation"));
        });
}
