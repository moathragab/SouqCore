using SouqCore.Domain.Common;
using SouqCore.Domain.Enums;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Platform user supporting Customer, Vendor, and Admin roles with strict role separation and preferences.
/// </summary>
public sealed class User : AggregateRoot
{
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public string? GoogleSubject { get; private set; }
    public string? PhoneNumber { get; private set; }
    public string PreferredLanguage { get; private set; } = "en";
    public bool NotifyOrderUpdates { get; private set; } = true;
    public bool NotifyPromotions { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private User() { }

    public static User Create(
        string email,
        string fullName,
        string passwordHash,
        UserRole role,
        DateTimeOffset utcNow,
        string? googleSubject = null)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            throw new DomainRuleViolationException("USER_EMAIL_INVALID", "A valid email address is required.");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainRuleViolationException("USER_NAME_REQUIRED", "Full name is required.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash) && string.IsNullOrWhiteSpace(googleSubject))
        {
            throw new DomainRuleViolationException(
                "USER_CREDENTIALS_REQUIRED",
                "Either a password hash or external identity subject is required.");
        }

        return new User
        {
            Id = Guid.NewGuid(),
            Email = email.Trim().ToLowerInvariant(),
            FullName = fullName.Trim(),
            PasswordHash = passwordHash,
            Role = role,
            GoogleSubject = string.IsNullOrWhiteSpace(googleSubject) ? null : googleSubject.Trim(),
            PreferredLanguage = "en",
            NotifyOrderUpdates = true,
            NotifyPromotions = false,
            IsActive = true,
            CreatedAtUtc = utcNow
        };
    }

    public void UpdateProfile(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainRuleViolationException("USER_NAME_REQUIRED", "Full name is required.");
        }

        FullName = fullName.Trim();
    }

    public void UpdateSettings(
        string fullName,
        string? phoneNumber,
        string preferredLanguage,
        bool notifyOrderUpdates,
        bool notifyPromotions)
    {
        UpdateProfile(fullName);
        PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
        PreferredLanguage = string.Equals(preferredLanguage, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
        NotifyOrderUpdates = notifyOrderUpdates;
        NotifyPromotions = notifyPromotions;
    }

    public void ChangePasswordHash(string newPasswordHash)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
        {
            throw new DomainRuleViolationException("USER_PASSWORD_REQUIRED", "Password hash cannot be empty.");
        }

        PasswordHash = newPasswordHash;
    }

    public void LinkGoogleSubject(string subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new DomainRuleViolationException("GOOGLE_SUBJECT_REQUIRED", "Google subject cannot be empty.");
        }

        GoogleSubject = subject.Trim();
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}
