using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace BudgetBoard.WebAPI.Models;

public sealed class OidcProvisionRequest
{
    [Required]
    [JsonPropertyName("provisioningToken")]
    public string ProvisioningToken { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [EmailAddress]
    [JsonPropertyName("recoveryEmail")]
    public string? RecoveryEmail { get; set; }
}
