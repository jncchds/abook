using ABook.Api.Services;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ABook.Api.Controllers;

/// <summary>
/// The book's clarifications: answered planning questions and author notes. Active ones are appended to
/// the premise in every prompt; archived ones are kept for reference only.
/// </summary>
[ApiController]
[Route("api/books/{bookId:int}/clarifications")]
[Authorize]
public class ClarificationsController : ControllerBase
{
    private readonly IBookRepository _repo;
    private readonly ClarificationService _clarifications;

    public ClarificationsController(IBookRepository repo, ClarificationService clarifications)
    {
        _repo = repo;
        _clarifications = clarifications;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(int bookId, [FromQuery] bool includeArchived = false)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo);
        if (ownershipError is not null) return ownershipError;
        return Ok(await _repo.GetClarificationsAsync(bookId, includeArchived));
    }

    [HttpPost]
    public async Task<IActionResult> Create(int bookId, [FromBody] ClarificationRequest req)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo);
        if (ownershipError is not null) return ownershipError;
        if (Invalid(req) is { } bad) return bad;
        var clarification = new Clarification { BookId = bookId, Question = req.Question.Trim(), Answer = req.Answer.Trim() };
        if (await ApplyScopeAsync(bookId, clarification, req) is { } badScope) return badScope;

        var created = await _repo.AddClarificationAsync(clarification);
        return Ok(await _repo.GetClarificationAsync(bookId, created.Id));
    }

    [HttpPut("{clarificationId:int}")]
    public async Task<IActionResult> Update(int bookId, int clarificationId, [FromBody] ClarificationRequest req)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo);
        if (ownershipError is not null) return ownershipError;
        if (Invalid(req) is { } bad) return bad;

        var clarification = await _repo.GetClarificationAsync(bookId, clarificationId);
        if (clarification is null) return NotFound();
        if (await ApplyScopeAsync(bookId, clarification, req) is { } badScope) return badScope;
        // Answering the last open question closes the round and resumes a waiting planning run.
        await _clarifications.UpdateAsync(clarification, req.Question, req.Answer, archived: null);
        return Ok(await _repo.GetClarificationAsync(bookId, clarificationId));
    }

    /// <summary>
    /// The notes whose chapter range ends right before or starts right after <paramref name="chapterId"/> — after the
    /// author inserts that chapter, the UI offers to extend them (<c>extendEnd</c>: move the range's end, else its start).
    /// </summary>
    [HttpGet("adjacent/{chapterId:int}")]
    public async Task<IActionResult> GetAdjacent(int bookId, int chapterId)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo);
        if (ownershipError is not null) return ownershipError;
        var chapters = (await _repo.GetChaptersAsync(bookId)).ToList();
        if (chapters.FirstOrDefault(c => c.Id == chapterId) is not { } chapter) return NotFound();
        var adjacent = ClarificationScope.AdjacentTo(chapter, chapters, await _repo.GetClarificationsAsync(bookId));
        return Ok(adjacent.Select(a => new { clarification = a.Clarification, extendEnd = a.ExtendEnd }));
    }

    [HttpGet("{clarificationId:int}/history")]
    public async Task<IActionResult> GetHistory(int bookId, int clarificationId)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo);
        if (ownershipError is not null) return ownershipError;
        if (await _repo.GetClarificationAsync(bookId, clarificationId) is null) return NotFound();
        return Ok(await _repo.GetClarificationVersionsAsync(bookId, clarificationId));
    }

    [HttpPost("{clarificationId:int}/history/{versionId:int}/restore")]
    public async Task<IActionResult> RestoreVersion(int bookId, int clarificationId, int versionId)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo);
        if (ownershipError is not null) return ownershipError;
        try { return Ok(await _repo.RestoreClarificationVersionAsync(bookId, clarificationId, versionId)); }
        catch (InvalidOperationException) { return NotFound(); }
    }

    [HttpPost("{clarificationId:int}/archive")]
    public Task<IActionResult> Archive(int bookId, int clarificationId) => SetArchivedAsync(bookId, clarificationId, true);

    [HttpPost("{clarificationId:int}/unarchive")]
    public Task<IActionResult> Unarchive(int bookId, int clarificationId) => SetArchivedAsync(bookId, clarificationId, false);

    private async Task<IActionResult> SetArchivedAsync(int bookId, int clarificationId, bool archived)
    {
        var ownershipError = await ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo);
        if (ownershipError is not null) return ownershipError;

        var clarification = await _repo.GetClarificationAsync(bookId, clarificationId);
        if (clarification is null) return NotFound();
        // Archiving an open question skips it, which can close the round too.
        return Ok(await _clarifications.UpdateAsync(clarification, question: null, answer: null, archived));
    }

    /// <summary>
    /// Sets the kind and chapter range the request gives (a request without them keeps the clarification's own): both
    /// bounds must be active chapters of the book; reversed bounds are swapped.
    /// </summary>
    private async Task<IActionResult?> ApplyScopeAsync(int bookId, Clarification clarification, ClarificationRequest req)
    {
        if (req.Kind is { } kind) clarification.Kind = kind;
        if (req.Range is not { } range) return null;
        var chapters = (await _repo.GetChaptersAsync(bookId)).ToList();
        var from = range.FromChapterId is int f ? chapters.FirstOrDefault(c => c.Id == f) : null;
        var to = range.ToChapterId is int t ? chapters.FirstOrDefault(c => c.Id == t) : null;
        if ((range.FromChapterId is not null && from is null) || (range.ToChapterId is not null && to is null))
            return BadRequest(new { message = Texts.T("api.clarificationRange") });
        if (from is not null && to is not null && from.SortOrder > to.SortOrder) (from, to) = (to, from);
        clarification.FromChapterId = from?.Id;
        clarification.ToChapterId = to?.Id;
        return null;
    }

    private BadRequestObjectResult? Invalid(ClarificationRequest req) =>
        string.IsNullOrWhiteSpace(req.Question) || string.IsNullOrWhiteSpace(req.Answer)
            ? BadRequest(new { message = Texts.T("api.clarificationBoth") })
            : null;
}

/// <param name="Kind">Null keeps the clarification's kind (Memo for a new one).</param>
/// <param name="Range">Null keeps its range (the whole book for a new one); a range with both ids null is the whole book.</param>
public record ClarificationRequest(string Question, string Answer, ClarificationKind? Kind = null, ClarificationRange? Range = null);

public record ClarificationRange(int? FromChapterId, int? ToChapterId);
