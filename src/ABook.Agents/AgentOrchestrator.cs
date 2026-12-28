using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>
/// Manages agent run lifecycle. Delegates to individual agents and
/// tracks per-book run state via the singleton AgentRunStateService.
/// </summary>
public class AgentOrchestrator : IAgentOrchestrator
{
    private readonly IBookRepository _repo;
    private readonly QuestionAgent _questions;
    private readonly StoryBibleAgent _storyBibleAgent;
    private readonly CharactersAgent _charactersAgent;
    private readonly PlotThreadsAgent _plotThreadsAgent;
    private readonly PlannerAgent _planner;
    private readonly WriterAgent _writer;
    private readonly EditorAgent _editor;
    private readonly ContinuityCheckerAgent _continuity;
    private readonly IllustrationPlannerAgent _illustrationPlanner;
    private readonly IllustrationRenderer _illustrationRenderer;
    private readonly AgentRunStateService _state;
    private readonly IBookNotifier _notifier;
    private readonly BookChatAgent _bookChat;
    private readonly ProposalExecutor _proposals;
    private readonly IBookRewinder _rewinder;
    private readonly IChapterIndexQueue _indexQueue;
    private readonly ChapterSummarizer _summarizer;
    private readonly BookContentService _content;
    private readonly ILogger<AgentOrchestrator> _logger;

    public AgentOrchestrator(
        IBookRepository repo,
        QuestionAgent questions,
        StoryBibleAgent storyBibleAgent,
        CharactersAgent charactersAgent,
        PlotThreadsAgent plotThreadsAgent,
        PlannerAgent planner,
        WriterAgent writer,
        EditorAgent editor,
        ContinuityCheckerAgent continuity,
        IllustrationPlannerAgent illustrationPlanner,
        IllustrationRenderer illustrationRenderer,
        AgentRunStateService state,
        IBookNotifier notifier,
        BookChatAgent bookChat,
        ProposalExecutor proposals,
        IBookRewinder rewinder,
        IChapterIndexQueue indexQueue,
        ChapterSummarizer summarizer,
        BookContentService content,
        ILogger<AgentOrchestrator> logger)
    {
        _summarizer = summarizer;
        _content = content;
        _rewinder = rewinder;
        _indexQueue = indexQueue;
        _bookChat = bookChat;
        _proposals = proposals;
        _repo = repo;
        _questions = questions;
        _storyBibleAgent = storyBibleAgent;
        _charactersAgent = charactersAgent;
        _plotThreadsAgent = plotThreadsAgent;
        _planner = planner;
        _writer = writer;
        _editor = editor;
        _continuity = continuity;
        _illustrationPlanner = illustrationPlanner;
        _illustrationRenderer = illustrationRenderer;
        _state = state;
        _notifier = notifier;
        _logger = logger;
    }

    public Task RewindAsync(int bookId, DateTime at, string? fingerprint, string? origin, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Rewind, null, ct, async c =>
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.rewinding", new { at = at.ToString("yyyy-MM-dd HH:mm:ss") }), false, c);
            var result = await _rewinder.RewindAsync(bookId, at, fingerprint, origin, c);

            // Restored text that was never embedded before: RAG needs it for the next step.
            foreach (var (chapterId, versionId) in result.VersionsToIndex)
                _indexQueue.QueueIndex(bookId, chapterId, versionId);

            var plan = result.Plan;
            await _repo.AddMessageAsync(new AgentMessage
            {
                BookId = bookId,
                AgentRole = AgentRole.Rewind,
                MessageType = MessageType.SystemNote,
                Content = Texts.T("agents.rewound", new { at = at.ToString("yyyy-MM-dd HH:mm:ss"), count = plan.Changes.Count }) +
                          (plan.HiddenChatMessages > 0 ? Texts.T("agents.rewoundHidden", new { count = plan.HiddenChatMessages }) : "") +
                          Texts.T("agents.rewoundHistory") +
                          (plan.Changes.Count > 0 ? "\n\n" + string.Join("\n", plan.Changes.Select(ch => $"- {Texts.T($"agents.changeKind.{ch.Kind}")}: {ch.Label}" +
                              (ch.Fields.Count > 0 ? $" ({string.Join(", ", ch.Fields)})" : ""))) : ""),
                IsResolved = true,
                Origin = origin,
            });
            foreach (var chapterId in result.ChangedChapterIds)
                await NotifySafelyAsync(bookId, () => _notifier.NotifyChapterUpdatedAsync(bookId, chapterId, CancellationToken.None));
            await NotifySafelyAsync(bookId, () => _notifier.NotifyMessagesUpdatedAsync(bookId, CancellationToken.None));
            await NotifySafelyAsync(bookId, () => _notifier.NotifyBookChatAsync(bookId, null, CancellationToken.None));
            await NotifySafelyAsync(bookId, () => _notifier.NotifyRewoundAsync(bookId, at, result.HiddenChatMessageIds, origin, CancellationToken.None));
        }, runType: "rewind");

    public Task StartPlanningAsync(int bookId, CancellationToken ct = default) =>
        RunPlanningAsync(bookId, isContinue: false, ct);

    public Task ContinuePlanningAsync(int bookId, CancellationToken ct = default) =>
        RunPlanningAsync(bookId, isContinue: true, ct);

    private Task RunPlanningAsync(int bookId, bool isContinue, CancellationToken ct) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Planner, null, ct, async c =>
        {
            var book = await _repo.GetByIdAsync(bookId)
                ?? throw new InvalidOperationException($"Book {bookId} not found.");

            var (skipSb, skipChars, skipThreads, skipChapters) = GetPlanningSkipFlags(book);

            if (skipSb && skipChars && skipThreads && skipChapters)
            {
                await _notifier.NotifyWorkflowProgressAsync(bookId,
                    Texts.T("agents.planningAllComplete"), true, c);
                return;
            }

            if (isContinue)
                await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.continuingPlanning"), false, c);

            await RunPlanningPipelineAsync(bookId, skipSb, skipChars, skipThreads, skipChapters, c);
        });

    /// <summary>Divides a section into chapters (one LLM call); <paramref name="chapterCount"/> null lets the model decide.</summary>
    public Task StartSectionBreakdownAsync(int bookId, int sectionId, int? chapterCount, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.ChaptersAgent, null, ct,
            c => _planner.BreakDownSectionAsync(bookId, sectionId, chapterCount, c), runType: "breakdown");

    /// <summary>
    /// Autonomous runs: every section the planner expects to need several chapters, and that still has a single
    /// unwritten chapter, is broken down into that many chapters before writing starts.
    /// </summary>
    private async Task BreakDownPlannedSectionsAsync(int bookId, CancellationToken ct)
    {
        var chapters = (await _repo.GetChaptersAsync(bookId)).ToList();
        foreach (var section in await _repo.GetSectionsAsync(bookId))
        {
            ct.ThrowIfCancellationRequested();
            if (section.PlannedChapters <= 1) continue;
            var own = chapters.Where(ch => ch.SectionId == section.Id).ToList();
            if (own.Count != 1 || !string.IsNullOrWhiteSpace(own[0].Content)) continue;
            await _planner.BreakDownSectionAsync(bookId, section.Id, section.PlannedChapters, ct);
        }
    }

    /// <summary>
    /// The review of the whole plan, right before the first chapter is written (<see cref="Book.PlanReviewEnabled"/>). Once
    /// writing has begun the plan is committed to, so a resumed book is not reviewed again.
    /// </summary>
    private async Task ReviewPlanIfEnabledAsync(int bookId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if ((await _repo.GetByIdAsync(bookId))?.PlanReviewEnabled != true) return;
        if ((await _repo.GetChaptersAsync(bookId)).Any(c => c.Status != ChapterStatus.Outlined || !string.IsNullOrWhiteSpace(c.Content))) return;
        await _state.ReportStepAsync(_notifier, bookId, AgentRole.ContinuityChecker, null);
        await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.planReview.running"), false, ct);
        await _continuity.ReviewPlanAsync(bookId, ct);
    }

    /// <summary>
    /// One chapter of an Autonomous book, written (or rewritten from its outline) the way Write Book writes it:
    /// pre-check → write → check → fixes → Done. The same cycle as a section write, for this chapter only.
    /// </summary>
    public Task StartWritingAsync(int bookId, int chapterId, CancellationToken ct = default, string? authorInstructions = null) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Writer, chapterId, ct, async c =>
        {
            var chapter = await _repo.GetChapterAsync(bookId, chapterId)
                ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
            await ProcessChapterAsync(bookId, chapter, c, authorInstructions: authorInstructions);
        });

    public Task StartEditingAsync(int bookId, int chapterId, CancellationToken ct = default, string? authorInstructions = null) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Editor, chapterId, ct,
            async c =>
            {
                await _editor.EditAsync(bookId, chapterId, c, humanAttentionPoints: authorInstructions);
                await CheckRewrittenAsync(bookId, chapterId, goals: string.IsNullOrWhiteSpace(authorInstructions) ? null : authorInstructions.Trim(), finalizeStatus: true, c);
            });

    public Task StartContinuityCheckAsync(int bookId, int? chapterId = null, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.ContinuityChecker, chapterId, ct, async c =>
        {
            // The checker reviews written chapters only; asked about another it would review the whole manuscript.
            if (chapterId is int id && await _repo.GetChapterAsync(bookId, id) is { } chapter
                && chapter.Status is not (ChapterStatus.Done or ChapterStatus.Review))
                throw new InvalidOperationException(Texts.T("agents.notCheckable", new { n = chapter.Number, status = chapter.Status }));
            await _continuity.CheckAsync(bookId, chapterId, c);
        });

    /// <summary>
    /// One section of an Autonomous book, the way the workflow writes it: broken down first when the planner expects
    /// several chapters, then every chapter not Done goes through pre-check → write → check → fixes, in order.
    /// </summary>
    public Task StartSectionWritingAsync(int bookId, int sectionId, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Writer, null, ct, async c =>
        {
            var section = await _repo.GetSectionAsync(bookId, sectionId)
                ?? throw new InvalidOperationException($"Section {sectionId} not found.");
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.writingSection", new { n = section.Number, title = section.Title }), false, c);

            var own = (await _repo.GetChaptersAsync(bookId)).Where(ch => ch.SectionId == sectionId).ToList();
            if (section.PlannedChapters > 1 && own.Count == 1 && string.IsNullOrWhiteSpace(own[0].Content))
            {
                await _state.ReportStepAsync(_notifier, bookId, AgentRole.ChaptersAgent, null);
                await _planner.BreakDownSectionAsync(bookId, sectionId, section.PlannedChapters, c);
                // Reload: the breakdown added chapters.
                own = (await _repo.GetChaptersAsync(bookId)).Where(ch => ch.SectionId == sectionId).ToList();
            }

            foreach (var chapter in own)
            {
                c.ThrowIfCancellationRequested();
                if (chapter.Status == ChapterStatus.Done)
                {
                    await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.chapterDoneSkipping", new { n = chapter.Number }), false, c);
                    continue;
                }
                await ProcessChapterAsync(bookId, chapter, c, resumeFromStatus: chapter.Status);
            }
        }, runType: "write-section");

    /// <summary>Checks each written chapter of a section against what came before it (one check per chapter).</summary>
    public Task StartSectionCheckAsync(int bookId, int sectionId, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.ContinuityChecker, null, ct, async c =>
        {
            var written = (await _repo.GetChaptersAsync(bookId))
                .Where(ch => ch.SectionId == sectionId && ch.Status is ChapterStatus.Done or ChapterStatus.Review)
                .ToList();
            if (written.Count == 0)
                throw new InvalidOperationException(Texts.T("agents.sectionNothingToCheck"));
            foreach (var chapter in written)
            {
                c.ThrowIfCancellationRequested();
                await _state.ReportStepAsync(_notifier, bookId, AgentRole.ContinuityChecker, chapter.Id);
                await _notifier.NotifyWorkflowProgressAsync(bookId, $"Checking Chapter {chapter.Number}…", false, c);
                await _continuity.CheckAsync(bookId, chapter.Id, c);
            }
        }, runType: "continuity");

    /// <summary>
    /// Full autonomous workflow: Plan → Write+Edit each chapter → Continuity check.
    /// Agents may pause to ask the user questions; resume via ResumeWithAnswerAsync.
    /// </summary>
    public Task StartWorkflowAsync(int bookId, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Planner, null, ct, async c =>
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.startingWorkflow"), false, c);

            var book = await _repo.GetByIdAsync(bookId)
                ?? throw new InvalidOperationException($"Book {bookId} not found.");

            var (skipSb, skipChars, skipThreads, skipChapters) = GetPlanningSkipFlags(book);

            var chapters = await RunPlanningPipelineAsync(bookId, skipSb, skipChars, skipThreads, skipChapters, c);
            await _notifier.NotifyWorkflowProgressAsync(bookId,
                Texts.T("agents.planningOutlined", new { count = chapters.Count }), false, c);

            await BreakDownPlannedSectionsAsync(bookId, c);
            await ReviewPlanIfEnabledAsync(bookId, c);

            // Reload: the breakdown may have added chapters.
            foreach (var chapter in (await _repo.GetChaptersAsync(bookId)).ToList())
            {
                c.ThrowIfCancellationRequested();

                if (chapter.Status == ChapterStatus.Done)
                {
                    await _notifier.NotifyWorkflowProgressAsync(bookId,
                        Texts.T("agents.chapterDoneSkipping", new { n = chapter.Number }), false, c);
                    continue;
                }

                await ProcessChapterAsync(bookId, chapter, c, resumeFromStatus: chapter.Status);
            }

            c.ThrowIfCancellationRequested();
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.ContinuityChecker, null);
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.finalCheck"), false, c);
            await _continuity.CheckAsync(bookId, ct: c);
            await PlanCoverIfEnabledAsync(bookId, c);
            // Terminal WorkflowProgress(isComplete=true) is emitted by ExecuteAgentRunAsync after this body returns.
        });

    /// <summary>
    /// Continue an interrupted workflow: skips Done chapters, resumes writing/editing
    /// from where it left off, then runs the continuity check.
    /// </summary>
    public Task ContinueWorkflowAsync(int bookId, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Writer, null, ct, async c =>
        {
            var book = await _repo.GetByIdAsync(bookId)
                ?? throw new InvalidOperationException($"Book {bookId} not found.");

            if (!(await _repo.GetChaptersAsync(bookId)).Any())
                throw new InvalidOperationException(Texts.T("agents.noChaptersToContinue"));

            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.continuingWorkflow"), false, c);
            await BreakDownPlannedSectionsAsync(bookId, c);
            await ReviewPlanIfEnabledAsync(bookId, c);
            // Loaded after the breakdown, which may have added chapters.
            var allChapters = (await _repo.GetChaptersAsync(bookId)).ToList();

            foreach (var chapter in allChapters)
            {
                c.ThrowIfCancellationRequested();

                if (chapter.Status == ChapterStatus.Done)
                {
                    await _notifier.NotifyWorkflowProgressAsync(bookId,
                        Texts.T("agents.chapterDoneSkipping", new { n = chapter.Number }), false, c);
                    continue;
                }

                await ProcessChapterAsync(bookId, chapter, c, resumeFromStatus: chapter.Status);
            }

            c.ThrowIfCancellationRequested();
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.ContinuityChecker, null);
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.runningCheck"), false, c);
            await _continuity.CheckAsync(bookId, ct: c);
            await PlanCoverIfEnabledAsync(bookId, c);
            // Terminal WorkflowProgress(isComplete=true) is emitted by ExecuteAgentRunAsync after this body returns.
        });

    public Task StartIllustrationPlanningAsync(int bookId, IllustrationPlanRequest request, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.IllustrationPlanner, request.Scope == IllustrationPlanScope.Chapter ? request.TargetId : null, ct,
            async c =>
            {
                switch (request.Scope)
                {
                    case IllustrationPlanScope.Chapter:
                        await _illustrationPlanner.PlanChapterAsync(bookId,
                            request.TargetId ?? throw new ArgumentException("A chapter id is required."), c);
                        break;
                    case IllustrationPlanScope.Cover:
                        await _illustrationPlanner.PlanCoverAsync(bookId, c);
                        break;
                    case IllustrationPlanScope.Style:
                        await _illustrationPlanner.EnsureStyleSheetAsync(bookId, c, force: true);
                        break;
                    case IllustrationPlanScope.Characters:
                        await _illustrationPlanner.EnsureCharacterVisualsAsync(bookId, c, force: true);
                        break;
                    default:
                        await _illustrationPlanner.PlanMissingAsync(bookId, c);
                        break;
                }
            });

    public Task StartRenderAsync(int bookId, RenderRequest request, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.Illustrator, null, ct,
            c => _illustrationRenderer.RenderAsync(bookId, request, c));

    // ── Book chat (Interactive books) ───────────────────────────────────────────

    public Task RunBookChatTurnAsync(int bookId, int? authorMessageId, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.BookChat, null, ct,
            async c =>
            {
                await _bookChat.ReplyAsync(bookId, authorMessageId, c);
                // A queued chapter write may have been cleared to go meanwhile (a suggestion rejected during the reply).
                await _proposals.ApplyAsync(bookId, [], c);
            }, runType: "chat");

    public Task ApplyProposalsAsync(int bookId, IReadOnlyList<int> proposalIds, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.BookChat, null, ct,
            c => _proposals.ApplyAsync(bookId, proposalIds, c), runType: "chat-apply");

    public Task UndoProposalAsync(int bookId, int proposalId, CancellationToken ct = default) =>
        ExecuteAgentRunAsync(bookId, AgentRole.BookChat, null, ct,
            async c =>
            {
                await _proposals.UndoAsync(bookId, proposalId, c);
                await _proposals.ApplyAsync(bookId, [], c);   // queued chapter writes waiting on what was undone
            }, runType: "chat-undo");

    // ── Private helpers ─────────────────────────────────────────────────────────

    /// <summary>
    /// Plans the cover once the whole book is written, when the book has illustrations enabled.
    /// A failure is reported as a note: the book itself is finished.
    /// </summary>
    private async Task PlanCoverIfEnabledAsync(int bookId, CancellationToken ct)
    {
        var book = await _repo.GetByIdAsync(bookId);
        if (book is not { IllustrationsEnabled: true }) return;
        await _state.ReportStepAsync(_notifier, bookId, AgentRole.IllustrationPlanner, null);
        await _illustrationPlanner.PlanCoverOrNoteAsync(bookId, ct);
    }

    /// <summary>
    /// Template for every public agent-run method: uniform error/cancellation handling and status
    /// transitions, so callers only supply the business logic as <paramref name="body"/>.
    /// The book's slot must already be claimed via <c>AgentRunnerService.TryStart</c>
    /// (<see cref="AgentRunStateService.TryStartRun"/>), which also owns <paramref name="ct"/>.
    /// </summary>
    private async Task ExecuteAgentRunAsync(
        int bookId, AgentRole role, int? chapterId,
        CancellationToken ct, Func<CancellationToken, Task> body, string? runType = null)
    {
        if (_state.GetStatus(bookId) is not { IsActive: true })
            throw new InvalidOperationException(
                $"Run for book {bookId} was not started through AgentRunnerService.TryStart.");

        // Determine run type from role for recovery service
        runType ??= role switch
        {
            AgentRole.Planner or AgentRole.StoryBibleAgent
            or AgentRole.CharactersAgent or AgentRole.PlotThreadsAgent or AgentRole.ChaptersAgent => "plan",
            AgentRole.Writer => "write",
            AgentRole.Editor => "edit",
            AgentRole.ContinuityChecker => "continuity",
            AgentRole.IllustrationPlanner => "illustrate-plan",
            AgentRole.Illustrator => "illustrate",
            _ => "workflow"
        };

        _logger.LogInformation("[Book {BookId}] {Role} started (chapter={ChapterId}).", bookId, role, chapterId);
        await _state.PersistRunStartAsync(bookId, role, chapterId, runType);
        try
        {
            await body(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            var cur = _state.GetStatus(bookId);
            var cancelledRole = cur?.Role ?? role;
            _state.SetStatus(bookId, new AgentRunStatus(cancelledRole, RunStates.Cancelled, cur?.ChapterId));
            await _state.PersistRunFinishedAsync(bookId, AgentRunPersistStatus.Cancelled);
            await NotifySafelyAsync(bookId, () => _notifier.NotifyStatusChangedAsync(bookId, cancelledRole, RunStates.Cancelled, cur?.ChapterId, CancellationToken.None));
            await NotifySafelyAsync(bookId, () => _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.workflowStopped"), true, CancellationToken.None));
            _logger.LogWarning("[Book {BookId}] {Role} stopped by user.", bookId, role);
            throw;
        }
        catch (OperationCanceledException ex)
        {
            await FailRunAsync(bookId, role, ex,
                Texts.T("agents.cancelledUnexpectedly", new { detail = ex.Message }),
                Texts.T("agents.failedCancelled"));
            throw;
        }
        catch (Exception ex)
        {
            var failedRole = _state.GetStatus(bookId)?.Role ?? role;
            await FailRunAsync(bookId, role, ex, Texts.T("agents.roleFailed", new { role = failedRole, detail = ex.Message }), Texts.T("agents.workflowFailed"));
            throw;
        }

        // Success. Kept outside the try so a notification failure can never turn finished work into "Failed".
        _state.SetStatus(bookId, new AgentRunStatus(role, RunStates.Done, chapterId));
        await _state.PersistRunFinishedAsync(bookId, AgentRunPersistStatus.Completed);
        // Emit the unambiguous "run is fully done" terminal signal so the UI can reliably
        // clear the running state regardless of which intermediate "Done" events were fired.
        var completionMsg = runType switch
        {
            "write"      => Texts.T("agents.done.write"),
            "write-section" => Texts.T("agents.done.writeSection"),
            "edit"       => Texts.T("agents.done.edit"),
            "continuity" => Texts.T("agents.done.continuity"),
            "plan"       => Texts.T("agents.done.plan"),
            "illustrate-plan" => Texts.T("agents.done.illustratePlan"),
            "illustrate" => Texts.T("agents.done.illustrate"),
            "chat"       => Texts.T("agents.done.chat"),
            "chat-apply" => Texts.T("agents.done.chatApply"),
            "chat-undo"  => Texts.T("agents.done.chatUndo"),
            "rewind"     => Texts.T("agents.done.rewind"),
            _            => Texts.T("agents.done.other"),
        };
        await NotifySafelyAsync(bookId, () => _notifier.NotifyWorkflowProgressAsync(bookId, completionMsg, true, CancellationToken.None));
        _logger.LogInformation("[Book {BookId}] {Role} finished.", bookId, role);
    }

    /// <summary>Moves the run to Failed, records the error in the chat and tells the UI the run is over.</summary>
    private async Task FailRunAsync(int bookId, AgentRole role, Exception ex, string errorMessage, string progressMessage)
    {
        var cur = _state.GetStatus(bookId);
        var failedRole = cur?.Role ?? role;
        _state.SetStatus(bookId, new AgentRunStatus(failedRole, RunStates.Failed, cur?.ChapterId));
        await _state.PersistRunFinishedAsync(bookId, AgentRunPersistStatus.Failed);
        await NotifySafelyAsync(bookId, () => _notifier.NotifyStatusChangedAsync(bookId, failedRole, RunStates.Failed, cur?.ChapterId, CancellationToken.None));
        await ReportAgentErrorAsync(bookId, failedRole, cur?.ChapterId, errorMessage);
        await NotifySafelyAsync(bookId, () => _notifier.NotifyWorkflowProgressAsync(bookId, progressMessage, true, CancellationToken.None));
        _logger.LogError(ex, "[Book {BookId}] {Role} failed.", bookId, role);
    }

    /// <summary>Runs a best-effort UI notification: a failure is logged, never allowed to break the run's bookkeeping.</summary>
    private async Task NotifySafelyAsync(int bookId, Func<Task> notify)
    {
        try { await notify(); }
        catch (Exception ex) { _logger.LogWarning(ex, "[Book {BookId}] UI notification failed.", bookId); }
    }

    /// <summary>
    /// Runs the fixed sequence for one chapter: PreCheck → Write → Check → Edit (if issues) → Check again (after a creative
    /// rewrite) → Done.
    /// <paramref name="resumeFromStatus"/> allows ContinueWorkflow to skip the write step.
    /// </summary>
    private async Task ProcessChapterAsync(
        int bookId, Chapter chapter, CancellationToken ct,
        ChapterStatus? resumeFromStatus = null,
        string? authorInstructions = null)
    {
        await _summarizer.CatchUpBeforeAsync(bookId, chapter.Id, ct, id => SummarizeAndApplyAsync(bookId, id, ct));

        bool needsWrite = resumeFromStatus is null
            || resumeFromStatus == ChapterStatus.Outlined
            || resumeFromStatus == ChapterStatus.Writing
            || string.IsNullOrEmpty(chapter.Content);

        if (needsWrite)
        {
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.ContinuityChecker, chapter.Id);
            await _notifier.NotifyWorkflowProgressAsync(bookId,
                Texts.T("agents.preWriteReview", new { n = chapter.Number }), false, ct);
            await _continuity.PreWriteCheckAndFixAsync(bookId, chapter.Id, ct);
            ct.ThrowIfCancellationRequested();

            await _state.ReportStepAsync(_notifier, bookId, AgentRole.Writer, chapter.Id);
            await _notifier.NotifyWorkflowProgressAsync(bookId,
                $"Writing Chapter {chapter.Number}: {chapter.Title}…", false, ct);
            await _writer.WriteAsync(bookId, chapter.Id, ct, authorInstructions);
            ct.ThrowIfCancellationRequested();
        }

        // Re-read from DB — resume path may already be Done
        var freshChapter = await _repo.GetChapterAsync(bookId, chapter.Id);
        if (freshChapter is null)
        {
            _logger.LogWarning("[Book {BookId}] Chapter {ChapterId} not found in DB after write/check phase — using cached version.", bookId, chapter.Id);
            freshChapter = chapter;
        }
        if (freshChapter.Status != ChapterStatus.Done && !string.IsNullOrEmpty(freshChapter.Content))
        {
            // Quality check — produces verbatim patches plus any issues needing a creative rewrite
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.ContinuityChecker, chapter.Id);
            await _notifier.NotifyWorkflowProgressAsync(bookId,
                $"Checking Chapter {chapter.Number}…", false, ct);
            var checkerResult = await _continuity.CheckAsync(bookId, chapter.Id, ct);
            ct.ThrowIfCancellationRequested();

            // Blocking issues only (and grammar): minor ones stay in the checker's report for the author.
            var applied = EditorAgent.AutoApplied(checkerResult);
            var patches = checkerResult.HasIssues ? EditorAgent.SelectPatches(applied) : [];
            var rewrites = checkerResult.HasIssues ? EditorAgent.SelectRewrites(applied) : [];
            if (applied.Issues.Length < checkerResult.Issues.Length)
                await _notifier.NotifyWorkflowProgressAsync(bookId,
                    Texts.T("agents.minorReported", new { count = checkerResult.Issues.Length - applied.Issues.Length, n = chapter.Number }), false, ct);

            // Mechanical patches first — deterministic, no LLM call
            if (patches.Length > 0)
            {
                await _state.ReportStepAsync(_notifier, bookId, AgentRole.Editor, chapter.Id);
                await _notifier.NotifyWorkflowProgressAsync(bookId,
                    Texts.T("agents.applyingFixes", new { count = patches.Length, n = chapter.Number }), false, ct);
                await _editor.ApplyMechanicalFixesAsync(bookId, chapter.Id,
                    new CheckerResult(true, patches, checkerResult.Summary), finalizeStatus: false, ct);
                ct.ThrowIfCancellationRequested();
            }
            else if (!checkerResult.HasIssues)
            {
                await _notifier.NotifyWorkflowProgressAsync(bookId,
                    Texts.T("agents.checksPassed", new { n = chapter.Number }), false, ct);
            }

            // The creative pass costs a full-chapter LLM call — only run it when the checker asked for one.
            if (rewrites.Count > 0)
            {
                await _state.ReportStepAsync(_notifier, bookId, AgentRole.Editor, chapter.Id);
                await _notifier.NotifyWorkflowProgressAsync(bookId,
                    Texts.T("agents.creativeRewrite", new { n = chapter.Number }), false, ct);
                await _editor.RewriteAsync(bookId, chapter.Id, rewrites, authorNotes: null, finalizeStatus: false, ct);
                ct.ThrowIfCancellationRequested();
                await CheckRewrittenAsync(bookId, chapter.Id, Prompts.Current.RewriteInstructions(rewrites, null), finalizeStatus: false, ct);
            }
            // Patches alone need no second check: they are deterministic, and any that failed is reported in the chat panel.
        }
        else if (freshChapter.Status == ChapterStatus.Done)
        {
            // Chapter was already completed (e.g. from a previous partial run or manual intervention).
            _logger.LogInformation("[Book {BookId}] Skipping Chapter {ChapterNumber} — already Done.", bookId, chapter.Number);
        }

        // Ensure chapter is marked Done
        var finalChapter = await _repo.GetChapterAsync(bookId, chapter.Id);
        if (finalChapter is not null && finalChapter.Status != ChapterStatus.Done)
        {
            finalChapter.Status = ChapterStatus.Done;
            await _repo.UpdateChapterAsync(finalChapter);
            await _notifier.NotifyChapterUpdatedAsync(bookId, chapter.Id, ct);
        }

        // The same records the book chat keeps — summary, rolling state, cast, threads, changes — applied directly.
        await SummarizeAndApplyAsync(bookId, chapter.Id, ct);

        await _notifier.NotifyWorkflowProgressAsync(bookId,
            $"Chapter {chapter.Number} complete.", false, ct);

        // Prompts and positions only — rendering is a separate run, so the text model can be unloaded first.
        // Read fresh so the toggle can be switched while the workflow runs.
        if ((await _repo.GetByIdAsync(bookId))?.IllustrationsEnabled == true)
        {
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.IllustrationPlanner, chapter.Id);
            await _illustrationPlanner.PlanChapterOrNoteAsync(bookId, chapter, ct);
        }
    }

    /// <summary>
    /// The check after a creative rewrite, as the book chat does it: the new prose, and whether what the rewrite was asked
    /// for (<paramref name="goals"/>) is done. Blocking patches are applied. What would need yet another rewrite is left to
    /// the author in the report, so a chapter is never rewritten in circles.
    /// </summary>
    private async Task CheckRewrittenAsync(int bookId, int chapterId, string? goals, bool finalizeStatus, CancellationToken ct)
    {
        if (await _repo.GetChapterAsync(bookId, chapterId) is not { } chapter || string.IsNullOrWhiteSpace(chapter.Content)) return;
        await _state.ReportStepAsync(_notifier, bookId, AgentRole.ContinuityChecker, chapterId);
        await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.recheck", new { n = chapter.Number }), false, ct);
        var result = await _continuity.CheckAsync(bookId, chapterId, ct, goals);
        ct.ThrowIfCancellationRequested();
        if (!result.HasIssues) return;

        var blocking = EditorAgent.AutoApplied(result);
        var patches = EditorAgent.SelectPatches(blocking);
        if (patches.Length > 0)
        {
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.Editor, chapterId);
            await _notifier.NotifyWorkflowProgressAsync(bookId,
                Texts.T("agents.applyingFixes", new { count = patches.Length, n = chapter.Number }), false, ct);
            await _editor.ApplyMechanicalFixesAsync(bookId, chapterId, new CheckerResult(true, patches, result.Summary), finalizeStatus, ct);
        }
        var left = EditorAgent.SelectRewrites(blocking).Count;
        if (left > 0)
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.recheckLeft", new { count = left, n = chapter.Number }), false, ct);
    }

    /// <summary>
    /// Autonomous books: summarizes a finished chapter (its summary and the state after it, which the next chapter's
    /// writer starts from) and applies what the summarizer found — new characters, plot-thread status changes, lasting
    /// changes to characters and locations — directly, as nobody reviews proposals here. Best effort: a failure is
    /// logged and the run goes on without it (the chapter is summarized again when it is next written).
    /// </summary>
    private async Task SummarizeAndApplyAsync(int bookId, int chapterId, CancellationToken ct)
    {
        try
        {
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.ChapterSummarizer, chapterId);
            if (await _summarizer.SummarizeAsync(bookId, chapterId, ct) is not { } summary) return;
            var chapter = await _repo.GetChapterAsync(bookId, chapterId);
            // Characters' and threads' chapter-number fields count sections.
            var section = chapter?.SectionId is int sid ? await _repo.GetSectionAsync(bookId, sid) : null;
            var sectionNumber = (section?.Number ?? chapter?.Number ?? 0).ToString();

            foreach (var c in summary.NewCharacters)
                await _content.UpsertCharacterAsync(bookId, c.Name, new Dictionary<string, string>
                {
                    ["role"] = c.Role.ToString(), ["notes"] = c.Description, ["firstAppearanceChapterNumber"] = sectionNumber,
                }, AgentCreatedBy.Summarizer);

            var statuses = (await _repo.GetPlotThreadsAsync(bookId)).ToDictionary(t => t.Name, t => t.Status, StringComparer.OrdinalIgnoreCase);
            foreach (var t in summary.ThreadChanges.Where(t => statuses.GetValueOrDefault(t.Name) != t.Status))
            {
                var changes = new Dictionary<string, string> { ["status"] = t.Status.ToString() };
                if (t.Status == PlotThreadStatus.Resolved) changes["resolvedChapterNumber"] = sectionNumber;
                await _content.UpsertPlotThreadAsync(bookId, t.Name, changes, AgentCreatedBy.Summarizer);
            }

            // Changes an earlier version of this chapter recorded that its prose no longer shows.
            foreach (var d in summary.DroppedChanges)
                await _content.ArchiveStoryChangeAsync(bookId, d.Id);

            var characters = (await _repo.GetCharacterCardsAsync(bookId)).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in summary.StateChanges)
                await _content.AddStoryChangeAsync(bookId, isLocation: !characters.Contains(c.Name), c.Name, chapterId, c.Change);

            // Details planted for later become Foreshadowing threads, introduced in this chapter's section.
            foreach (var s in summary.Setups)
                await _content.UpsertPlotThreadAsync(bookId, s.Name, new Dictionary<string, string>
                {
                    ["type"] = PlotThreadType.Foreshadowing.ToString(), ["description"] = s.Description,
                    ["introducedChapterNumber"] = sectionNumber,
                }, AgentCreatedBy.Summarizer);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Book {BookId}] Summarizing chapter {ChapterId} failed.", bookId, chapterId);
            _repo.DiscardPendingChanges();
        }
    }

    /// <summary>
    /// Runs the 4-phase planning pipeline, optionally skipping phases already marked Complete.
    /// Handles Q&amp;A upfront and delegates each phase to its dedicated agent.
    /// Returns the chapter list from Phase 4, or the existing chapters when Phase 4 is skipped.
    /// </summary>
    private async Task<IReadOnlyList<Chapter>> RunPlanningPipelineAsync(
        int bookId,
        bool skipStoryBible,
        bool skipCharacters,
        bool skipPlotThreads,
        bool skipChapters,
        CancellationToken ct)
    {
        var book = await ReloadBookAsync(bookId);

        _state.UpdateRunRole(bookId, AgentRole.Planner, null);
        await _notifier.NotifyStatusChangedAsync(bookId, AgentRole.Planner, RunStates.Running, ct: ct);

        // Clarifications: asked once. The questions are saved open and answered on the Clarifications
        // page, so an interrupted round loses nothing — a re-run waits for the questions still open
        // instead of asking new ones.
        if (book.ClarificationsStatus == PlanningPhaseStatus.Complete)
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.skipClarifications"), false, ct);
        }
        else
        {
            bool roundComplete;
            if ((await _repo.GetClarificationsAsync(bookId)).Any(c => c.IsOpen))
            {
                roundComplete = await _questions.WaitForAnswersAsync(bookId, ct);
            }
            else
            {
                var ancestorRef = Prompts.Current.AncestorReference(await _repo.GetAncestorPlanningContextAsync(bookId, ct));
                var bkCtx = Prompts.Current.QuestionGatheringUser(book, ancestorRef);
                var questions = await _questions.GatherQuestionsAsync(bookId, bkCtx, Prompts.Current.AuthorLanguage, ct);
                roundComplete = questions.Count == 0 || await _questions.AskQuestionsAsync(bookId, questions, ct);
            }

            // Reset by the author while waiting (Archive all): plan without, and ask again next run.
            book = await ReloadBookAsync(bookId);
            book.ClarificationsStatus = roundComplete ? PlanningPhaseStatus.Complete : PlanningPhaseStatus.NotStarted;
            await _repo.UpdateAsync(book);
        }

        // Phase 1: Story Bible
        StoryBible bible;
        if (skipStoryBible)
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.skipStoryBible"), false, ct);
            bible = await _repo.GetStoryBibleAsync(bookId)
                ?? throw new InvalidOperationException("Story Bible is marked complete but was not found in DB.");
        }
        else
        {
            bible = await _storyBibleAgent.RunAsync(book, ct);
        }

        // Phase 2: Character Cards
        IReadOnlyList<CharacterCard> characters;
        if (skipCharacters)
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.skipCharacters"), false, ct);
            characters = (await _repo.GetCharacterCardsAsync(bookId)).ToList();
        }
        else
        {
            characters = await _charactersAgent.RunAsync(book, bible, ct);
        }

        // Phase 3: Plot Threads
        IReadOnlyList<PlotThread> threads;
        if (skipPlotThreads)
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.skipPlotThreads"), false, ct);
            threads = (await _repo.GetPlotThreadsAsync(bookId)).ToList();
        }
        else
        {
            threads = await _plotThreadsAgent.RunAsync(book, bible, characters, ct);
        }

        // Phase 4: Chapter Outlines
        IReadOnlyList<Chapter> chapters;
        if (skipChapters)
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.skipChapterOutlines"), false, ct);
            chapters = (await _repo.GetChaptersAsync(bookId)).ToList();
        }
        else
        {
            chapters = await _planner.RunAsync(book, bible, characters, threads, ct);
        }

        await _notifier.NotifyStatusChangedAsync(bookId, AgentRole.Planner, RunStates.Done, ct: ct);
        return chapters;
    }

    /// <summary>The book with its active chapters and clarifications, freshly read.</summary>
    private async Task<Book> ReloadBookAsync(int bookId) =>
        await _repo.GetByIdWithActiveDetailsAsync(bookId)
            ?? throw new InvalidOperationException($"Book {bookId} not found.");

    private static (bool skipSb, bool skipChars, bool skipThreads, bool skipChapters) GetPlanningSkipFlags(Book book) =>
        (book.StoryBibleStatus  == PlanningPhaseStatus.Complete,
         book.CharactersStatus  == PlanningPhaseStatus.Complete,
         book.PlotThreadsStatus == PlanningPhaseStatus.Complete,
         book.ChaptersStatus    == PlanningPhaseStatus.Complete);

    private Task ReportAgentErrorAsync(int bookId, AgentRole role, int? chapterId, string message) =>
        AgentBase.ReportAgentErrorCoreAsync(_repo, _notifier, _logger, bookId, role, chapterId, message);

    public async Task ResumeWithAnswerAsync(int messageId, string answer, CancellationToken ct = default, string? origin = null)
    {
        var message = await _repo.FindMessageByIdAsync(messageId);
        if (message is null)
        {
            _logger.LogWarning("[Book ?] ResumeWithAnswerAsync: no message found for messageId={MessageId}. Answer silently dropped.", messageId);
            return;
        }

        // Idempotency: if already resolved, do nothing
        if (message.IsResolved)
        {
            _logger.LogWarning("[Book {BookId}] ResumeWithAnswerAsync: message {MessageId} already resolved. Answer silently dropped.",
                message.BookId, messageId);
            return;
        }

        // Mark message resolved in DB
        message.IsResolved = true;
        await _repo.UpdateMessageAsync(message);

        // Persist answer as a new message
        await _repo.AddMessageAsync(new AgentMessage
        {
            BookId = message.BookId,
            ChapterId = message.ChapterId,
            AgentRole = message.AgentRole,
            MessageType = MessageType.Answer,
            Content = answer,
            IsResolved = true,
            QuestionMessageId = message.Id,
            Origin = origin,
        });

        // Other open tabs/devices still show the question box until they re-read the messages.
        await NotifySafelyAsync(message.BookId, () => _notifier.NotifyMessagesUpdatedAsync(message.BookId, CancellationToken.None));

        // Unblock the waiting agent (in-process path — works normally or after rehydration)
        var resolved = _state.TryResolvePending(message.BookId, messageId, answer);
        if (!resolved)
        {
            _logger.LogWarning("[Book {BookId}] No in-memory pending TCS for message {MessageId} — run may have been rehydrated or answer was already handled.", message.BookId, messageId);
        }
    }
}
