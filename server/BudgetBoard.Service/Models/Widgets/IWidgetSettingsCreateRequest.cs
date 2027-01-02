namespace BudgetBoard.Service.Models;

public interface IWidgetSettingsCreateRequest
{
    string WidgetType { get; }
    int? LgX { get; }
    int? LgY { get; }
    int? LgW { get; }
    int? LgH { get; }
    int? SmY { get; }
    int? SmH { get; }
}
