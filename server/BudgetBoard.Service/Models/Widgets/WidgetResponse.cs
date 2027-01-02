namespace BudgetBoard.Service.Models;

public class WidgetResponse() : IWidgetResponse
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public string WidgetType { get; set; } = string.Empty;
    public int LgX { get; set; } = 0;
    public int LgY { get; set; } = 0;
    public int LgW { get; set; } = 4;
    public int LgH { get; set; } = 5;
    public int SmY { get; set; } = 0;
    public int SmH { get; set; } = 5;
    public string Configuration { get; set; } = string.Empty;
    public Guid UserID { get; set; } = Guid.Empty;
}
