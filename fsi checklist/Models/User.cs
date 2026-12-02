using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace fsi_checklist.Models;

[Table("users")]
public class User
{
    [Key, Column("id")]
    public int Id { get; set; }

    [Column("last_name")] public string LastName { get; set; } = string.Empty;
    [Column("first_name")] public string FirstName { get; set; } = string.Empty;
    [Column("email")] public string Email { get; set; } = string.Empty;   // stored lowercase
    [Column("contact_number")] public string ContactNumber { get; set; } = string.Empty;
    [Column("fire_station")] public string FireStation { get; set; } = string.Empty;

    [Column("password_hash")] public string PasswordHash { get; set; } = string.Empty;
    [Column("password_salt")] public string PasswordSalt { get; set; } = string.Empty;

    [Column("firebase_uid")] public string? FirebaseUid { get; set; }
    [Column("is_email_verified")] public bool IsEmailVerified { get; set; }
    [Column("verified_at")] public DateTime? VerifiedAt { get; set; }

    [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Column("last_login_at")] public DateTime? LastLoginAt { get; set; }
}