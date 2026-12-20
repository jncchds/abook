using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Localization;
using ABook.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ABook.Api.Controllers;

/// <summary>
/// The book's sections: parts of the plan spanning one or more chapters. Structure changes (move, archive, restore)
/// renumber the book and are refused while an agent run works on it.
/// </summary>
[ApiController]
[Route("api/books/{bookId:int}/sections")]
[Authorize]
public class SectionsController(IBookRepository repo, BookContentService content) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(int bookId, [FromQuery] bool includeArchived = false) =>
        Ok(await repo.GetSectionsAsync(bookId, includeArchived));

    /// <summary>
    /// Sets the section's plan and/or how many chapters it is planned for. A section with a single chapter whose plan
    /// matches the section's passes the change to that chapter too (saved as a chapter version). Fields left
    /// out (null) keep their values; with only <see cref="UpdateSectionRequest.PlannedChapters"/> given, the plan is kept.
    /// </summary>
    [HttpPut("{sectionId:int}")]
    public Task<IActionResult> Update(int bookId, int sectionId, [FromBody] UpdateSectionRequest req)
    {
        if (req.PlannedChapters is < 1)
            return Task.FromResult<IActionResult>(BadRequest(new { message = Texts.T("api.chaptersRange") }));
        var changes = new Dictionary<string, string>();
        void Set(string key, string? value) { if (value is not null) changes[key] = value; }
        Set("title", req.Title);
        Set("outline", req.Outline);
        Set("povCharacter", req.PovCharacter);
        Set("charactersInvolved", req.CharactersInvolved);
        Set("plotThreads", req.PlotThreads);
        Set("foreshadowingNotes", req.ForeshadowingNotes);
        Set("payoffNotes", req.PayoffNotes);
        Set(BookContentRender.MustIncludeField, req.MustInclude);
        Set("innerLine", req.InnerLine);
        Set("keepOut", req.KeepOut);
        Set("storyDate", req.StoryDate);
        Set(BookContentRender.PlannedChaptersField, req.PlannedChapters?.ToString());
        return Run(bookId, sectionId, busyCheck: false, () => content.UpdateSectionPlanAsync(bookId, sectionId, changes, EditSources.User));
    }

    [HttpPost("{sectionId:int}/move")]
    public Task<IActionResult> Move(int bookId, int sectionId, [FromBody] MoveSectionRequest req) =>
        Run(bookId, sectionId, busyCheck: true,
            () => content.MoveSectionAsync(bookId, sectionId, req.AtStart ? null : req.AfterSectionId));

    [HttpPost("{sectionId:int}/archive")]
    public Task<IActionResult> Archive(int bookId, int sectionId) =>
        Run(bookId, sectionId, busyCheck: true, () => content.ArchiveSectionAsync(bookId, sectionId));

    [HttpPost("{sectionId:int}/restore")]
    public Task<IActionResult> Restore(int bookId, int sectionId) =>
        Run(bookId, sectionId, busyCheck: true, () => content.RestoreSectionAsync(bookId, sectionId));

    private async Task<IActionResult> Run(int bookId, int sectionId, bool busyCheck, Func<Task<ContentChange>> action)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, repo);
        if (ownershipError is not null) return ownershipError;
        if (await repo.GetSectionAsync(bookId, sectionId) is null) return NotFound();
        try
        {
            if (busyCheck) content.EnsureNoActiveRun(bookId);
            var change = await action();
            return Ok(new
            {
                note = change.Note,
                sections = await repo.GetSectionsAsync(bookId, includeArchived: true),
                chapters = await repo.GetChaptersAsync(bookId, includeArchived: true),
            });
        }
        catch (BookContentService.BookBusyException ex) { return Conflict(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
}

/// <param name="CharactersInvolved">Comma-separated names.</param>
/// <param name="PlotThreads">Comma-separated plot thread names.</param>
/// <param name="MustInclude">The agreed details, one per line (<see cref="ChapterBrief"/>).</param>
/// <param name="PlannedChapters">
/// How many chapters the section is planned for: 1 up (more than <see cref="Section.RecommendedMaxChapters"/> is allowed,
/// only not recommended). Null keeps it.
/// </param>
public record UpdateSectionRequest(string? Title = null, string? Outline = null, string? PovCharacter = null,
    string? CharactersInvolved = null, string? PlotThreads = null, string? ForeshadowingNotes = null,
    string? PayoffNotes = null, int? PlannedChapters = null, string? MustInclude = null, string? InnerLine = null,
    string? KeepOut = null, string? StoryDate = null);
public record MoveSectionRequest(int? AfterSectionId, bool AtStart = false);
