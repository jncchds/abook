using System.Reflection;
using System.Security.Claims;
using ABook.Api.Auth;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace ABook.Tests;

/// <summary><see cref="BookOwnershipFilter"/>: every {bookId} route is the owner's only.</summary>
public class BookOwnershipFilterTests
{
    private class FakeRepo : DispatchProxy
    {
        public Book? Book;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            nameof(IBookRepository.GetByIdAsync) => Task.FromResult(Book?.Id == (int)args![0]! ? Book : null),
            _ => throw new NotSupportedException(method.Name),
        };
    }

    private class TestController : ControllerBase;

    private static async Task<(IActionResult? Result, bool Ran)> RunAsync(int? ownerId, int userId, string? bookId, params object[] metadata)
    {
        var repo = DispatchProxy.Create<IBookRepository, FakeRepo>();
        ((FakeRepo)(object)repo).Book = new Book { Id = 7, UserId = ownerId };
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test")),
        };
        var route = new RouteData();
        if (bookId is not null) route.Values["bookId"] = bookId;
        var action = new ActionContext(http, route, new Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor { EndpointMetadata = metadata.ToList() });
        var controller = new TestController { ControllerContext = new ControllerContext(action) };
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), controller);
        var ran = false;
        await new BookOwnershipFilter(repo).OnActionExecutionAsync(context, () =>
        {
            ran = true;
            return Task.FromResult(new ActionExecutedContext(action, [], controller));
        });
        return (context.Result, ran);
    }

    [Fact]
    public async Task Owner_gets_through()
    {
        var (result, ran) = await RunAsync(ownerId: 1, userId: 1, bookId: "7");
        Assert.True(ran);
        Assert.Null(result);
    }

    [Fact]
    public async Task Someone_else_is_refused()
    {
        var (result, ran) = await RunAsync(ownerId: 1, userId: 2, bookId: "7");
        Assert.False(ran);
        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Missing_book_is_not_found()
    {
        var (result, ran) = await RunAsync(ownerId: 1, userId: 1, bookId: "8");
        Assert.False(ran);
        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Routes_without_a_book_and_anonymous_endpoints_are_left_alone()
    {
        Assert.True((await RunAsync(ownerId: 1, userId: 2, bookId: null)).Ran);
        Assert.True((await RunAsync(ownerId: 1, userId: 2, bookId: "7", new AllowAnonymousAttribute())).Ran);
    }
}
