namespace BudgetBoard.Service.Models;

public class WidgetSettingsCreateRequest : IWidgetSettingsCreateRequest
{
    public string WidgetType { get; set; } = string.Empty;
    public int? LgX { get; set; } = null;
    public int? LgY { get; set; } = null;
    public int? LgW { get; set; } = null;
    public int? LgH { get; set; } = null;
    public int? SmY { get; set; } = null;
    public int? SmH { get; set; } = null;
}
