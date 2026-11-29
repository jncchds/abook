using ABook.Api.Controllers;
using ABook.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ABook.Api.Auth;

/// <summary>
/// Every controller action whose route has a <c>{bookId}</c> runs only for the book's owner (or a book without an
/// owner) — the same rule as <see cref="ControllerExtensions.RequireBookOwnershipAsync"/>, applied once for all of them
/// so no endpoint can forget it. Anonymous endpoints (public library, Telegram webhook) are left alone.
/// </summary>
public sealed class BookOwnershipFilter(IBookRepository repo) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.Controller is ControllerBase controller
            && context.RouteData.Values.TryGetValue("bookId", out var raw) && int.TryParse(raw?.ToString(), out var bookId)
            && !context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any()
            && await controller.RequireBookOwnershipAsync(bookId, repo) is { } denied)
        {
            context.Result = denied;
            return;
        }
        await next();
    }
}
