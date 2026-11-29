using ABook.Agents;
using ABook.Api.Services;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ABook.Api.Controllers;

[ApiController]
[Route("api/books/{bookId:int}/agent")]
[Authorize]
public class AgentController : ControllerBase
{
    private readonly AgentRunnerService _runner;
    private readonly AgentRunStateService _runState;
    private readonly IBookRepository _repo;
    private readonly ChapterWriteService _write;

    public AgentController(AgentRunnerService runner, AgentRunStateService runState, IBookRepository repo, ChapterWriteService write)
    {
        _runner = runner;
        _runState = runState;
        _repo = repo;
        _write = write;
    }

    /// <summary>A <see cref="ChapterWriteService"/> outcome as a response: 202 when the write started.</summary>
    private async Task<IActionResult> WriteAsync(int bookId, Func<Task<BookChatOutcome>> write)
    {
        var denied = await this.RequireBookOwnershipAsync(bookId, _repo);
        if (denied is not null) return denied;
        var outcome = await write();
        return outcome.Result switch
        {
            BookChatResult.Started or BookChatResult.Done => Accepted(new { outcome.MessageId }),
            BookChatResult.NotFound => NotFound(new { message = outcome.Message }),
            BookChatResult.Invalid => BadRequest(new { message = outcome.Message }),
            _ => Conflict(new { message = outcome.Message }),
        };
    }

    /// <summary>
    /// Checks ownership (and, for chapter runs, that the chapter exists and is not archived — archived
    /// chapters are display-only), then claims the book and starts the run in the background.
    /// </summary>
    private async Task<IActionResult> StartAsync(
        int bookId, AgentRole role, int? chapterId, Func<IAgentOrchestrator, CancellationToken, Task> action)
    {
        var denied = await this.RequireBookOwnershipAsync(bookId, _repo);
        if (denied is not null) return denied;

        if (chapterId is int id)
        {
            var chapter = await _repo.GetChapterAsync(bookId, id);
            if (chapter is null) return NotFound(new { message = $"Chapter {id} not found." });
            if (chapter.IsArchived)
                return BadRequest(new { message = "This chapter is archived. Restore it before running an agent on it." });
        }

        var result = _runner.TryStart(bookId, role, chapterId, action);
        return result == RunStartResult.Success ? Accepted() : Conflict(new { message = result.ToMessage() });
    }

    /// <summary>The planning pipeline and the workflow belong to Autonomous books; Interactive books grow in the chat.</summary>
    private async Task<IActionResult> StartAutonomousAsync(
        int bookId, AgentRole role, Func<IAgentOrchestrator, CancellationToken, Task> action)
    {
        if (await _repo.GetByIdAsync(bookId) is { Mode: BookMode.Interactive })
            return Conflict(new { message = "This is an Interactive book: it is planned and written in the book chat. Switch its mode in Book Settings to use the automatic pipeline." });
        return await StartAsync(bookId, role, null, action);
    }

    [HttpPost("plan")]
    public Task<IActionResult> Plan(int bookId) =>
        StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.StartPlanningAsync(bookId, c));

    [HttpPost("plan/continue")]
    public Task<IActionResult> ContinuePlanning(int bookId) =>
        StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.ContinuePlanningAsync(bookId, c));

    /// <summary>
    /// ✍️ Write (or rewrite) one chapter — Interactive books in the book chat, Autonomous books through Write Book's
    /// cycle (see <see cref="ChapterWriteService"/>). Optional <c>{message}</c> = instructions for the writer (Interactive).
    /// </summary>
    [HttpPost("write/{chapterId:int}")]
    public Task<IActionResult> Write(int bookId, int chapterId, [FromBody] BookChatSendRequest? req) =>
        WriteAsync(bookId, () => _write.WriteChapterAsync(bookId, chapterId, req?.Message));

    /// <summary>Divides a section into chapters (optional <c>chapters</c> = how many; else the model decides 2-4).</summary>
    [HttpPost("breakdown/{sectionId:int}")]
    public async Task<IActionResult> BreakDown(int bookId, int sectionId, [FromQuery] int? chapters = null)
    {
        var section = await _repo.GetSectionAsync(bookId, sectionId);
        if (section is null) return NotFound(new { message = $"Section {sectionId} not found." });
        if (section.IsArchived) return BadRequest(new { message = "This section is archived. Restore it first." });
        if ((await _repo.GetChaptersAsync(bookId)).Any(c => c.SectionId == sectionId && !string.IsNullOrWhiteSpace(c.Content)))
            return BadRequest(new { message = "This section already has written chapters. Split a chapter instead, or clear their text first." });
        if (chapters is < 1 or > 10) return BadRequest(new { message = "chapters must be 1-10." });
        return await StartAsync(bookId, AgentRole.ChaptersAgent, null,
            (o, c) => o.StartSectionBreakdownAsync(bookId, sectionId, chapters, c));
    }

    [HttpPost("edit/{chapterId:int}")]
    public Task<IActionResult> Edit(int bookId, int chapterId) =>
        StartAsync(bookId, AgentRole.Editor, chapterId, (o, c) => o.StartEditingAsync(bookId, chapterId, c));

    /// <summary>
    /// The whole manuscript, one chapter (<c>chapterId</c>) or each written chapter of one section (<c>sectionId</c>).
    /// </summary>
    [HttpPost("continuity")]
    public async Task<IActionResult> Continuity(int bookId, [FromQuery] int? chapterId = null, [FromQuery] int? sectionId = null)
    {
        if (chapterId is not null && sectionId is not null)
            return BadRequest(new { message = "Pass chapterId or sectionId, not both." });
        if (sectionId is int sid)
        {
            if (await CheckSectionAsync(bookId, sid) is { } bad) return bad;
            if (!(await _repo.GetChaptersAsync(bookId)).Any(c => c.SectionId == sid && c.Status is ChapterStatus.Done or ChapterStatus.Review))
                return BadRequest(new { message = "This section has no written chapters to check." });
            return await StartAsync(bookId, AgentRole.ContinuityChecker, null, (o, c) => o.StartSectionCheckAsync(bookId, sid, c));
        }
        return await StartAsync(bookId, AgentRole.ContinuityChecker, chapterId, (o, c) => o.StartContinuityCheckAsync(bookId, chapterId, c));
    }

    /// <summary>✍️ Writes a section's unwritten chapters one after another (see <see cref="ChapterWriteService"/>).</summary>
    [HttpPost("write-section/{sectionId:int}")]
    public Task<IActionResult> WriteSection(int bookId, int sectionId) =>
        WriteAsync(bookId, () => _write.WriteSectionAsync(bookId, sectionId));

    private async Task<IActionResult?> CheckSectionAsync(int bookId, int sectionId)
    {
        var section = await _repo.GetSectionAsync(bookId, sectionId);
        if (section is null) return NotFound(new { message = $"Section {sectionId} not found." });
        if (section.IsArchived) return BadRequest(new { message = "This section is archived. Restore it first." });
        return null;
    }

    [HttpPost("workflow/start")]
    public Task<IActionResult> StartWorkflow(int bookId) =>
        StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.StartWorkflowAsync(bookId, c));

    [HttpPost("workflow/continue")]
    public Task<IActionResult> ContinueWorkflow(int bookId) =>
        StartAutonomousAsync(bookId, AgentRole.Writer, (o, c) => o.ContinueWorkflowAsync(bookId, c));

    [HttpPost("workflow/stop")]
    public async Task<IActionResult> StopWorkflow(int bookId)
    {
        var denied = await this.RequireBookOwnershipAsync(bookId, _repo);
        if (denied is not null) return denied;
        _runState.CancelRun(bookId);
        return Ok();
    }

    /// <summary>
    /// The book's run status, plus what a page loaded mid-run needs to catch up: the latest progress
    /// message and the content streamed so far by the call in progress. 204 when the book never ran.
    /// </summary>
    [HttpGet("status")]
    public async Task<IActionResult> Status(int bookId)
    {
        var denied = await this.RequireBookOwnershipAsync(bookId, _repo);
        if (denied is not null) return denied;
        var status = _runState.GetStatus(bookId);
        if (status is null) return NoContent();
        if (!status.IsActive) return Ok(new { status.Role, status.State, status.ChapterId });
        return Ok(new
        {
            status.Role,
            status.State,
            status.ChapterId,
            Step = _runState.GetLastProgress(bookId),
            Stream = _runState.GetLiveStream(bookId),
        });
    }
}
