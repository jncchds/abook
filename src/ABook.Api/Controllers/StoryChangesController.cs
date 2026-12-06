using ABook.Core.Interfaces;
using ABook.Core.Localization;
using ABook.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ABook.Api.Controllers;

/// <summary>
/// How characters and locations change over the book (<see cref="StoryChange"/>): what is true of one from a chapter on.
/// </summary>
[ApiController]
[Route("api/books/{bookId:int}/changes")]
[Authorize]
public class StoryChangesController(IBookRepository repo) : ControllerBase
{
    /// <summary>A change of exactly one character or location, from <see cref="FromChapterId"/> on.</summary>
    public sealed record ChangeRequest(int? CharacterCardId, int? LocationCardId, int FromChapterId, string Description);

    [HttpGet]
    public async Task<IActionResult> GetAll(int bookId, [FromQuery] bool includeArchived = false) =>
        Ok(await repo.GetStoryChangesAsync(bookId, includeArchived));

    [HttpPost]
    public async Task<IActionResult> Create(int bookId, [FromBody] ChangeRequest req)
    {
        if (await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, repo) is { } error) return error;
        if (await RequestErrorAsync(bookId, req) is { } invalid) return invalid;
        var created = await repo.AddStoryChangeAsync(new StoryChange
        {
            BookId = bookId,
            CharacterCardId = req.CharacterCardId,
            LocationCardId = req.LocationCardId,
            FromChapterId = req.FromChapterId,
            Description = req.Description.Trim(),
        });
        return Ok(created);
    }

    /// <summary>Changes the chapter a change holds from and its text (its subject stays).</summary>
    [HttpPut("{changeId:int}")]
    public async Task<IActionResult> Update(int bookId, int changeId, [FromBody] ChangeRequest req)
    {
        if (await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, repo) is { } error) return error;
        var change = await FindAsync(bookId, changeId);
        if (change is null) return NotFound();
        if (await RequestErrorAsync(bookId, req with { CharacterCardId = change.CharacterCardId, LocationCardId = change.LocationCardId }) is { } invalid)
            return invalid;
        change.FromChapterId = req.FromChapterId;
        change.Description = req.Description.Trim();
        await repo.UpdateStoryChangeAsync(change);
        return Ok(change);
    }

    [HttpPost("{changeId:int}/archive")]
    public Task<IActionResult> Archive(int bookId, int changeId) => SetArchivedAsync(bookId, changeId, true);

    [HttpPost("{changeId:int}/restore")]
    public Task<IActionResult> Restore(int bookId, int changeId) => SetArchivedAsync(bookId, changeId, false);

    private async Task<IActionResult> SetArchivedAsync(int bookId, int changeId, bool archived)
    {
        if (await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, repo) is { } error) return error;
        var change = await FindAsync(bookId, changeId);
        if (change is null) return NotFound();
        change.IsArchived = archived;
        await repo.UpdateStoryChangeAsync(change);
        return Ok(change);
    }

    private async Task<StoryChange?> FindAsync(int bookId, int changeId) =>
        (await repo.GetStoryChangesAsync(bookId, includeArchived: true)).FirstOrDefault(c => c.Id == changeId);

    private async Task<IActionResult?> RequestErrorAsync(int bookId, ChangeRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Description)) return BadRequest(new { message = Texts.T("content.changeNeedsText") });
        if ((req.CharacterCardId is null) == (req.LocationCardId is null))
            return BadRequest(new { message = Texts.T("content.changeNeedsSubject") });
        if (await repo.GetChapterAsync(bookId, req.FromChapterId) is not { IsArchived: false })
            return BadRequest(new { message = Texts.T("content.changeNoChapter") });
        var subjectExists = req.CharacterCardId is int c
            ? (await repo.GetCharacterCardsAsync(bookId)).Any(x => x.Id == c)
            : (await repo.GetLocationsAsync(bookId)).Any(x => x.Id == req.LocationCardId);
        return subjectExists ? null : BadRequest(new { message = Texts.T("content.changeNeedsSubject") });
    }
}
