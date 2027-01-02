using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Helpers;

internal static class SoftDeleteExtensions
{
    /// <summary>
    /// For loaded entities. Queries cannot be translated through this, so they use
    /// <see cref="NotDeleted{T}(IQueryable{T})"/>.
    /// </summary>
    internal static bool IsDeleted(this ISoftDeletable? item) => item?.Deleted is not null;

    internal static IEnumerable<T> NotDeleted<T>(this IEnumerable<T> items)
        where T : ISoftDeletable => items.Where(item => !item.IsDeleted());

    internal static IQueryable<T> NotDeleted<T>(this IQueryable<T> query)
        where T : class, ISoftDeletable => query.Where(item => item.Deleted == null);
}
