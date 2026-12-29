using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Controllers;

[Route("api/[controller]")]
[ApiController]
public class RecurringRuleController(
    ILogger<RecurringRuleController> logger,
    UserManager<ApplicationUser> userManager,
    IRecurringRuleService recurringRuleService,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer
) : ApiControllerBase<RecurringRuleController>(logger, logLocalizer, responseLocalizer)
{
    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Create([FromBody] RecurringRuleCreateRequest request)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.CreateRecurringRuleAsync(
                parsedUserId,
                request,
                request.TransactionIDs
            );
            return Ok();
        });
    }

    [HttpPost("from-transaction/{transactionID:guid}")]
    [Authorize]
    public async Task<IActionResult> CreateFromTransaction(
        Guid transactionID,
        [FromBody] RecurringRuleCreateRequest request
    )
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.CreateRecurringRuleAsync(
                parsedUserId,
                request,
                [transactionID]
            );
            return Ok();
        });
    }

    [HttpPost("preview")]
    [Authorize]
    public async Task<IActionResult> Preview([FromBody] RecurringRulePreviewRequest request)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(await recurringRuleService.PreviewRecurringRuleAsync(parsedUserId, request));
        });
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Read()
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(await recurringRuleService.ReadRecurringRulesAsync(parsedUserId));
        });
    }

    [HttpGet("forecast")]
    [Authorize]
    public async Task<IActionResult> Forecast([FromQuery] DateOnly month)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(await recurringRuleService.ReadForecastAsync(parsedUserId, month));
        });
    }

    [HttpGet("payments")]
    [Authorize]
    public async Task<IActionResult> MonthPayments([FromQuery] DateOnly? month)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(await recurringRuleService.ReadMonthPaymentsAsync(parsedUserId, month));
        });
    }

    [HttpGet("{recurringRuleID:guid}/payments/{dueDate}/candidates")]
    [Authorize]
    public async Task<IActionResult> ReadPaymentCandidates(Guid recurringRuleID, DateOnly dueDate)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(
                await recurringRuleService.ReadPaymentCandidatesAsync(
                    parsedUserId,
                    recurringRuleID,
                    dueDate
                )
            );
        });
    }

    [HttpGet("{recurringRuleID:guid}/transactions")]
    [Authorize]
    public async Task<IActionResult> ReadTransactions(Guid recurringRuleID)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(
                await recurringRuleService.ReadTransactionsAsync(parsedUserId, recurringRuleID)
            );
        });
    }

    [HttpPut]
    [Authorize]
    public async Task<IActionResult> Update([FromBody] RecurringRuleUpdateRequest request)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.UpdateRecurringRuleAsync(parsedUserId, request);
            return Ok();
        });
    }

    [HttpDelete]
    [Authorize]
    public async Task<IActionResult> Delete([FromQuery] Guid recurringRuleID)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.DeleteRecurringRuleAsync(parsedUserId, recurringRuleID);
            return Ok();
        });
    }

    [HttpPost("{recurringRuleID:guid}/transactions")]
    [Authorize]
    public async Task<IActionResult> AssignTransactions(
        Guid recurringRuleID,
        [FromBody] IEnumerable<Guid> transactionIDs
    )
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.AssignTransactionsAsync(
                parsedUserId,
                recurringRuleID,
                transactionIDs
            );
            return Ok();
        });
    }

    [HttpGet("{recurringRuleID:guid}/matches")]
    [Authorize]
    public async Task<IActionResult> ReadMatches(Guid recurringRuleID)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(await recurringRuleService.ReadMatchesAsync(parsedUserId, recurringRuleID));
        });
    }

    [HttpPost("{recurringRuleID:guid}/exclusions")]
    [Authorize]
    public async Task<IActionResult> ExcludeTransactions(
        Guid recurringRuleID,
        [FromBody] IEnumerable<Guid> transactionIDs
    )
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.ExcludeTransactionsAsync(
                parsedUserId,
                recurringRuleID,
                transactionIDs
            );
            return Ok();
        });
    }

    [HttpPost("{recurringRuleID:guid}/skips/{dueDate}")]
    [Authorize]
    public async Task<IActionResult> SkipPayment(Guid recurringRuleID, DateOnly dueDate)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.SkipPaymentAsync(parsedUserId, recurringRuleID, dueDate);
            return Ok();
        });
    }

    [HttpDelete("{recurringRuleID:guid}/skips/{dueDate}")]
    [Authorize]
    public async Task<IActionResult> UndoSkipPayment(Guid recurringRuleID, DateOnly dueDate)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.UndoSkipPaymentAsync(parsedUserId, recurringRuleID, dueDate);
            return Ok();
        });
    }

    [HttpDelete("transactions/{transactionID:guid}")]
    [Authorize]
    public async Task<IActionResult> UnassignTransaction(Guid transactionID)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await recurringRuleService.UnassignTransactionAsync(parsedUserId, transactionID);
            return Ok();
        });
    }
}
