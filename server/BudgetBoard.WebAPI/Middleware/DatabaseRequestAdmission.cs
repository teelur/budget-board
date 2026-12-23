using System.Threading.RateLimiting;

namespace BudgetBoard.WebAPI.Middleware;

public sealed class DatabaseRequestAdmission(RateLimitLease requestLease) : IAsyncDisposable
{
    private IAsyncDisposable? databaseLease;
    private bool released;

    public void SetDatabaseLease(IAsyncDisposable lease) => databaseLease = lease;

    public async ValueTask DisposeAsync()
    {
        if (released)
        {
            return;
        }

        released = true;
        try
        {
            if (databaseLease is not null)
            {
                await databaseLease.DisposeAsync();
            }
        }
        finally
        {
            requestLease.Dispose();
        }
    }
}
