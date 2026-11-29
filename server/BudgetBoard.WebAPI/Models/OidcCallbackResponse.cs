using System.Text.Json.Serialization;

namespace BudgetBoard.WebAPI.Models
{
    public class OidcCallbackResponse
    {
        public bool Success { get; set; }

        [JsonPropertyName("requiresUsername")]
        public bool RequiresUsername { get; set; }

        [JsonPropertyName("provisioningToken")]
        public string? ProvisioningToken { get; set; }

        [JsonPropertyName("suggestedRecoveryEmail")]
        public string? SuggestedRecoveryEmail { get; set; }

        [JsonPropertyName("emailConfirmationRequired")]
        public bool EmailConfirmationRequired { get; set; }

        public string? Error { get; set; }
    }
}
