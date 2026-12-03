using fsi_checklist.Models;
using Microsoft.EntityFrameworkCore;

namespace fsi_checklist.Services;

public sealed class UserService
{
    private readonly DatabaseService _database;

    public UserService(DatabaseService database) => _database = database;

    // Email is always stored and searched in lowercase.
    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public Task<User?> GetUserByEmailAsync(string email) =>
        GuardAsync("GetUserByEmail", async () =>
        {
            string e = NormalizeEmail(email);
            await using var db = await _database.OpenContextAsync();
            return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == e);
        });

    public Task<bool> EmailExistsAsync(string email) =>
        GuardAsync("EmailExists", async () =>
        {
            string e = NormalizeEmail(email);
            await using var db = await _database.OpenContextAsync();
            return await db.Users.AnyAsync(u => u.Email == e);
        });

    /// <summary>Inserts a new user and returns the new id.</summary>
    public Task<int> InsertUserAsync(User user) =>
        GuardAsync("InsertUser", async () =>
        {
            user.LastName = user.LastName.Trim();
            user.FirstName = user.FirstName.Trim();
            user.Email = NormalizeEmail(user.Email);
            user.ContactNumber = user.ContactNumber.Trim();

            await using var db = await _database.OpenContextAsync();
            db.Users.Add(user);
            await db.SaveChangesAsync();

            AppLog.Info($"[Users] InsertUser OK (id={user.Id})");
            return user.Id;
        });

    // Call this after Firebase confirms the email is verified.
    public Task MarkEmailVerifiedAsync(string email) =>
        GuardAsync("MarkEmailVerified", async () =>
        {
            string e = NormalizeEmail(email);
            await using var db = await _database.OpenContextAsync();

            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == e);
            if (user is null)
            {
                AppLog.Info("[Users] MarkEmailVerified: no local user with that email");
                return true;
            }

            user.IsEmailVerified = true;
            user.VerifiedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return true;
        });

    public Task UpdateLastLoginAsync(int userId) =>
        GuardAsync("UpdateLastLogin", async () =>
        {
            await using var db = await _database.OpenContextAsync();

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user is null)
                return true;

            user.LastLoginAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return true;
        });

    // Use after a Firebase password reset so the offline hash doesn't go stale.
    public Task UpdatePasswordAsync(string email, string hash, string salt) =>
     GuardAsync("UpdatePassword", async () =>
     {
         await using var db = await _database.OpenContextAsync();

         var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
         if (user is null)
             return true;

         user.PasswordHash = hash;
         user.PasswordSalt = salt;
         await db.SaveChangesAsync();
         return true;
     });

    // Logs any failure with its stack trace, then rethrows so the caller (ViewModel) can show a message.
    private static async Task<T> GuardAsync<T>(string operation, Func<Task<T>> work)
    {
        try
        {
            return await work();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, $"[Users] {operation} failed");
            throw;
        }
    }

    //method for auto sign in
    public Task<User?> GetUserByIdAsync(int id) =>
    GuardAsync("GetUserById", async () =>
    {
        await using var db = await _database.OpenContextAsync();
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
    });
    public Task<User> AddFromFirebaseAsync(
        string email, string firebaseUid, string firstName, string lastName,
        string contactNumber, string fireStation,
        string passwordHash, string passwordSalt) =>
        GuardAsync("AddFromFirebase", async () =>
        {
            await using var db = await _database.OpenContextAsync();

            var user = new User
            {
                Email = email,
                FirebaseUid = firebaseUid,
                FirstName = firstName,
                LastName = lastName,
                ContactNumber = contactNumber,
                FireStation = fireStation,
                PasswordHash = passwordHash,
                PasswordSalt = passwordSalt,
                IsEmailVerified = true,
                VerifiedAt = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
            };

            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user;
        });
}