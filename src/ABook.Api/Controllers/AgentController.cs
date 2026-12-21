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
    private readonly ChapterRunService _runs;

    public AgentController(AgentRunnerService runner, AgentRunStateService runState, IBookRepository repo, ChapterRunService runs)
    {
        _runner = runner;
        _runState = runState;
        _repo = repo;
        _runs = runs;
    }

    /// <summary>A <see cref="ChapterRunService"/> outcome as a response: 202 when the run started.</summary>
    private async Task<IActionResult> RunAsync(int bookId, Func<Task<BookChatOutcome>> run)
    {
        var denied = await this.RequireBookOwnershipAsync(bookId, _repo);
        if (denied is not null) return denied;
        var outcome = await run();
        return outcome.Result switch
        {
            BookChatResult.Started or BookChatResult.Done => Accepted(new { outcome.MessageId }),
            BookChatResult.NotFound => NotFound(new { message = outcome.Message }),
            BookChatResult.Invalid => BadRequest(new { message = outcome.Message }),
            _ => Conflict(new { message = outcome.Message }),
        };
    }

    /// <summary>
    /// The planning pipeline, the workflow and the whole-manuscript check belong to Autonomous books (Interactive books
    /// grow in the chat): checks ownership, then claims the book and starts the run in the background.
    /// </summary>
    private async Task<IActionResult> StartAutonomousAsync(
        int bookId, AgentRole role, Func<IAgentOrchestrator, CancellationToken, Task> action)
    {
        var denied = await this.RequireBookOwnershipAsync(bookId, _repo);
        if (denied is not null) return denied;
        if (await _repo.GetByIdAsync(bookId) is { Mode: BookMode.Interactive })
            return Conflict(new { message = Texts.T("api.interactiveOnlyChat") });
        var result = _runner.TryStart(bookId, role, null, action);
        return result == RunStartResult.Success ? Accepted() : Conflict(new { message = result.ToMessage() });
    }

    [HttpPost("plan")]
    public Task<IActionResult> Plan(int bookId) =>
        StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.StartPlanningAsync(bookId, c));

    /// <summary>
    /// ✍️ Write (or rewrite) one chapter — Interactive books in the book chat, Autonomous books through Write Book's
    /// cycle (see <see cref="ChapterRunService"/>). Optional <c>{message}</c> = instructions for this write or rewrite (both modes).
    /// </summary>
    [HttpPost("write/{chapterId:int}")]
    public Task<IActionResult> Write(int bookId, int chapterId, [FromBody] BookChatSendRequest? req) =>
        RunAsync(bookId, () => _runs.WriteChapterAsync(bookId, chapterId, req?.Message));

    /// <summary>🧹 Clears a written chapter back to its outline (the text stays in its version history).</summary>
    [HttpPost("clear/{chapterId:int}")]
    public Task<IActionResult> Clear(int bookId, int chapterId) =>
        RunAsync(bookId, () => _runs.ClearChapterAsync(bookId, chapterId, "user"));

    /// <summary>
    /// 🧹✍️ Clean rewrite: clears the chapter, then writes it again from its outline — nothing of the old text reaches
    /// the writer. Optional <c>{message}</c> = instructions for the writer (Interactive).
    /// </summary>
    [HttpPost("cleanrewrite/{chapterId:int}")]
    public Task<IActionResult> CleanRewrite(int bookId, int chapterId, [FromBody] BookChatSendRequest? req) =>
        RunAsync(bookId, () => _runs.CleanRewriteChapterAsync(bookId, chapterId, "user", req?.Message));

    /// <summary>⋔ Divides a section into chapters (optional <c>chapters</c> = how many; else the model decides 2-4).</summary>
    [HttpPost("breakdown/{sectionId:int}")]
    public Task<IActionResult> BreakDown(int bookId, int sectionId, [FromQuery] int? chapters = null) =>
        RunAsync(bookId, () => _runs.BreakDownSectionAsync(bookId, sectionId, chapters));

    /// <summary>🖋 Edit prose of a written chapter. Optional <c>{message}</c> = what to change (both modes; else a polish).</summary>
    [HttpPost("edit/{chapterId:int}")]
    public Task<IActionResult> Edit(int bookId, int chapterId, [FromBody] BookChatSendRequest? req) =>
        RunAsync(bookId, () => _runs.EditChapterAsync(bookId, chapterId, req?.Message));

    /// <summary>📝 Summarizes a written chapter again (Interactive books; see <see cref="ChapterRunService"/>).</summary>
    [HttpPost("summarize/{chapterId:int}")]
    public Task<IActionResult> Summarize(int bookId, int chapterId) =>
        RunAsync(bookId, () => _runs.SummarizeChapterAsync(bookId, chapterId));

    /// <summary>
    /// 🔍 One chapter (<c>chapterId</c>), each written chapter of one section (<c>sectionId</c>) — both modes, see
    /// <see cref="ChapterRunService"/> — or, with neither, the whole manuscript (Autonomous books).
    /// </summary>
    [HttpPost("continuity")]
    public Task<IActionResult> Continuity(int bookId, [FromQuery] int? chapterId = null, [FromQuery] int? sectionId = null)
    {
        if (chapterId is not null && sectionId is not null)
            return Task.FromResult<IActionResult>(BadRequest(new { message = Texts.T("api.chapterOrSection") }));
        if (chapterId is int cid) return RunAsync(bookId, () => _runs.CheckChapterAsync(bookId, cid));
        if (sectionId is int sid) return RunAsync(bookId, () => _runs.CheckSectionAsync(bookId, sid));
        return StartAutonomousAsync(bookId, AgentRole.ContinuityChecker, (o, c) => o.StartContinuityCheckAsync(bookId, null, c));
    }

    /// <summary>✍️ Writes a section's unwritten chapters one after another (see <see cref="ChapterRunService"/>).</summary>
    [HttpPost("write-section/{sectionId:int}")]
    public Task<IActionResult> WriteSection(int bookId, int sectionId) =>
        RunAsync(bookId, () => _runs.WriteSectionAsync(bookId, sectionId));

    [HttpPost("workflow/start")]
    public Task<IActionResult> StartWorkflow(int bookId) =>
        StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.StartWorkflowAsync(bookId, c));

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
