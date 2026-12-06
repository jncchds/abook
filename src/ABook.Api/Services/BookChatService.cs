using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;

namespace ABook.Api.Services;

public enum BookChatResult { Started, Done, NotInteractive, Busy, AtCapacity, Invalid, NotFound, Stale, Blocked }

/// <param name="Stale">Proposals whose target changed since (apply) or since they were applied (undo) — confirm with force.</param>
public sealed record BookChatOutcome(
    BookChatResult Result, string? Message = null, int? MessageId = null, IReadOnlyList<StaleProposal>? Stale = null);

public sealed record StaleProposal(int Id, string Label);

/// <summary>
/// Book-chat operations of an Interactive book, shared by the REST controller and the MCP tools. Every
/// operation that calls the LLM or changes the book (reply, apply, undo) is an agent run started through
/// <see cref="AgentRunnerService"/>, so the book does one thing at a time and Stop ends it.
/// </summary>
public class BookChatService(
    IServiceScopeFactory scopeFactory,
    AgentRunnerService runner,
    AgentRunStateService runState)
{
    /// <summary>
    /// Saves the author's message and starts the reply in the background. <paramref name="origin"/> marks a message
    /// that did not come from the web UI (the Telegram bot).
    /// </summary>
    public async Task<BookChatOutcome> SendAsync(int bookId, string text, string? origin = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return new(BookChatResult.Invalid, Texts.T("api.chat.empty"));
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        if (IsBusy(bookId)) return Busy();

        var message = await repo.AddChatMessageAsync(new BookChatMessage
        {
            BookId = bookId, Role = BookChatRole.Author, Content = text.Trim(), Status = BookChatMessageStatus.Pending,
            Origin = origin,
        });
        return await StartReplyAsync(repo, scope, bookId, message);
    }

    /// <summary>
    /// "Anything else?" on a reply's suggestions: sends the author's note together with that reply's suggestions, and
    /// the answer is a full corrected list that replaces the open ones. An empty note asks just to fix them.
    /// </summary>
    public async Task<BookChatOutcome> ReviseAsync(int bookId, int messageId, string? text, string? origin = null)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        var revised = await repo.GetChatMessageAsync(bookId, messageId);
        if (revised is not { Role: BookChatRole.Assistant, HiddenAt: null } || !revised.Proposals.Any(BookChatAgent.IsRevisable))
            return new(BookChatResult.NotFound, Texts.T("api.chat.noOpenSuggestions"));
        if (IsBusy(bookId)) return Busy();

        var message = await repo.AddChatMessageAsync(new BookChatMessage
        {
            BookId = bookId, Role = BookChatRole.Author, Status = BookChatMessageStatus.Pending, Origin = origin,
            Content = string.IsNullOrWhiteSpace(text) ? Prompts.For((await repo.GetByIdAsync(bookId))?.Language).BookChatReviseDefault : text.Trim(),
            RevisesMessageId = revised.Id,
        });
        return await StartReplyAsync(repo, scope, bookId, message);
    }

    /// <summary>Answers again an author message whose reply failed or was stopped.</summary>
    public async Task<BookChatOutcome> RetryAsync(int bookId, int messageId)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        var message = await repo.GetChatMessageAsync(bookId, messageId);
        if (message is not { Role: BookChatRole.Author, Status: BookChatMessageStatus.Failed })
            return new(BookChatResult.NotFound, Texts.T("api.chat.onlyFailedRetry"));
        if (message.HiddenAt is not null)
            return new(BookChatResult.NotFound, Texts.T("api.chat.rewound"));
        if (IsBusy(bookId)) return Busy();
        message.Status = BookChatMessageStatus.Pending;
        await repo.UpdateChatMessageAsync(message);
        return await StartReplyAsync(repo, scope, bookId, message);
    }

    private async Task<BookChatOutcome> StartReplyAsync(IBookRepository repo, IServiceScope scope, int bookId, BookChatMessage message)
    {
        var notifier = scope.ServiceProvider.GetRequiredService<IBookNotifier>();
        var result = runner.TryStart(bookId, AgentRole.BookChat, null, (o, c) => o.RunBookChatTurnAsync(bookId, message.Id, c));
        if (result != RunStartResult.Success)
        {
            message.Status = BookChatMessageStatus.Failed;
            await repo.UpdateChatMessageAsync(message);
        }
        await notifier.NotifyBookChatAsync(bookId, message.Id);
        return result == RunStartResult.Success
            ? new(BookChatResult.Started, MessageId: message.Id)
            : FromRunStart(result, message.Id);
    }

    /// <summary>
    /// The opening reply of a new Interactive book: a Story Bible proposal and questions. Only while nobody has
    /// written in the chat yet — events (such as a failed first attempt) do not count, so it can be retried.
    /// </summary>
    public async Task<BookChatOutcome> KickoffAsync(int bookId)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        if ((await repo.GetChatMessagesAsync(bookId)).Any(m => m.Role != BookChatRole.Event))
            return new(BookChatResult.Invalid, Texts.T("api.chat.alreadyStarted"));
        if (IsBusy(bookId)) return Busy();
        return Start(bookId, (o, c) => o.RunBookChatTurnAsync(bookId, null, c));
    }

    /// <summary>
    /// Applies proposals in the background. Without <paramref name="force"/>, refuses (Stale) when a target changed
    /// since it was proposed, so the author can confirm overwriting that change.
    /// </summary>
    public async Task<BookChatOutcome> ApplyAsync(int bookId, IReadOnlyList<int> ids, bool force)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        var proposals = (await repo.GetProposalsAsync(bookId, ids)).Where(ProposalExecutor.CanApply).ToList();
        if (proposals.Count == 0) return new(BookChatResult.NotFound, Texts.T("api.chat.nothingApplicable"));
        if (IsBusy(bookId)) return Busy();

        var executor = scope.ServiceProvider.GetRequiredService<ProposalExecutor>();
        var chosen = proposals.Count;
        proposals = (await executor.WithEarlierPlacementsAsync(bookId, proposals)).ToList();
        var alsoNote = proposals.Count > chosen
            ? Texts.T("api.chat.alsoApplying", new { labels = string.Join("; ", proposals.Skip(chosen).Select(p => p.Label)) })
            : null;

        if (!force)
        {
            var stale = await executor.FindStaleAsync(bookId, proposals);
            if (stale.Count > 0)
                return new(BookChatResult.Stale,
                    Texts.T("api.chat.staleApply"),
                    Stale: stale.Select(p => new StaleProposal(p.Id, p.Label)).ToList());
        }
        var applyIds = proposals.Select(p => p.Id).ToList();
        var started = Start(bookId, (o, c) => o.ApplyProposalsAsync(bookId, applyIds, c));
        return started.Result == BookChatResult.Started && alsoNote is not null ? started with { Message = alsoNote } : started;
    }

    // ── The chapter and section runs of an Interactive book (see ChapterRunService) ─────────────────────────
    // Each posts a suggestion and applies it at once, so the run goes through the chat's own cycle — undo, the check
    // after a write or revision, the fixes offered as suggestions — exactly as if the chat had proposed it.

    /// <summary>
    /// ✍️ Writes (or rewrites from its outline) one chapter: written, summarized, checked, the fixes offered; the premise
    /// and Story Bible lock as with any chapter write.
    /// </summary>
    public Task<BookChatOutcome> WriteChapterAsync(int bookId, int chapterId, string? instructions = null) =>
        ProposeAndApplyAsync(bookId, async repo =>
        {
            var chapter = await repo.GetChapterAsync(bookId, chapterId);
            if (chapter is not { IsArchived: false }) return Refuse(Texts.T("api.chat.chapterGone"));
            var written = chapter.Content.Trim().Length > 0;
            return Propose(written ? Texts.T("api.chat.askedRewrite") : Texts.T("api.chat.askedWrite"),
                Action(BookChatActions.WriteChapter, Texts.T(written ? "api.chat.rewriteLabel" : "api.chat.writeLabel", new { n = chapter.Number, title = chapter.Title }),
                    chapter.Number, instructions: Trimmed(instructions)));
        });

    /// <summary>✍️ Writes every chapter of a section not written yet, one after another — the chat's write_section.</summary>
    public Task<BookChatOutcome> WriteSectionAsync(int bookId, int sectionId) =>
        ProposeAndApplyAsync(bookId, async repo =>
        {
            var section = await repo.GetSectionAsync(bookId, sectionId);
            if (section is not { IsArchived: false }) return Refuse(Texts.T("api.chat.sectionGone"));
            var own = (await repo.GetChaptersAsync(bookId)).Where(c => c.SectionId == sectionId).ToList();
            if (own.All(c => c.Content.Trim().Length > 0))
                return Refuse(Texts.T("api.chat.sectionAllWritten", new { n = section.Number }));
            if (own.Count == 1 && section.PlannedChapters > 1)
                return Refuse(Texts.T("api.chat.sectionNeedsBreakdown", new { n = section.Number, count = section.PlannedChapters }));
            return Propose(Texts.T("api.chat.askedWriteSection"),
                Action(BookChatActions.WriteSection, Texts.T("api.chat.writeSectionLabel", new { n = section.Number, title = section.Title }), section: section.Number));
        });

    /// <summary>
    /// 🖋 Edit prose: the chat's revise_chapter with the author's instructions, or a polish of the prose when there are
    /// none — then checked like any revision, with undo.
    /// </summary>
    public Task<BookChatOutcome> EditChapterAsync(int bookId, int chapterId, string? instructions = null) =>
        ProposeAndApplyAsync(bookId, async repo =>
        {
            var chapter = await repo.GetChapterAsync(bookId, chapterId);
            if (chapter is not { IsArchived: false }) return Refuse(Texts.T("api.chat.chapterGone"));
            return Propose(Texts.T("api.chat.askedEdit"),
                Action(BookChatActions.ReviseChapter, Texts.T("api.chat.editLabel", new { n = chapter.Number }), chapter.Number,
                    instructions: Trimmed(instructions) ?? Prompts.For((await repo.GetByIdAsync(bookId))?.Language).BookChatEditProse));
        });

    /// <summary>🔍 Checks written chapters (one, or each written one of a section); the fixes come back as suggestions.</summary>
    public Task<BookChatOutcome> CheckChaptersAsync(int bookId, IReadOnlyList<int> chapterIds, string request) =>
        ProposeAndApplyAsync(bookId, async repo =>
        {
            var chapters = (await repo.GetChaptersAsync(bookId)).Where(c => chapterIds.Contains(c.Id)).OrderBy(c => c.Number).ToList();
            if (chapters.Count == 0) return Refuse(Texts.T("api.chat.nothingToCheck"));
            return Propose(request, chapters.Select(c =>
                Action(BookChatActions.CheckChapter, Texts.T("api.chat.checkLabel", new { n = c.Number }), c.Number)).ToArray());
        });

    /// <summary>⋔ The planner divides a section into chapters; they come back as suggestions to apply together.</summary>
    public Task<BookChatOutcome> BreakDownSectionAsync(int bookId, int sectionId, int? chapters) =>
        ProposeAndApplyAsync(bookId, async repo =>
        {
            var section = await repo.GetSectionAsync(bookId, sectionId);
            if (section is not { IsArchived: false }) return Refuse(Texts.T("api.chat.sectionGone"));
            return Propose(Texts.T("api.chat.askedBreakDown"),
                Action(BookChatActions.BreakDownSection, Texts.T("api.chat.breakDownLabel", new { n = section.Number }), section: section.Number,
                    changes: chapters is int n ? [new(BookContentRender.PlannedChaptersField, n.ToString())] : []));
        });

    private static async Task SetStatusAsync(IBookRepository repo, IBookNotifier notifier, IReadOnlyList<ChatProposal> proposals,
        ChatProposalStatus status, string? note)
    {
        foreach (var p in proposals)
        {
            p.Status = status;
            p.ResultNote = note;
            await repo.UpdateProposalAsync(p);
        }
        if (proposals.Count > 0) await notifier.NotifyBookChatAsync(proposals[0].BookId, proposals[0].MessageId, CancellationToken.None);
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static RawChatAction Action(string type, string label, int? chapter = null, int? section = null,
        string? instructions = null, IReadOnlyList<KeyValuePair<string, string>>? changes = null) =>
        new(type, label, chapter, null, changes ?? [], instructions, null, null, null, null, section);

    private sealed record Proposal(string? Content, IReadOnlyList<RawChatAction> Actions, string? Refusal);
    private static Proposal Propose(string content, params RawChatAction[] actions) => new(content, actions, null);
    private static Proposal Refuse(string reason) => new(null, [], reason);

    private async Task<BookChatOutcome> ProposeAndApplyAsync(int bookId, Func<IBookRepository, Task<Proposal>> make)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        if (IsBusy(bookId)) return Busy();
        var proposal = await make(repo);
        if (proposal.Content is null) return new(BookChatResult.Invalid, proposal.Refusal);
        var message = await scope.ServiceProvider.GetRequiredService<BookChatAgent>()
            .ProposeAsync(bookId, proposal.Content, proposal.Actions);
        var proposals = message.Proposals.Where(ProposalExecutor.CanApply).ToList();
        if (proposals.Count == 0)
            return new(BookChatResult.Invalid, message.Proposals.FirstOrDefault()?.ResultNote ?? Texts.T("api.chat.cannotNow"), message.Id);
        // The author pressed the button: these are not suggestions to accept. They are queued at once (no Apply/Reject)
        // and go back to Pending only if the run cannot start; the card stays as the record, with undo once done.
        var notifier = scope.ServiceProvider.GetRequiredService<IBookNotifier>();
        await SetStatusAsync(repo, notifier, proposals, ChatProposalStatus.Queued, Texts.T("api.chat.startingNow"));
        var started = Start(bookId, (o, c) => o.ApplyProposalsAsync(bookId, proposals.Select(p => p.Id).ToList(), c));
        if (started.Result == BookChatResult.Started) return started with { MessageId = message.Id };
        await SetStatusAsync(repo, notifier, proposals, ChatProposalStatus.Pending, null);
        return started;
    }

    /// <summary>
    /// Rejects pending (or queued) proposals. Nothing in the book changes, so this runs right away — but when it settles
    /// the last follow-up a queued chapter write was waiting for, that write starts in the background.
    /// </summary>
    public async Task<BookChatOutcome> RejectAsync(int bookId, IReadOnlyList<int> ids)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        var messages = new HashSet<int>();
        foreach (var p in await repo.GetProposalsAsync(bookId, ids))
            if (p.Status is ChatProposalStatus.Pending or ChatProposalStatus.Failed or ChatProposalStatus.Queued)
            {
                p.Status = ChatProposalStatus.Rejected;
                p.ResultNote = Texts.T("api.chat.rejected");
                await repo.UpdateProposalAsync(p);
                messages.Add(p.MessageId);
            }
        if (messages.Count == 0) return new(BookChatResult.NotFound, Texts.T("api.chat.nonePending"));
        await scope.ServiceProvider.GetRequiredService<IBookNotifier>()
            .NotifyBookChatAsync(bookId, messages.Count == 1 ? messages.First() : null);
        return new(BookChatResult.Done, await ContinueQueueAsync(scope, bookId));
    }

    /// <summary>
    /// Starts the queued chapter write whose turn has come, if any and the book is idle — after the summaries that
    /// waited for the rejected fixes (<see cref="ProposalExecutor.SummarizeSettledAsync"/>), which also start on their
    /// own when nothing is queued. Returns a note for the author.
    /// </summary>
    private async Task<string?> ContinueQueueAsync(IServiceScope scope, int bookId)
    {
        if (IsBusy(bookId)) return null;
        var executor = scope.ServiceProvider.GetRequiredService<ProposalExecutor>();
        var settled = await executor.SettledStaleChaptersAsync(bookId);
        if (await executor.NextQueuedAsync(bookId) is not { } next)
        {
            if (settled.Count == 0) return null;
            return runner.TryStart(bookId, AgentRole.BookChat, null, (o, c) => o.ApplyProposalsAsync(bookId, [], c)) == RunStartResult.Success
                ? Texts.T("api.chat.summarizing")
                : null;
        }
        return runner.TryStart(bookId, AgentRole.BookChat, null, (o, c) => o.ApplyProposalsAsync(bookId, [next.Id], c)) == RunStartResult.Success
            ? $"Starting \"{next.Label}\"."
            : null;
    }

    /// <summary>📝 Summarizes a written chapter again (the chat's summarize_chapter); what it found comes back as suggestions.</summary>
    public Task<BookChatOutcome> SummarizeChapterAsync(int bookId, int chapterId) =>
        ProposeAndApplyAsync(bookId, async repo =>
        {
            var chapter = await repo.GetChapterAsync(bookId, chapterId);
            if (chapter is not { IsArchived: false }) return Refuse(Texts.T("api.chat.chapterGone"));
            if (chapter.Content.Trim().Length == 0) return Refuse(Texts.T("api.notWrittenFirst", new { n = chapter.Number }));
            return Propose(Texts.T("api.chat.askedSummarize", new { n = chapter.Number }),
                Action(BookChatActions.SummarizeChapter, Texts.T("chat.summarizeLabel", new { n = chapter.Number }), chapter.Number));
        });

    /// <summary>
    /// Undoes an applied proposal in the background. Without <paramref name="force"/>, refuses (Stale) when its target
    /// was edited after it was applied, since undoing discards that edit.
    /// </summary>
    public async Task<BookChatOutcome> UndoAsync(int bookId, int proposalId, bool force)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        var proposal = await repo.GetProposalAsync(bookId, proposalId);
        if (proposal is null) return new(BookChatResult.NotFound, Texts.T("api.chat.changeNotFound"));
        if (IsBusy(bookId)) return Busy();

        var executor = scope.ServiceProvider.GetRequiredService<ProposalExecutor>();
        if (await executor.UndoBlockerAsync(bookId, proposal) is { } blocker) return new(BookChatResult.Blocked, blocker);
        if (!force && await executor.IsUndoStaleAsync(bookId, proposal))
            return new(BookChatResult.Stale, Texts.T("api.chat.staleUndo"),
                Stale: [new StaleProposal(proposal.Id, proposal.Label)]);
        return Start(bookId, (o, c) => o.UndoProposalAsync(bookId, proposalId, c));
    }

    /// <summary>Locks the premise and Story Bible: the book starts its writing stage.</summary>
    /// <summary>
    /// "Intended" on a conflict the chat flagged: the author means it. Saves it as a note (a memo for the whole book), so
    /// the chat stops raising it and the checker treats it as canon, and marks the conflict as accepted.
    /// </summary>
    public async Task<BookChatOutcome> AcceptConflictAsync(int bookId, int messageId, int index)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        var message = await repo.GetChatMessageAsync(bookId, messageId);
        var conflicts = message is { Role: BookChatRole.Assistant, HiddenAt: null } ? ChatConflict.ListOf(message.ConflictsJson) : [];
        if (index < 0 || index >= conflicts.Count) return new(BookChatResult.NotFound, Texts.T("api.chat.noConflict"));
        var conflict = conflicts[index];
        if (conflict.AcceptedNoteId is not null) return new(BookChatResult.Done, Texts.T("api.chat.conflictAlreadyAccepted"));

        var text = string.IsNullOrWhiteSpace(conflict.Canon)
            ? Texts.T("chat.intendedNote", new { description = conflict.Description.Trim() })
            : Texts.T("chat.intendedNoteCanon", new { description = conflict.Description.Trim(), canon = conflict.Canon.Trim() });
        var note = await scope.ServiceProvider.GetRequiredService<BookContentService>().AddNoteAsync(bookId, text);
        conflicts[index] = conflict with { AcceptedNoteId = note.ClarificationId };
        message!.ConflictsJson = ChatConflict.Json(conflicts);
        await repo.UpdateChatMessageAsync(message);
        await scope.ServiceProvider.GetRequiredService<IBookNotifier>().NotifyBookChatAsync(bookId, messageId);
        return new(BookChatResult.Done, Texts.T("api.chat.conflictAccepted"));
    }

    public Task<BookChatOutcome> LockBibleAsync(int bookId) => SetBibleLockAsync(bookId, locked: true);

    /// <summary>Author only (never offered to the LLM or over MCP): makes the premise and Story Bible editable again.</summary>
    public Task<BookChatOutcome> UnlockBibleAsync(int bookId) => SetBibleLockAsync(bookId, locked: false);

    private async Task<BookChatOutcome> SetBibleLockAsync(int bookId, bool locked)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        if (await RequireInteractiveAsync(repo, bookId) is { } refused) return refused;
        if (IsBusy(bookId)) return Busy();
        var content = scope.ServiceProvider.GetRequiredService<BookContentService>();
        var changed = locked ? await content.LockStoryBibleAsync(bookId) : await content.UnlockStoryBibleAsync(bookId);
        if (!changed) return new(BookChatResult.Done, locked ? Texts.T("api.chat.alreadyLocked") : Texts.T("api.chat.notLocked"));
        await scope.ServiceProvider.GetRequiredService<BookChatAgent>().AddEventAsync(bookId, locked
            ? Texts.T("chat.locked")
            : Texts.T("api.chat.unlocked"));
        return new(BookChatResult.Done);
    }

    /// <summary>Waits until the book's run has finished, or the timeout passes. True when the book is idle.</summary>
    public async Task<bool> WaitUntilIdleAsync(int bookId, TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (IsBusy(bookId))
        {
            if (DateTime.UtcNow >= deadline) return false;
            await Task.Delay(500, ct);
        }
        return true;
    }

    public bool IsBusy(int bookId) => runState.GetStatus(bookId) is { IsActive: true };

    private BookChatOutcome Start(int bookId, Func<IAgentOrchestrator, CancellationToken, Task> action)
    {
        var result = runner.TryStart(bookId, AgentRole.BookChat, null, action);
        return result == RunStartResult.Success ? new(BookChatResult.Started) : FromRunStart(result, null);
    }

    private static BookChatOutcome FromRunStart(RunStartResult result, int? messageId) => result switch
    {
        RunStartResult.AtCapacity => new(BookChatResult.AtCapacity, result.ToMessage(), messageId),
        _ => new(BookChatResult.Busy, result.ToMessage(), messageId),
    };

    private static BookChatOutcome Busy() =>
        new(BookChatResult.Busy, Texts.T("api.chat.busy"));

    private static async Task<BookChatOutcome?> RequireInteractiveAsync(IBookRepository repo, int bookId)
    {
        var book = await repo.GetByIdAsync(bookId);
        if (book is null) return new(BookChatResult.NotFound, Texts.T("api.bookNotFound"));
        return book.Mode == BookMode.Interactive
            ? null
            : new(BookChatResult.NotInteractive, Texts.T("api.chat.interactiveOnly"));
    }
}
