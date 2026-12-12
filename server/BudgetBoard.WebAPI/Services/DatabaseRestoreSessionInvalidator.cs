using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.WebAPI.Services;

public sealed class DatabaseRestoreSessionInvalidator(UserDataContext userDataContext)
{
    public async Task InvalidateAllAsync(CancellationToken cancellationToken)
    {
        var userIds = await userDataContext.Users
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

        foreach (var userId in userIds)
        {
            var trackedUser = userDataContext.Users.Local.FirstOrDefault(user =>
                user.Id == userId
            );
            if (trackedUser is not null)
            {
                trackedUser.SecurityStamp = Guid.NewGuid().ToString();
                continue;
            }

            var user = new ApplicationUser
            {
                Id = userId,
                SecurityStamp = Guid.NewGuid().ToString(),
            };
            userDataContext.Users.Attach(user);
            userDataContext.Entry(user).Property(existingUser => existingUser.SecurityStamp).IsModified =
                true;
        }

        await userDataContext.SaveChangesAsync(cancellationToken);
    }
}
