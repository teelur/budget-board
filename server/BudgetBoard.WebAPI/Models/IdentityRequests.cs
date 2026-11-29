using System.ComponentModel.DataAnnotations;

namespace BudgetBoard.WebAPI.Models;

public sealed class LocalRegisterRequest
{
    [Required]
    public string? Username { get; set; }

    public string? Email { get; set; }

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed class LocalLoginRequest
{
    public string? Username { get; set; }

    [Required]
    public string Password { get; set; } = string.Empty;

    public string? TwoFactorCode { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("recoveryCode")]
    public string? TwoFactorRecoveryCode { get; set; }
}

public sealed class UsernameResendConfirmationRequest
{
    [Required]
    public string? Username { get; set; }
}
