using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Interfaces;

/// <summary>
/// Service for managing transaction categories.
/// </summary>
public interface ITransactionCategoryService
{
    /// <summary>
    /// Creates a new transaction category for the specified user.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="request">The category creation details.</param>
    Task CreateTransactionCategoryAsync(Guid userGuid, ITransactionCategoryCreateRequest request);

    /// <summary>
    /// Retrieves transaction categories for the specified user.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <returns>A collection of category details.</returns>
    Task<IReadOnlyList<ITransactionCategoryResponse>> ReadTransactionCategoriesAsync(Guid userGuid);

    /// <summary>
    /// Updates an existing transaction category.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="request">The category update details.</param>
    Task UpdateTransactionCategoryAsync(Guid userGuid, ITransactionCategoryUpdateRequest request);

    /// <summary>
    /// Sets the emoji displayed for a transaction category.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="request">The category icon details. An empty icon removes the emoji.</param>
    Task SetTransactionCategoryIconAsync(
        Guid userGuid,
        ITransactionCategoryIconUpdateRequest request
    );

    /// <summary>
    /// Clears built-in category references from the user's transactions and custom categories.
    /// "Goals" is kept as a custom category while a goal's category is in it.
    /// This only changes the current EF unit of work; the caller owns SaveChangesAsync.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    Task ClearBuiltInTransactionCategoryReferencesAsync(Guid userGuid);

    /// <summary>
    /// Removes the custom "Goals" category that stands in for the built-in one while those are
    /// disabled, so the built-in one takes its place. References are by name and stay as they are.
    /// This only changes the current EF unit of work; the caller owns SaveChangesAsync.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    Task RemoveCustomGoalsCategoryAsync(Guid userGuid);

    /// <summary>
    /// Deletes a transaction category.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="guid">The unique identifier of the category to delete.</param>
    Task DeleteTransactionCategoryAsync(Guid userGuid, Guid guid);

    /// <summary>
    /// Deletes a custom category without losing history: its transactions and rules move to its
    /// parent category, and its budgets and icon are removed. Changes the caller has made to the
    /// same unit of work are saved with it.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="guid">The unique identifier of the category to delete.</param>
    Task DeleteTransactionCategoryIntoParentAsync(Guid userGuid, Guid guid);
}
