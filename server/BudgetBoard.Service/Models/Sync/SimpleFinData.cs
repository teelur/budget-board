namespace BudgetBoard.Service.Models;

public class SimpleFinData : ISimpleFinData
{
    public string Auth { get; init; } = string.Empty;
    public string BaseUrl { get; init; } = string.Empty;

    public SimpleFinData(string auth, string baseUrl)
    {
        Auth = auth;
        BaseUrl = baseUrl;
    }
}
