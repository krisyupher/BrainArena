using BrainArena.Domain.Enums;

namespace BrainArena.Domain.Entities;

public class User
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public required string PasswordHash { get; set; }
    public required string DisplayName { get; set; }
    public UserRole Role { get; set; } = UserRole.Player;

    /// <summary>Google account id (the ID token's `sub`) when the user signs in with Google.</summary>
    public string? GoogleSubject { get; set; }

    /// <summary>Facebook user id when the user signs in with Facebook.</summary>
    public string? FacebookId { get; set; }

    /// <summary>E.164 phone number (e.g. +573001234567), set once it has been verified by SMS code.</summary>
    public string? PhoneNumber { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
