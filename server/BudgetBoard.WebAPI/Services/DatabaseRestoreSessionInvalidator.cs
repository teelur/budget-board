using BudgetBoard.Database.Data;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.WebAPI.Services;

public sealed class DatabaseRestoreSessionInvalidator(UserDataContext userDataContext)
{
    public async Task InvalidateAllAsync(CancellationToken cancellationToken)
    {
        var users = await userDataContext.Users.ToListAsync(cancellationToken);
        foreach (var user in users)
        {
            user.SecurityStamp = Guid.NewGuid().ToString();
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
        }

        await userDataContext.SaveChangesAsync(cancellationToken);
    }
}
