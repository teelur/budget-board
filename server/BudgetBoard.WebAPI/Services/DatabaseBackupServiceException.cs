namespace BudgetBoard.WebAPI.Services;

public sealed class DatabaseBackupServiceException(string code, int statusCode)
    : InvalidOperationException(code)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}
