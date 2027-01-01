namespace BudgetBoard.Database.Models;

public class WidgetSettings
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string WidgetType { get; set; }

    /// <summary>
    /// Grid position and size on large screens. Positions are 0-based.
    /// </summary>
    public int LgX { get; set; } = 0;

    public int LgY { get; set; } = 0;

    public int LgW { get; set; } = 4;

    public int LgH { get; set; } = 5;

    /// <summary>
    /// Grid row and height on small screens.
    /// </summary>
    public int SmY { get; set; } = 0;

    public int SmH { get; set; } = 5;

    /// <summary>
    /// JSON options specific to the widget type.
    /// </summary>
    public string? Configuration { get; set; } = null;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
