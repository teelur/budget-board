namespace BudgetBoard.Service.Models;

public interface IWidgetResponse
{
    Guid ID { get; }
    string WidgetType { get; }
    int LgX { get; }
    int LgY { get; }
    int LgW { get; }
    int LgH { get; }
    int SmY { get; }
    int SmH { get; }
    string Configuration { get; }
    Guid UserID { get; }
}
