using ABook.Core.Interfaces;
using ABook.Core.Localization;
using ABook.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ABook.Api.Controllers;

/// <summary>The book's locations: places with a description and their own rules (see <see cref="LocationCard"/>).</summary>
[ApiController]
[Route("api/books/{bookId:int}/locations")]
[Authorize]
public class LocationsController(IBookRepository repo) : ControllerBase
{
    public sealed record LocationRequest(string Name, string? Description, string? Rules, string? Notes);

    [HttpGet]
    public async Task<IActionResult> GetAll(int bookId, [FromQuery] bool includeArchived = false) =>
        Ok(await repo.GetLocationsAsync(bookId, includeArchived));

    [HttpPost]
    public async Task<IActionResult> Create(int bookId, [FromBody] LocationRequest req)
    {
        if (await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, repo) is { } error) return error;
        if (await NameErrorAsync(bookId, req.Name, null) is { } nameError) return nameError;
        var created = await repo.AddLocationAsync(Apply(new LocationCard { BookId = bookId }, req));
        return Ok(created);
    }

    [HttpPut("{locationId:int}")]
    public async Task<IActionResult> Update(int bookId, int locationId, [FromBody] LocationRequest req)
    {
        if (await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, repo) is { } error) return error;
        var location = await FindAsync(bookId, locationId);
        if (location is null) return NotFound();
        if (await NameErrorAsync(bookId, req.Name, locationId) is { } nameError) return nameError;
        await repo.UpdateLocationAsync(Apply(location, req));
        return Ok(location);
    }

    [HttpPost("{locationId:int}/archive")]
    public Task<IActionResult> Archive(int bookId, int locationId) => SetArchivedAsync(bookId, locationId, true);

    [HttpPost("{locationId:int}/restore")]
    public Task<IActionResult> Restore(int bookId, int locationId) => SetArchivedAsync(bookId, locationId, false);

    private async Task<IActionResult> SetArchivedAsync(int bookId, int locationId, bool archived)
    {
        if (await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, repo) is { } error) return error;
        var location = await FindAsync(bookId, locationId);
        if (location is null) return NotFound();
        if (!archived && await NameErrorAsync(bookId, location.Name, locationId) is { } nameError) return nameError;
        location.IsArchived = archived;
        await repo.UpdateLocationAsync(location);
        return Ok(location);
    }

    private async Task<LocationCard?> FindAsync(int bookId, int locationId) =>
        (await repo.GetLocationsAsync(bookId, includeArchived: true)).FirstOrDefault(l => l.Id == locationId);

    /// <summary>A location needs a name, unique among the book's active locations (the chat finds them by name).</summary>
    private async Task<IActionResult?> NameErrorAsync(int bookId, string? name, int? exceptId)
    {
        if (string.IsNullOrWhiteSpace(name)) return BadRequest(new { message = Texts.T("content.locationNeedsName") });
        var taken = (await repo.GetLocationsAsync(bookId))
            .Any(l => l.Id != exceptId && l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        return taken ? Conflict(new { message = Texts.T("api.locationNameTaken", new { name = name.Trim() }) }) : null;
    }

    private static LocationCard Apply(LocationCard location, LocationRequest req)
    {
        location.Name = req.Name.Trim();
        location.Description = req.Description?.Trim() ?? "";
        location.Rules = req.Rules?.Trim() ?? "";
        location.Notes = req.Notes?.Trim() ?? "";
        return location;
    }
}
