using ABook.Agents;
using ABook.Api.Services;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;

namespace ABook.Api.Mcp;

/// <summary>MCP tools for triggering and controlling AI agent workflows.</summary>
public class AgentMcpTools : McpToolBase
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AgentRunStateService _runState;
    private readonly AgentRunnerService _runner;
    private readonly IBookRepository _repo;
    private readonly ChapterRunService _runs;

    public AgentMcpTools(IServiceScopeFactory scopeFactory, AgentRunStateService runState, AgentRunnerService runner, IBookRepository repo,
        ChapterRunService runs, IHttpContextAccessor http)
        : base(http)
    {
        _scopeFactory = scopeFactory;
        _runState = runState;
        _runner = runner;
        _repo = repo;
        _runs = runs;
    }

    /// <summary>Throws the reason a <see cref="ChapterRunService"/> run did not start.</summary>
    private static void ThrowUnlessStarted(BookChatOutcome outcome)
    {
        if (outcome.Result is not (BookChatResult.Started or BookChatResult.Done))
            throw new McpException(outcome.Message ?? "The run could not start.");
    }

    /// <summary>
    /// The planning pipeline, the workflow and the whole-manuscript check, which belong to Autonomous books: checks
    /// ownership and the mode, then claims the book and starts the run in the background.
    /// </summary>
    private async Task StartAutonomousAsync(int bookId, AgentRole role, Func<IAgentOrchestrator, CancellationToken, Task> action)
    {
        var book = await GetOwnedBookAsync(bookId, _repo);
        if (book.Mode == BookMode.Interactive)
            throw new McpException("This is an Interactive book: it is planned and written in the book chat (send_book_chat_message). Switch its mode with update_book to use the automatic pipeline.");
        var result = _runner.TryStart(bookId, role, null, action);
        if (result != RunStartResult.Success)
            throw new McpException(result.ToMessage());
    }

    // ── Planning ──────────────────────────────────────────────────────────────

    [McpServerTool(Name = "start_planning")]
    [Description("Start the planning pipeline for a book. Runs four sequential phases: Story Bible → Characters → Plot Threads → Chapter Outlines. It may first ask clarifying questions and wait (WaitingForInput in get_agent_status): answer the open ones from list_clarifications with update_clarification — the last answer resumes planning. Autonomous books only. The run is asynchronous; returns immediately after scheduling.")]
    public async Task<string> StartPlanning(
        [Description("The book ID to plan.")] int bookId)
    {
        await StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.StartPlanningAsync(bookId, c));
        return JsonSerializer.Serialize(new { started = true, bookId, phase = "planning" }, JsonOptions);
    }

    [McpServerTool(Name = "continue_planning")]
    [Description("Resume a partially-completed planning pipeline. Skips phases already marked Complete and continues with the remaining phases. Use this when planning was interrupted.")]
    public async Task<string> ContinuePlanning(
        [Description("The book ID.")] int bookId)
    {
        await StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.ContinuePlanningAsync(bookId, c));
        return JsonSerializer.Serialize(new { started = true, bookId, phase = "continue_planning" }, JsonOptions);
    }

    // ── Full workflow ─────────────────────────────────────────────────────────

    [McpServerTool(Name = "start_workflow")]
    [Description("Start the full autonomous book-writing workflow (Write Book): plan what is not planned yet (Story Bible, characters, plot threads, sections), break down the sections that need several chapters, then write each chapter not Done (pre-write check → Writer → continuity check → fixes) and finish with a check of the whole manuscript. Autonomous books only; to make a new book and write it, call create_book then this. Long-running: monitor with get_agent_status; the planner's questions are answered with update_clarification, other pauses with answer_agent_question.")]
    public async Task<string> StartWorkflow(
        [Description("The book ID to run the full workflow for.")] int bookId)
    {
        await StartAutonomousAsync(bookId, AgentRole.Planner, (o, c) => o.StartWorkflowAsync(bookId, c));
        return JsonSerializer.Serialize(new { started = true, bookId, phase = "full_workflow" }, JsonOptions);
    }

    [McpServerTool(Name = "continue_workflow")]
    [Description("Resume an interrupted full workflow from where it left off. Chapters already written will be skipped.")]
    public async Task<string> ContinueWorkflow(
        [Description("The book ID.")] int bookId)
    {
        await StartAutonomousAsync(bookId, AgentRole.Writer, (o, c) => o.ContinueWorkflowAsync(bookId, c));
        return JsonSerializer.Serialize(new { started = true, bookId, phase = "continue_workflow" }, JsonOptions);
    }

    [McpServerTool(Name = "stop_workflow")]
    [Description("Stop any currently running agent for a book. The agent will finish its current LLM call before stopping.")]
    public async Task<string> StopWorkflow(
        [Description("The book ID.")] int bookId)
    {
        await EnsureBookOwnershipAsync(bookId, _repo);
        var stopped = _runState.CancelRun(bookId);
        return JsonSerializer.Serialize(new { stopped, bookId }, JsonOptions);
    }

    // ── Per-chapter operations ────────────────────────────────────────────────

    [McpServerTool(Name = "write_chapter")]
    [Description("Write (or rewrite from its outline) one chapter, the same as the ✍️ Write button. Autonomous books: the chapter goes through Write Book's cycle — pre-write check, Writer, continuity check, fixes. Interactive books: it is written in the book chat (a Write suggestion applied at once), then summarized and checked, the fixes posted as suggestions. Runs in the background; use get_chapter when complete.")]
    public async Task<string> WriteChapter(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID to write.")] int chapterId,
        [Description("Optional instructions for the writer (Interactive books).")] string? instructions = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        ThrowUnlessStarted(await _runs.WriteChapterAsync(bookId, chapterId, instructions));
        return JsonSerializer.Serialize(new { started = true, bookId, chapterId, phase = "writing" }, JsonOptions);
    }

    [McpServerTool(Name = "break_down_section")]
    [Description("Divide a section (see list_sections) into chapters with the planner: the section keeps its overall plan and gets one chapter per part, each with its own outline. Only for a section none of whose chapters is written yet (for a written chapter use split_chapter). Autonomous books get the chapters at once; Interactive books get them as book-chat suggestions to apply together. Runs in the background; use list_sections (Autonomous) or get_book_chat (Interactive) when it completes.")]
    public async Task<string> BreakDownSection(
        [Description("The book ID.")] int bookId,
        [Description("The section ID.")] int sectionId,
        [Description("How many chapters to make: 1 or more, at most 10 recommended (optional; default: the section's planned count when it is above 1, else the planner decides, 2-4).")] int? chapters = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        ThrowUnlessStarted(await _runs.BreakDownSectionAsync(bookId, sectionId, chapters));
        return JsonSerializer.Serialize(new { started = true, bookId, sectionId, phase = "breakdown" }, JsonOptions);
    }

    [McpServerTool(Name = "edit_chapter")]
    [Description("Edit the prose of a written chapter, the same as the 🖋 Edit prose button. Autonomous books: the Editor polishes it and posts its notes. Interactive books: it is revised in the book chat (following instructions, or a polish when there are none), then checked, with undo. Runs in the background.")]
    public async Task<string> EditChapter(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID to edit.")] int chapterId,
        [Description("Optional: what to change (Interactive books; default: polish the prose).")] string? instructions = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        ThrowUnlessStarted(await _runs.EditChapterAsync(bookId, chapterId, instructions));
        return JsonSerializer.Serialize(new { started = true, bookId, chapterId, phase = "editing" }, JsonOptions);
    }

    [McpServerTool(Name = "run_continuity_check")]
    [Description("Run the continuity check, the same as the 🔍 Check button. With chapterId: that written chapter against the Story Bible, characters and the chapters before it. With sectionId: each written chapter of the section, one at a time. With neither: a full cross-manuscript review (Autonomous books). Autonomous books apply the fixes and post the findings to the agent messages; Interactive books get the fixes as book-chat suggestions.")]
    public async Task<string> RunContinuityCheck(
        [Description("The book ID.")] int bookId,
        [Description("Optional chapter ID for a focused per-chapter check.")] int? chapterId = null,
        [Description("Optional section ID: check each written chapter of the section (not with chapterId).")] int? sectionId = null)
    {
        if (chapterId is not null && sectionId is not null) throw new McpException("Pass chapterId or sectionId, not both.");
        await GetOwnedBookAsync(bookId, _repo);
        if (chapterId is int cid) ThrowUnlessStarted(await _runs.CheckChapterAsync(bookId, cid));
        else if (sectionId is int sid) ThrowUnlessStarted(await _runs.CheckSectionAsync(bookId, sid));
        else await StartAutonomousAsync(bookId, AgentRole.ContinuityChecker, (o, c) => o.StartContinuityCheckAsync(bookId, null, c));
        return JsonSerializer.Serialize(new { started = true, bookId, chapterId, sectionId, phase = "continuity_check" }, JsonOptions);
    }

    [McpServerTool(Name = "write_section")]
    [Description("Write one section (see list_sections), the same as the ✍️ Write section button. Autonomous books: the way start_workflow writes the book — a section the planner expects to need several chapters is broken down first, then every chapter of it that is not Done goes through pre-write check → Writer → check → fixes, in order (Done chapters are skipped, so it also resumes). Interactive books: its unwritten chapters are written in the book chat one after another, each checked before the next. Runs in the background; use list_chapters / get_chapter when it completes.")]
    public async Task<string> WriteSection(
        [Description("The book ID.")] int bookId,
        [Description("The section ID.")] int sectionId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        ThrowUnlessStarted(await _runs.WriteSectionAsync(bookId, sectionId));
        return JsonSerializer.Serialize(new { started = true, bookId, sectionId, phase = "writing_section" }, JsonOptions);
    }

    // ── Human-in-the-loop ─────────────────────────────────────────────────────

    [McpServerTool(Name = "answer_agent_question")]
    [Description("Answer a question posed by a paused agent (human-assisted pauses). Use get_agent_status to detect WaitingForInput state, then get_agent_messages to find the unanswered Question message and its ID. Submitting the answer unblocks the agent and it resumes generation. At a human-assisted review pause (after a planning phase, before a chapter is written, before a creative rewrite) the answer resumes the run; before a creative rewrite its text is passed to the rewrite as author instructions. The planner's clarifying questions are not messages — answer those with list_clarifications / update_clarification.")]
    public async Task<string> AnswerAgentQuestion(
        [Description("The ID of the AgentMessage with MessageType=Question that you are answering (from get_agent_messages).")] int messageId,
        [Description("Your answer to the agent's question.")] string answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
            throw new McpException("Answer must not be empty.");

        var message = await _repo.FindMessageByIdAsync(messageId)
            ?? throw new McpException($"Message {messageId} not found.");
        await EnsureBookOwnershipAsync(message.BookId, _repo);

        using var scope = _scopeFactory.CreateScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<IAgentOrchestrator>();
        await orchestrator.ResumeWithAnswerAsync(messageId, answer);
        return JsonSerializer.Serialize(new { answered = true, messageId }, JsonOptions);
    }
}
