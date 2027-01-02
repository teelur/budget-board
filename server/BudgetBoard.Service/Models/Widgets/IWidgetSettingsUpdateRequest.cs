namespace BudgetBoard.Service.Models;

public interface IWidgetSettingsUpdateRequest
{
    Guid ID { get; }
    int? LgX { get; }
    int? LgY { get; }
    int? LgW { get; }
    int? LgH { get; }
    int? SmY { get; }
    int? SmH { get; }
    OptionalField<System.Text.Json.JsonElement?> Configuration { get; }
}
