namespace BudgetBoard.Service.Models;

public class WidgetSettingsUpdateRequest : IWidgetSettingsUpdateRequest
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public int? LgX { get; set; } = null;
    public int? LgY { get; set; } = null;
    public int? LgW { get; set; } = null;
    public int? LgH { get; set; } = null;
    public int? SmY { get; set; } = null;
    public int? SmH { get; set; } = null;
    public OptionalField<System.Text.Json.JsonElement?> Configuration { get; set; } =
        new OptionalField<System.Text.Json.JsonElement?>();
}
