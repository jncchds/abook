using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>
/// Applies the proposals the author approved in the book chat, and undoes applied ones. Quick changes (bible,
/// characters, threads, outlines, notes) run first, in reply order; prose changes (write, revise, patch) run
/// after them, and each written or revised chapter is then summarized and checked, with what the check finds
/// posted back to the chat as new proposals. Chapter writes and revisions go one full cycle at a time: the later
/// ones of a batch are queued and each starts once the chapter before it is checked and its follow-ups settled.
/// </summary>
public class ProposalExecutor(
    IBookRepository repo,
    IBookNotifier notifier,
    AgentRunStateService state,
    BookContentService content,
    BookChatAgent chat,
    WriterAgent writer,
    EditorAgent editor,
    ContinuityCheckerAgent checker,
    ChapterSummarizer summarizer,
    IllustrationPlannerAgent illustrationPlanner,
    PlannerAgent planner,
    ILogger<ProposalExecutor> logger)
{
    /// <summary>Types whose preview shows the target as it read when proposed — applying after it changed needs confirming.</summary>
    private static readonly HashSet<string> StaleChecked =
    [
        BookChatActions.UpdatePremise, BookChatActions.UpdateStoryBible,
        BookChatActions.UpsertCharacter, BookChatActions.ArchiveCharacter,
        BookChatActions.UpsertPlotThread, BookChatActions.ArchivePlotThread,
        BookChatActions.UpsertLocation, BookChatActions.ArchiveLocation,
        BookChatActions.UpdateChapterOutline, BookChatActions.ArchiveChapter,
        BookChatActions.UpdateSectionPlan, BookChatActions.ArchiveSection,
    ];

    /// <summary>The proposals whose target changed since they were proposed: applying them would overwrite that change.</summary>
    public async Task<IReadOnlyList<ChatProposal>> FindStaleAsync(int bookId, IReadOnlyList<ChatProposal> proposals)
    {
        var stale = new List<ChatProposal>();
        foreach (var p in proposals.Where(p => StaleChecked.Contains(p.Type)))
            if (await content.RenderAsync(bookId, p.Target) != p.PreviewBefore) stale.Add(p);
        return stale;
    }

    /// <summary>Why <paramref name="p"/> cannot be undone now, or null when it can.</summary>
    public async Task<string?> UndoBlockerAsync(int bookId, ChatProposal p)
    {
        if (BookChatActions.IsStep(p.Type)) return Texts.T("chat.undo.step");
        if (p.Type == BookChatActions.WriteSection)
            return Texts.T("chat.undo.section");
        if (p.Status != ChatProposalStatus.Applied) return Texts.T("chat.undo.notApplied");
        if (p.Type is BookChatActions.UpdatePremise or BookChatActions.UpdateStoryBible
            && await repo.GetByIdAsync(bookId) is { } book && BookContentService.IsBibleLocked(book))
            return Texts.T("chat.undo.locked");
        var applied = await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Applied);
        var later = applied.FirstOrDefault(o => o.Id != p.Id && o.Target == p.Target && p.Target is not null && o.AppliedAt > p.AppliedAt);
        if (later is not null) return Texts.T("chat.undo.later", new { label = later.Label });
        var dependent = applied.FirstOrDefault(o => o.DependsOnProposalId == p.Id);
        if (dependent is not null) return Texts.T("chat.undo.dependent", new { label = dependent.Label });
        // Undoing an added chapter removes it: not while it holds prose (written in the chat or by hand).
        if (p.Type == BookChatActions.AddChapter && p.Target is { } t && t.StartsWith("chapter:")
            && int.TryParse(t[8..], out var chapterId)
            && await repo.GetChapterAsync(bookId, chapterId) is { IsArchived: false } chapter && chapter.Content.Trim().Length > 0)
            return Texts.T("chat.undo.chapterWritten", new { n = chapter.Number });
        // Undoing an added section removes it with its chapters: not while one of them holds prose.
        if (p.Type == BookChatActions.AddSection && p.Target is { } st && st.StartsWith("section:")
            && int.TryParse(st[8..], out var sectionId)
            && (await repo.GetChaptersAsync(bookId)).FirstOrDefault(c => c.SectionId == sectionId && c.Content.Trim().Length > 0) is { } writtenChapter)
            return Texts.T("chat.undo.sectionChapterWritten", new { n = writtenChapter.Number });
        return null;
    }

    /// <summary>True when the target no longer reads as the change left it (edited since): undo would discard that edit.</summary>
    public async Task<bool> IsUndoStaleAsync(int bookId, ChatProposal p) =>
        // Undoing an added detail takes out only that detail, whatever else changed in the plan.
        p.Type != BookChatActions.AddDetail &&
        p.Target is not null && p.AfterJson is not null && await content.RenderAsync(bookId, p.Target) != p.AfterJson;

    // ── Apply ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// Whether <paramref name="p"/> can be applied now: pending, failed or queued (applying a queued one starts it
    /// early) — or a step already run, which may run again.
    /// </summary>
    public static bool CanApply(ChatProposal p) =>
        p.Status is ChatProposalStatus.Pending or ChatProposalStatus.Failed or ChatProposalStatus.Queued
        || (p.Status == ChatProposalStatus.Applied && BookChatActions.IsStep(p.Type));

    /// <summary>
    /// Proposals that place a chapter or section (right after another one, or at the end): what they give depends on the
    /// order they run in, so a reply's placements run in the order the reply lists them.
    /// </summary>
    public static bool IsPlacement(ChatProposal p) =>
        p.Type is BookChatActions.MoveChapter or BookChatActions.MoveSection or BookChatActions.AddChapter or BookChatActions.AddSection;

    /// <summary>
    /// <paramref name="proposals"/> plus the open placements listed before one of them in the same reply (not of another
    /// alternative): the chat numbers a reply's actions against the book before it, and its moves and inserts only give
    /// the order it meant when they run in its order — applying a later one alone could put chapters elsewhere.
    /// </summary>
    public async Task<IReadOnlyList<ChatProposal>> WithEarlierPlacementsAsync(int bookId, IReadOnlyList<ChatProposal> proposals)
    {
        var result = proposals.ToList();
        foreach (var group in proposals.Where(IsPlacement).GroupBy(p => p.MessageId))
        {
            if (await repo.GetChatMessageAsync(bookId, group.Key) is not { } message) continue;
            var last = group.Max(p => p.Ordinal);
            var options = proposals.Where(p => p.MessageId == group.Key).Select(p => p.OptionGroup).ToHashSet();
            result.AddRange(message.Proposals.Where(o =>
                IsPlacement(o) && o.Ordinal < last && o.Status == ChatProposalStatus.Pending
                && (o.OptionGroup is null || options.Contains(o.OptionGroup))
                && result.All(r => r.Id != o.Id)));
        }
        return result;
    }

    /// <summary>Writing and revising a chapter each go through a full cycle — written, checked, reviewed — one chapter at a time.</summary>
    public static bool IsCycle(string type) => type is BookChatActions.WriteChapter or BookChatActions.ReviseChapter;

    /// <summary>
    /// Applies the proposals, then starts every queued write or revision whose turn has come (see
    /// <see cref="NextQueuedAsync"/>) — in this run, one after another, until one waits for the author. Before each,
    /// the summaries held back while fixes were open are written once those fixes are settled
    /// (<see cref="SummarizeSettledAsync"/>), so the next chapter is written from them.
    /// </summary>
    public async Task ApplyAsync(int bookId, IReadOnlyList<int> proposalIds, CancellationToken ct)
    {
        await ApplyBatchAsync(bookId, proposalIds, ct);
        while (true)
        {
            await SummarizeSettledAsync(bookId, ct);
            if (await NextQueuedAsync(bookId) is not { } next) break;
            await ApplyBatchAsync(bookId, [next.Id], ct);
        }
    }

    /// <summary>
    /// The queued write or revision whose turn has come: the one before it is applied and nothing proposed since then
    /// (its check's fixes, the characters and threads its summary found, chat replies about it) is still open. A queued
    /// one whose predecessor did not go through (rejected, failed, undone) goes back to Pending for the author to decide.
    /// </summary>
    public async Task<ChatProposal?> NextQueuedAsync(int bookId)
    {
        foreach (var q in await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Queued))
        {
            // Queued behind nothing: a button's action starting in its own run (BookChatService) — not this queue's.
            if (q.QueuedAfterProposalId is null) continue;
            var before = await repo.GetProposalAsync(bookId, q.QueuedAfterProposalId.Value);
            switch (before?.Status)
            {
                case ChatProposalStatus.Pending or ChatProposalStatus.Queued or ChatProposalStatus.Applying:
                    continue;
                case ChatProposalStatus.Applied when before.AppliedAt is DateTime appliedAt:
                    if ((await repo.GetOpenProposalsSinceAsync(bookId, appliedAt)).Count > 0) continue;
                    return q;
                default:
                    q.Status = ChatProposalStatus.Pending;
                    q.ResultNote = before is null
                        ? Texts.T("chat.notStartedGone")
                        : Texts.T("chat.notStartedFailed", new { label = before.Label });
                    await repo.UpdateProposalAsync(q);
                    await notifier.NotifyBookChatAsync(bookId, q.MessageId, CancellationToken.None);
                    continue;
            }
        }
        return null;
    }

    private async Task ApplyBatchAsync(int bookId, IReadOnlyList<int> proposalIds, CancellationToken ct)
    {
        // In reply order: a reply's inserts and moves are numbered against the book before it and placed one after another.
        var proposals = (await repo.GetProposalsAsync(bookId, proposalIds)).Where(CanApply)
            .OrderBy(p => p.MessageId).ThenBy(p => p.Ordinal).ToList();
        if (proposals.Count == 0) return;

        await RejectOtherOptionsAsync(bookId, proposals);

        var steps = proposals.Where(p => BookChatActions.IsStep(p.Type)).ToList();
        var sectionWrites = proposals.Where(p => p.Type == BookChatActions.WriteSection).ToList();
        var quick = proposals.Where(p => !BookChatActions.ProseActions.Contains(p.Type) && !BookChatActions.IsStep(p.Type)
                                         && p.Type != BookChatActions.WriteSection).ToList();
        var prose = proposals.Where(p => BookChatActions.ProseActions.Contains(p.Type)).ToList();
        foreach (var p in quick) await ApplyOneAsync(bookId, p, ct);

        // A section write becomes one write_chapter per unwritten chapter (after the quick changes, so chapters they
        // added are included), queued with the batch's other writes below.
        foreach (var p in sectionWrites) prose.AddRange(await ExpandSectionWriteAsync(bookId, p, prose, ct));

        // Offered before the prose runs, so these offers don't hold up the chapters queued below.
        await WithdrawBreakdownsAsync(bookId, proposals, ct);
        await OfferNextStepsAsync(bookId, quick, prose);
        await OfferNoteRangesAsync(bookId, quick);

        // One chapter may shape the next: only the first write/revision runs now. Each later one is queued behind
        // the one before it and starts once that chapter is written, checked and its follow-ups are settled.
        var cycles = prose.Where(p => IsCycle(p.Type)).ToList();
        for (var i = 1; i < cycles.Count; i++)
        {
            var q = cycles[i];
            q.Status = ChatProposalStatus.Queued;
            q.QueuedAfterProposalId = cycles[i - 1].Id;
            q.ResultNote = Texts.T("chat.queuedAfter", new { label = cycles[i - 1].Label });
            await repo.UpdateProposalAsync(q);
            await notifier.NotifyBookChatAsync(bookId, q.MessageId, ct);
        }
        if (cycles.Count > 1) prose = prose.Except(cycles.Skip(1)).ToList();

        // Writing the first chapter moves the book to its writing stage.
        if (prose.Any(p => p.Type == BookChatActions.WriteChapter)
            && await repo.GetByIdAsync(bookId) is { Mode: BookMode.Interactive, StoryBibleLockedAt: null }
            && await content.LockStoryBibleAsync(bookId))
            await chat.AddEventAsync(bookId, Texts.T("chat.locked"));

        // Chapter → whether it needs a continuity check (written or revised; a patch alone only needs a new summary).
        var changed = new Dictionary<int, bool>();
        // Several patches of one chapter are applied as one edit (one chapter version), where the first of them stood.
        var patchGroups = prose.Where(p => p.Type == BookChatActions.PatchChapter)
            .GroupBy(p => ChatActionPayload.FromJson(p.PayloadJson).ChapterId)
            .Where(g => g.Key is not null && g.Count() > 1)
            .ToDictionary(g => g.First().Id, g => g.ToList());
        var grouped = patchGroups.Values.SelectMany(g => g).Select(p => p.Id).ToHashSet();
        foreach (var p in prose)
        {
            int? chapterId;
            if (patchGroups.TryGetValue(p.Id, out var group)) chapterId = await ApplyPatchGroupAsync(bookId, group, ct);
            else if (grouped.Contains(p.Id)) continue;
            else chapterId = await ApplyOneAsync(bookId, p, ct);
            if (chapterId is int id)
                changed[id] = changed.GetValueOrDefault(id) || p.Type != BookChatActions.PatchChapter;
        }

        foreach (var (chapterId, check) in changed)
            await FollowUpAsync(bookId, chapterId, check, ct, RevisionGoals(prose, chapterId));

        // Steps run last, so they see this batch's changes. A chapter whose prose changed above was already checked
        // (when written or revised) and, unless fixes held it back, summarized by its follow-up — not run twice.
        var summarized = changed.Count == 0 ? [] : await CurrentSummariesAsync(bookId, changed.Keys);
        foreach (var p in steps)
        {
            var chapterId = ChatActionPayload.FromJson(p.PayloadJson).ChapterId;
            var covered = chapterId is int id && changed.TryGetValue(id, out var checkedAlready)
                          && ((p.Type == BookChatActions.SummarizeChapter && summarized.Contains(id))
                              || (p.Type == BookChatActions.CheckChapter && checkedAlready));
            if (!covered) { await ApplyOneAsync(bookId, p, ct); continue; }
            p.AppliedAt = DateTime.UtcNow;
            await FinishAsync(bookId, p, ChatProposalStatus.Applied, Texts.T("chat.alreadyDone"));
        }
    }

    /// <summary>
    /// The write_section proposal: one write_chapter proposal per chapter of the section not written yet (and not
    /// already written by this batch), posted as a message of their own. Returns them for the caller's queue; the
    /// section write itself is Applied once they are posted, or Failed when there is nothing left to write.
    /// </summary>
    private async Task<IReadOnlyList<ChatProposal>> ExpandSectionWriteAsync(int bookId, ChatProposal p, IReadOnlyList<ChatProposal> batch, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        p.Status = ChatProposalStatus.Applying;
        await repo.UpdateProposalAsync(p);
        await notifier.NotifyBookChatAsync(bookId, p.MessageId, ct);
        try
        {
            var a = ChatActionPayload.FromJson(p.PayloadJson);
            var section = a.SectionId is int sectionId && await repo.GetSectionAsync(bookId, sectionId) is { IsArchived: false } s
                ? s
                : throw new InvalidOperationException(Texts.T("chat.sectionGone"));
            var inBatch = batch.Where(o => o.Type == BookChatActions.WriteChapter)
                .Select(o => ChatActionPayload.FromJson(o.PayloadJson).ChapterId).OfType<int>().ToHashSet();
            var chapters = (await repo.GetChaptersAsync(bookId))
                .Where(c => c.SectionId == section.Id && c.Content.Trim().Length == 0 && !inBatch.Contains(c.Id))
                .ToList();
            if (chapters.Count == 0)
                throw new InvalidOperationException(Texts.T("chat.sectionAllWritten", new { n = section.Number }));

            var actions = chapters.Select(c => Raw(BookChatActions.WriteChapter, Texts.T("chat.writeChapter", new { n = c.Number, title = c.Title }),
                chapter: c.Number, instructions: a.Instructions)).ToList();
            var message = await chat.ProposeAsync(bookId,
                Texts.T("chat.writingSection", new { n = section.Number, title = section.Title, count = chapters.Count }),
                actions, maxActions: actions.Count);
            p.AppliedAt = DateTime.UtcNow;
            await FinishAsync(bookId, p, ChatProposalStatus.Applied, Texts.T("chat.queuedSection", new { count = chapters.Count, n = section.Number }));
            return message.Proposals.OrderBy(o => o.Ordinal).ToList();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await FinishAsync(bookId, p, ChatProposalStatus.Failed, Texts.T("chat.stopped"));
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Book {BookId}] Expanding section write {ProposalId} failed.", bookId, p.Id);
            repo.DiscardPendingChanges();
            await FinishAsync(bookId, p, ChatProposalStatus.Failed, ex.Message);
            return [];
        }
    }

    /// <summary>
    /// A chapter added right after the last chapter of a note's range, or right before its first: offers to extend the
    /// note to take it in (an update_note card per note). Chapters added inside a range are in it already.
    /// </summary>
    private async Task OfferNoteRangesAsync(int bookId, IReadOnlyList<ChatProposal> quick)
    {
        var added = quick.Where(p => p.Status == ChatProposalStatus.Applied && p.Type == BookChatActions.AddChapter)
            .Select(p => TargetIdOrZero(p, "chapter:"))
            .Where(id => id > 0).ToList();
        if (added.Count == 0) return;
        var chapters = (await repo.GetChaptersAsync(bookId)).ToList();
        var clarifications = await repo.GetClarificationsAsync(bookId);
        var notes = BookChatNote.Of(clarifications);
        var actions = new List<RawChatAction>();
        foreach (var chapterId in added)
        {
            if (chapters.FirstOrDefault(c => c.Id == chapterId) is not { } chapter) continue;
            foreach (var (c, extendEnd) in ClarificationScope.AdjacentTo(chapter, chapters, clarifications))
            {
                if (notes.FirstOrDefault(n => n.Id == c.Id) is not { } note) continue;
                var from = extendEnd ? c.FromChapterNumber : chapter.Number;
                var to = extendEnd ? chapter.Number : c.ToChapterNumber;
                actions.Add(Raw(BookChatActions.UpdateNote, Texts.T("chat.extendNote", new { n = note.Number, chapter = chapter.Number }),
                    name: $"N{note.Number}",
                    changes: [new("from", from?.ToString() ?? ""), new("to", to?.ToString() ?? "")]));
            }
        }
        if (actions.Count > 0) await chat.ProposeAsync(bookId, Texts.T("chat.extendNotes"), actions);
    }

    /// <summary>
    /// The obvious next step after an outline is settled, offered as a card without asking the chat model: write a
    /// chapter whose outline was added or changed and that has no prose yet (write the section when several chapters of
    /// one section were outlined), or revise a written one to its new outline. A new section planned for several chapters
    /// gets no offer: the chat either lists its chapters or suggests break_down_section itself, as agreed with the author.
    /// Skipped when this batch already changed that chapter's prose or a card for it is still open.
    /// </summary>
    private async Task OfferNextStepsAsync(int bookId, IReadOnlyList<ChatProposal> quick, IReadOnlyList<ChatProposal> prose)
    {
        var applied = quick.Where(p => p.Status == ChatProposalStatus.Applied).ToList();
        var outlined = applied
            .Where(p => p.Type is BookChatActions.AddChapter or BookChatActions.UpdateChapterOutline or BookChatActions.AddDetail)
            .Select(p => (Proposal: p, ChapterId: p.Type == BookChatActions.AddDetail
                ? ChatActionPayload.FromJson(p.PayloadJson).ChapterId ?? 0
                : TargetIdOrZero(p, "chapter:")))
            .Where(x => x.ChapterId > 0)
            .ToList();
        var addedSections = applied
            .Where(p => p.Type == BookChatActions.AddSection)
            .Select(p => (Proposal: p, SectionId: TargetIdOrZero(p, "section:")))
            .Where(x => x.SectionId > 0)
            .ToList();
        if (outlined.Count == 0 && addedSections.Count == 0) return;

        var open = (await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Pending))
            .Concat(await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Failed))
            .Concat(prose)
            .Where(o => o.Type is BookChatActions.WriteChapter or BookChatActions.ReviseChapter
                or BookChatActions.WriteSection or BookChatActions.BreakDownSection)
            .ToList();
        bool OpenForSection(int sectionId) => open.Any(o => o.Type is BookChatActions.WriteSection or BookChatActions.BreakDownSection
                                                            && ChatActionPayload.FromJson(o.PayloadJson).SectionId == sectionId);
        var actions = new List<RawChatAction>();
        var lines = new List<string>();
        var allChapters = (await repo.GetChaptersAsync(bookId)).ToList();

        // A new section of one chapter: write it. One that still holds only the plan of several chapters is not ready to write.
        foreach (var (added, sectionId) in addedSections)
        {
            if (open.Any(o => o.DependsOnProposalId == added.Id) || OpenForSection(sectionId)) continue;
            if (await repo.GetSectionAsync(bookId, sectionId) is not { IsArchived: false } section) continue;
            var own = allChapters.Where(c => c.SectionId == sectionId).ToList();
            if (own.Count > 1 || (own.Count == 1 && section.PlannedChapters <= 1)) outlined.Add((added, own[0].Id));
        }

        var candidates = new List<(ChatProposal Proposal, Chapter Chapter)>();
        foreach (var (added, chapterId) in outlined.DistinctBy(x => x.ChapterId))
        {
            var proseTarget = BookContentService.ProseTarget(chapterId);
            if (open.Any(o => o.Target == proseTarget || o.DependsOnProposalId == added.Id)) continue;
            if (allChapters.FirstOrDefault(c => c.Id == chapterId) is not { } chapter) continue;
            candidates.Add((added, chapter));
        }

        // Several chapters of one section outlined at once (a breakdown): one card to write the section.
        var sectionCards = candidates.Where(x => x.Chapter.Content.Trim().Length == 0 && x.Chapter.SectionId is not null)
            .GroupBy(x => x.Chapter.SectionId!.Value)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();
        foreach (var sectionId in sectionCards)
        {
            if (OpenForSection(sectionId) || await repo.GetSectionAsync(bookId, sectionId) is not { IsArchived: false } section) continue;
            actions.Add(Raw(BookChatActions.WriteSection, Texts.T("chat.writeSectionLabel", new { n = section.Number, title = section.Title }), section: section.Number));
            lines.Add(Texts.T("chat.writeSectionLine", new { n = section.Number, title = section.Title }));
        }

        foreach (var (added, chapter) in candidates)
        {
            var name = chapter.Title.Trim().Length > 0 ? Texts.T("chat.chapterName", new { n = chapter.Number, title = chapter.Title }) : Texts.T("chat.chapterNameShort", new { n = chapter.Number });
            if (chapter.Content.Trim().Length == 0)
            {
                if (chapter.SectionId is int sid && sectionCards.Contains(sid)) continue;
                actions.Add(Raw(BookChatActions.WriteChapter, Texts.T("chat.writeLabel", new { name }), chapter: chapter.Number));
                lines.Add(Texts.T("chat.outlineReady", new { name }));
            }
            else if (added.Type is BookChatActions.UpdateChapterOutline or BookChatActions.AddDetail)
            {
                actions.Add(Raw(BookChatActions.ReviseChapter, Texts.T("chat.reviseToOutlineLabel", new { name }), chapter: chapter.Number,
                    instructions: Prompts.Current.BookChatReviseToOutline));
                lines.Add(Texts.T("chat.reviseToOutlineLine", new { name }));
            }
        }
        if (actions.Count > 0) await chat.ProposeAsync(bookId, "➡️ " + string.Join("\n\n", lines), actions);
    }

    /// <summary>
    /// The chapters this batch added to a section, or the plans it gave them, take the place of the breakdown suggested
    /// for that section: an open break_down_section card is withdrawn, so applying it later cannot replace what was agreed.
    /// </summary>
    private async Task WithdrawBreakdownsAsync(int bookId, IReadOnlyList<ChatProposal> batch, CancellationToken ct)
    {
        var planned = batch.Where(p => p.Status == ChatProposalStatus.Applied
                                       && p.Type is (BookChatActions.AddChapter or BookChatActions.UpdateChapterOutline))
            .Select(p => TargetIdOrZero(p, "chapter:")).Where(id => id > 0).ToHashSet();
        if (planned.Count == 0) return;
        var sections = (await repo.GetChaptersAsync(bookId)).Where(c => planned.Contains(c.Id)).Select(c => c.SectionId).OfType<int>().ToHashSet();
        var inBatch = batch.Select(p => p.Id).ToHashSet();
        var open = (await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Pending))
            .Concat(await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Failed))
            .Where(p => p.Type == BookChatActions.BreakDownSection && !inBatch.Contains(p.Id)).ToList();
        foreach (var p in open)
        {
            var sectionId = ChatActionPayload.FromJson(p.PayloadJson).SectionId
                ?? (p.DependsOnProposalId is int id && await repo.GetProposalAsync(bookId, id) is { } added ? TargetIdOrZero(added, "section:") : 0);
            if (!sections.Contains(sectionId)) continue;
            p.Status = ChatProposalStatus.Superseded;
            p.ResultNote = Texts.T("chat.breakdownWithdrawn");
            await repo.UpdateProposalAsync(p);
            await notifier.NotifyBookChatAsync(bookId, p.MessageId, ct);
        }
    }

    private static int TargetIdOrZero(ChatProposal p, string prefix) =>
        p.Target is { } t && t.StartsWith(prefix) && int.TryParse(t[prefix.Length..], out var id) ? id : 0;

    /// <summary>Alternatives are exclusive: applying option A of a reply rejects its option B.</summary>
    private async Task RejectOtherOptionsAsync(int bookId, IReadOnlyList<ChatProposal> applying)
    {
        foreach (var group in applying.Where(p => p.OptionGroup is not null).GroupBy(p => p.MessageId))
        {
            var chosen = group.Select(p => p.OptionGroup).ToHashSet();
            foreach (var other in await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Pending))
                if (other.MessageId == group.Key && other.OptionGroup is not null && !chosen.Contains(other.OptionGroup))
                {
                    other.Status = ChatProposalStatus.Rejected;
                    other.ResultNote = Texts.T("chat.otherAlternative");
                    await repo.UpdateProposalAsync(other);
                }
        }
    }

    /// <summary>Applies one proposal and records the result. Returns the chapter whose prose it changed, if any.</summary>
    private async Task<int?> ApplyOneAsync(int bookId, ChatProposal p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (p.DependsOnProposalId is int dependency
            && await repo.GetProposalAsync(bookId, dependency) is not { Status: ChatProposalStatus.Applied })
        {
            await FinishAsync(bookId, p, ChatProposalStatus.Failed, Texts.T("chat.needsDependency"));
            return null;
        }

        p.Status = ChatProposalStatus.Applying;
        await repo.UpdateProposalAsync(p);
        await notifier.NotifyBookChatAsync(bookId, p.MessageId, ct);
        try
        {
            var (change, chapterId) = await RunAsync(bookId, p, ct);
            p.BeforeJson = change.Before;
            p.AfterJson = change.After;
            p.AppliedAt = DateTime.UtcNow;
            await FinishAsync(bookId, p, ChatProposalStatus.Applied, change.Note);
            return chapterId;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await FinishAsync(bookId, p, ChatProposalStatus.Failed, Texts.T("chat.stopped"));
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Book {BookId}] Applying proposal {ProposalId} ({Type}) failed.", bookId, p.Id, p.Type);
            // A failed save stays queued in the context — drop it, or recording the failure would fail too.
            repo.DiscardPendingChanges();
            await FinishAsync(bookId, p, ChatProposalStatus.Failed, ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Applies several patches of one chapter as a single edit: one chapter version, recorded on every patch that
    /// applied (same versions and time, so undoing one undoes them all). A patch that no longer locates, or overlaps
    /// another, fails on its own. Returns the chapter when its prose changed.
    /// </summary>
    private async Task<int?> ApplyPatchGroupAsync(int bookId, List<ChatProposal> group, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var chapterId = ChatActionPayload.FromJson(group[0].PayloadJson).ChapterId!.Value;
        foreach (var p in group)
        {
            p.Status = ChatProposalStatus.Applying;
            await repo.UpdateProposalAsync(p);
        }
        await notifier.NotifyBookChatAsync(bookId, group[0].MessageId, ct);

        var issues = group.Select(p =>
        {
            var a = ChatActionPayload.FromJson(p.PayloadJson);
            return new CheckerIssue("continuity", p.Label, "", a.OriginalText ?? "", a.ReplacementText ?? "");
        }).ToList();
        try
        {
            EditorAgent.PatchOutcome outcome = null!;
            var change = await ChangeProseAsync(bookId, group[0], chapterId, async () =>
            {
                outcome = await editor.PatchAsync(bookId, chapterId, issues, AgentCreatedBy.BookChat, ct);
                if (outcome.Applied.Count == 0)
                    throw new InvalidOperationException(
                        Texts.T("chat.noTextsToReplace", new { reason = outcome.Skipped.FirstOrDefault().Reason ?? Texts.T("agents.editor.notFoundShort") }));
            }, "Edited");

            var (beforeVersion, afterVersion) = (group[0].BeforeVersionId, group[0].AfterVersionId);
            var appliedAt = DateTime.UtcNow;
            var others = outcome.Applied.Count - 1;
            for (var i = 0; i < group.Count; i++)
            {
                var p = group[i];
                if (outcome.Applied.Any(a => ReferenceEquals(a, issues[i])))
                {
                    p.Target = BookContentService.ProseTarget(chapterId);
                    p.BeforeVersionId = beforeVersion;
                    p.AfterVersionId = afterVersion;
                    p.BeforeJson = change.Before;
                    p.AfterJson = change.After;
                    p.AppliedAt = appliedAt;
                    await FinishAsync(bookId, p, ChatProposalStatus.Applied,
                        others > 0 ? Texts.T("chat.oneEdit", new { note = change.Note, count = others }) : change.Note);
                }
                else
                {
                    var reason = outcome.Skipped.FirstOrDefault(s => ReferenceEquals(s.Issue, issues[i])).Reason ?? Texts.T("agents.editor.notFoundShort");
                    p.BeforeVersionId = p.AfterVersionId = null;
                    await FinishAsync(bookId, p, ChatProposalStatus.Failed, Texts.T("chat.notApplied", new { reason }));
                }
            }
            return chapterId;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            foreach (var p in group) await FinishAsync(bookId, p, ChatProposalStatus.Failed, Texts.T("chat.stopped"));
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Book {BookId}] Applying {Count} patches to chapter {ChapterId} failed.", bookId, group.Count, chapterId);
            repo.DiscardPendingChanges();
            foreach (var p in group)
            {
                p.BeforeVersionId = p.AfterVersionId = null;
                await FinishAsync(bookId, p, ChatProposalStatus.Failed, ex.Message);
            }
            return null;
        }
    }

    private async Task FinishAsync(int bookId, ChatProposal p, ChatProposalStatus status, string note)
    {
        // Reloaded after a discarded save: the instance in hand may no longer be the tracked one.
        var tracked = await repo.GetProposalAsync(bookId, p.Id) ?? p;
        if (!ReferenceEquals(tracked, p))
        {
            tracked.BeforeJson = p.BeforeJson; tracked.AfterJson = p.AfterJson; tracked.AppliedAt = p.AppliedAt;
            tracked.BeforeVersionId = p.BeforeVersionId; tracked.AfterVersionId = p.AfterVersionId; tracked.Target = p.Target;
            tracked.PayloadJson = p.PayloadJson;
            p = tracked;
        }
        p.Status = status;
        p.ResultNote = note;
        await repo.UpdateProposalAsync(p);
        await notifier.NotifyBookChatAsync(bookId, p.MessageId, CancellationToken.None);
    }

    private async Task<(ContentChange Change, int? ProseChapterId)> RunAsync(int bookId, ChatProposal p, CancellationToken ct)
    {
        var a = ChatActionPayload.FromJson(p.PayloadJson);
        switch (a.Type)
        {
            case BookChatActions.UpdatePremise:
                return (await content.UpdatePremiseAsync(bookId, a.Text ?? ""), null);
            case BookChatActions.UpdateStoryBible:
                return (await content.UpdateStoryBibleAsync(bookId, a.Changes), null);
            case BookChatActions.UpsertCharacter:
                return (await content.UpsertCharacterAsync(bookId, a.Name!, a.Changes), null);
            case BookChatActions.ArchiveCharacter:
                return (await content.ArchiveCharacterAsync(bookId, a.Name!), null);
            case BookChatActions.UpsertPlotThread:
                return (await content.UpsertPlotThreadAsync(bookId, a.Name!, a.Changes), null);
            case BookChatActions.ArchivePlotThread:
                return (await content.ArchivePlotThreadAsync(bookId, a.Name!), null);
            case BookChatActions.UpsertLocation:
                return (await content.UpsertLocationAsync(bookId, a.Name!, a.Changes), null);
            case BookChatActions.ArchiveLocation:
                return (await content.ArchiveLocationAsync(bookId, a.Name!), null);
            case BookChatActions.AddChange:
            {
                var change = await content.AddStoryChangeAsync(bookId,
                    a.Changes.GetValueOrDefault(BookChatActions.ChangeKindField) == BookChatActions.ChangeKindLocation,
                    a.Name!, a.ChapterId!.Value, a.Text ?? "");
                p.Target = BookContentService.ChangeIdTarget(change.StoryChangeId!.Value);
                return (change, null);
            }
            case BookChatActions.ArchiveChange:
                return (await content.ArchiveStoryChangeAsync(bookId, TargetId(p, "change:")), null);
            case BookChatActions.AddChapter:
            {
                // A chapter of a section added by the same reply: that section, found through the proposal it depends on.
                int? addedSectionId = a.SectionId is null && a.SectionNumber is not null && p.DependsOnProposalId is not null
                    ? await AddedSectionIdAsync(bookId, p)
                    : a.SectionId;
                var change = addedSectionId is int sectionId
                    ? await content.AddChapterAsync(bookId, a.Changes, sectionId)
                    : a.AtStart || a.AfterChapterId is not null
                        ? await content.InsertChapterAsync(bookId, a.AtStart ? null : a.AfterChapterId, a.Changes)
                        : await content.AddChapterAsync(bookId, a.Changes);
                p.Target = BookContentService.ChapterTarget(change.ChapterId!.Value);
                return (change, null);
            }
            case BookChatActions.AddSection:
            {
                var change = await content.AddSectionAsync(bookId, a.AtStart ? null : a.AfterSectionId, a.AtStart, a.Changes);
                p.Target = BookContentService.SectionTarget(change.SectionId!.Value);
                return (change, null);
            }
            case BookChatActions.UpdateSectionPlan:
                return (await content.UpdateSectionPlanAsync(bookId, a.SectionId!.Value,
                    KeepMarks(a.Changes, (await repo.GetSectionAsync(bookId, a.SectionId!.Value))?.MustInclude)), null);
            case BookChatActions.MoveSection:
            {
                var sections = (await repo.GetSectionsAsync(bookId)).ToList();
                var index = sections.FindIndex(s => s.Id == a.SectionId);
                if (index < 0) throw new InvalidOperationException(Texts.T("chat.sectionGone"));
                await EnsureNothingWrittenAsync(bookId, sections[index], "chat.sectionWrittenMoved");
                // Where it was, for undo.
                var previous = index > 0 ? sections[index - 1] : null;
                p.PayloadJson = (a with { UndoAfterSectionId = previous?.Id, UndoAtStart = previous is null }).ToJson();
                return (await content.MoveSectionAsync(bookId, a.SectionId!.Value, a.AtStart ? null : a.AfterSectionId), null);
            }
            case BookChatActions.ArchiveSection:
            {
                var section = await repo.GetSectionAsync(bookId, a.SectionId!.Value)
                    ?? throw new InvalidOperationException(Texts.T("chat.sectionGone"));
                await EnsureNothingWrittenAsync(bookId, section, "chat.sectionWrittenRemoved");
                return (await content.ArchiveSectionAsync(bookId, section.Id), null);
            }
            case BookChatActions.MoveChapter:
            {
                var chapters = (await repo.GetChaptersAsync(bookId)).ToList();
                var index = chapters.FindIndex(c => c.Id == a.ChapterId);
                if (index < 0) throw new InvalidOperationException(Texts.T("chat.chapterGone"));
                if (chapters[index].Content.Trim().Length > 0)
                    throw new InvalidOperationException(Texts.T("chat.chapterWrittenNoMove", new { n = chapters[index].Number }));
                // Where it was, for undo.
                var previous = index > 0 ? chapters[index - 1] : null;
                p.PayloadJson = (a with { UndoAfterChapterId = previous?.Id, UndoAtStart = previous is null }).ToJson();
                return (await content.MoveChapterAsync(bookId, a.ChapterId!.Value, a.AtStart ? null : a.AfterChapterId), null);
            }
            case BookChatActions.UpdateChapterOutline when a.ChapterId is null:
            {
                // The first chapter listed for a section added by the same reply: the section's own chapter.
                var chapterId = await FirstChapterOfAddedSectionAsync(bookId, p);
                p.PayloadJson = (a with { ChapterId = chapterId }).ToJson();
                p.Target = BookContentService.ChapterTarget(chapterId);
                // Only the chapter: the section keeps the plan it was added with.
                return (await content.UpdateChapterOutlineAsync(bookId, chapterId, a.Changes), null);
            }
            case BookChatActions.UpdateChapterOutline:
                return (await content.UpdateChapterOutlineAsync(bookId, a.ChapterId!.Value,
                    KeepMarks(a.Changes, (await repo.GetChapterAsync(bookId, a.ChapterId!.Value))?.MustInclude)), null);
            case BookChatActions.AddDetail:
            {
                int? chapterId = a.SectionId is not null ? null : a.ChapterId ?? await AddedChapterIdAsync(bookId, p);
                var change = chapterId is int id
                    ? await content.AddDetailAsync(bookId, id, a.Text ?? "")
                    : await content.AddSectionDetailAsync(bookId, a.SectionId!.Value, a.Text ?? "");
                // What was really added (the rest was there already): the undo takes out only that.
                p.PayloadJson = (a with { ChapterId = chapterId, Text = change.After }).ToJson();
                // Of its own from now on: one detail's undo never waits for another's.
                p.Target = $"{BookContentService.DetailTarget}:{p.Id}";
                return (change, null);
            }
            case BookChatActions.ArchiveChapter:
                return (await content.ArchiveLastChapterAsync(bookId, a.ChapterId!.Value), null);
            case BookChatActions.AddNote:
            {
                var change = await content.AddNoteAsync(bookId, a.Text ?? "", NoteScope.From(a.Changes));
                p.Target = $"{BookContentService.NoteTarget}:{change.ClarificationId}";
                return (change, null);
            }
            case BookChatActions.UpdateNote:
            {
                var noteId = TargetId(p, "note:");
                if (NoteScope.From(a.Changes) is { } scope)
                {
                    // The scope it replaces, for the undo.
                    var undo = (await content.NoteScopeAsync(bookId, noteId)).ToChanges(NoteScope.UndoPrefix);
                    p.PayloadJson = (a with { Changes = new Dictionary<string, string>(a.Changes.Concat(undo)) }).ToJson();
                    return (await content.UpdateNoteAsync(bookId, noteId, a.Text, scope), null);
                }
                return (await content.UpdateNoteAsync(bookId, noteId, a.Text ?? ""), null);
            }
            case BookChatActions.ArchiveNote:
                return (await content.ArchiveNoteAsync(bookId, TargetId(p, "note:")), null);
            case BookChatActions.SetPartRequests:
                return (await content.SetPartRequestsAsync(bookId, a.Text == "on"), null);
            case BookChatActions.WriteChapter:
            {
                var chapterId = a.ChapterId ?? await AddedChapterIdAsync(bookId, p);
                await summarizer.CatchUpBeforeAsync(bookId, chapterId, ct);
                p.Target = BookContentService.ProseTarget(chapterId);
                return (await ChangeProseAsync(bookId, p, chapterId, async () =>
                {
                    await state.ReportStepAsync(notifier, bookId, AgentRole.Writer, chapterId);
                    await writer.WriteAsync(bookId, chapterId, ct, a.Instructions);
                }, "Wrote"), chapterId);
            }
            case BookChatActions.ReviseChapter:
                return (await ChangeProseAsync(bookId, p, a.ChapterId!.Value, async () =>
                {
                    await state.ReportStepAsync(notifier, bookId, AgentRole.Editor, a.ChapterId);
                    await editor.RewriteAsync(bookId, a.ChapterId!.Value, [], a.Instructions, finalizeStatus: true, ct);
                }, "Revised"), a.ChapterId);
            case BookChatActions.PatchChapter:
                return (await ChangeProseAsync(bookId, p, a.ChapterId!.Value, async () =>
                {
                    var outcome = await editor.PatchAsync(bookId, a.ChapterId!.Value,
                        [new CheckerIssue("continuity", p.Label, "", a.OriginalText ?? "", a.ReplacementText ?? "")],
                        AgentCreatedBy.BookChat, ct);
                    if (outcome.Applied.Count == 0)
                        throw new InvalidOperationException(
                            Texts.T("chat.textGone", new { reason = outcome.Skipped.FirstOrDefault().Reason ?? Texts.T("agents.editor.notFoundShort") }));
                }, "Edited"), a.ChapterId);
            case BookChatActions.CheckOutline:
                return (await CheckOutlineStepAsync(bookId, a.ChapterId ?? await AddedChapterIdAsync(bookId, p), ct), null);
            case BookChatActions.CheckChapter:
            case BookChatActions.SummarizeChapter:
                return (await ChapterStepAsync(bookId, a.ChapterId!.Value, a.Type == BookChatActions.CheckChapter, ct), null);
            case BookChatActions.BreakDownSection:
                return (await BreakDownStepAsync(bookId, a.SectionId ?? await AddedSectionIdAsync(bookId, p),
                    BookContentRender.Number(a.Changes.GetValueOrDefault(BookContentRender.PlannedChaptersField)), ct), null);
            default:   // write_section is expanded by the batch, never run on its own
                throw new InvalidOperationException(Texts.T("chat.unknownAction", new { type = a.Type }));
        }
    }

    /// <summary>Refuses to move or remove a section once one of its chapters holds prose: written chapters never move.</summary>
    private async Task EnsureNothingWrittenAsync(int bookId, Section section, string messageKey)
    {
        if ((await repo.GetChaptersAsync(bookId)).FirstOrDefault(c => c.SectionId == section.Id && c.Content.Trim().Length > 0) is { } written)
            throw new InvalidOperationException(
                Texts.T(messageKey, new { n = written.Number, section = section.Number }));
    }

    /// <summary>
    /// The chapter a write or outline check needs, added by the proposal it depends on: an added chapter, or the one
    /// chapter of an added section.
    /// </summary>
    private async Task<int> AddedChapterIdAsync(int bookId, ChatProposal p)
    {
        var added = p.DependsOnProposalId is int id ? await repo.GetProposalAsync(bookId, id) : null;
        if (added?.Target is { } t && t.StartsWith("chapter:") && int.TryParse(t[8..], out var chapterId)) return chapterId;
        if (added is not null && TargetIdOrZero(added, "section:") is var sectionId and > 0
            && (await repo.GetChaptersAsync(bookId)).FirstOrDefault(c => c.SectionId == sectionId) is { } first)
            return first.Id;
        throw new InvalidOperationException(Texts.T("chat.chapterNotAdded"));
    }

    /// <summary>
    /// The first chapter of the section added by the proposal <paramref name="p"/> depends on: the add_section itself, or
    /// an add_chapter into that section.
    /// </summary>
    private async Task<int> FirstChapterOfAddedSectionAsync(int bookId, ChatProposal p)
    {
        var added = p.DependsOnProposalId is int id ? await repo.GetProposalAsync(bookId, id) : null;
        var chapters = (await repo.GetChaptersAsync(bookId)).ToList();
        var sectionId = added is null ? 0
            : TargetIdOrZero(added, "section:") is var s and > 0 ? s
            : chapters.FirstOrDefault(c => c.Id == TargetIdOrZero(added, "chapter:"))?.SectionId ?? 0;
        return chapters.FirstOrDefault(c => sectionId > 0 && c.SectionId == sectionId && !c.IsArchived)?.Id
            ?? throw new InvalidOperationException(Texts.T("chat.sectionNotAdded"));
    }

    /// <summary>The changes with the planner's details still marked as the planner's (<see cref="ChapterBrief.KeepMarks"/>).</summary>
    private static Dictionary<string, string> KeepMarks(Dictionary<string, string> changes, string? before) =>
        changes.TryGetValue(BookContentRender.MustIncludeField, out var list)
            ? new(changes) { [BookContentRender.MustIncludeField] = ChapterBrief.KeepMarks(list, before) }
            : changes;

    /// <summary>The section a breakdown needs, added by the proposal it depends on.</summary>
    private async Task<int> AddedSectionIdAsync(int bookId, ChatProposal p)
    {
        var added = p.DependsOnProposalId is int id ? await repo.GetProposalAsync(bookId, id) : null;
        return added is not null && TargetIdOrZero(added, "section:") is var sectionId and > 0
            ? sectionId
            : throw new InvalidOperationException(Texts.T("chat.sectionNotAdded"));
    }

    /// <summary>Runs a prose change, recording the versions before and after so it can be undone.</summary>
    private async Task<ContentChange> ChangeProseAsync(int bookId, ChatProposal p, int chapterId, Func<Task> change, string verb)
    {
        var before = await repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
        AgentBase.EnsureNotArchived(before);
        var beforeContent = before.Content;
        p.BeforeVersionId = await content.ActiveVersionIdAsync(bookId, chapterId);
        await change();
        p.AfterVersionId = await content.ActiveVersionIdAsync(bookId, chapterId);
        var after = await repo.GetChapterAsync(bookId, chapterId) ?? before;
        if (after.Status != ChapterStatus.Done)
        {
            after.Status = ChapterStatus.Done;
            await repo.UpdateChapterAsync(after);
            await notifier.NotifyChapterUpdatedAsync(bookId, chapterId);
        }
        return new ContentChange(Texts.T($"chat.prose.{verb}", new { n = after.Number, count = WordCount(after.Content) }), beforeContent, after.Content, chapterId);
    }

    private static int WordCount(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>What this batch's revisions of the chapter were asked to fix: the check after them looks whether they did. Null without one.</summary>
    internal static string? RevisionGoals(IEnumerable<ChatProposal> prose, int chapterId)
    {
        var goals = prose.Where(p => p.Type == BookChatActions.ReviseChapter && p.Status == ChatProposalStatus.Applied)
            .Select(p => ChatActionPayload.FromJson(p.PayloadJson))
            .Where(a => a.ChapterId == chapterId && !string.IsNullOrWhiteSpace(a.Instructions))
            .Select(a => a.Instructions!.Trim()).ToList();
        return goals.Count == 0 ? null : string.Join("\n\n", goals);
    }

    /// <summary>
    /// After a chapter's prose changed: check it (written or revised chapters only), summarize it, and post what was
    /// found as proposals — patches and a revision for the checker's issues, and the characters and plot-thread
    /// changes the chapter introduced. The summary waits while fixes to the prose are open (the check's own, or ones
    /// left from before): they would change the prose it is written from, so it is written once they are settled
    /// (<see cref="SummarizeSettledAsync"/>). Each step that fails is reported and skipped — a failed summary with a
    /// summarize_chapter card to run it again; the prose is already saved.
    /// </summary>
    private async Task FollowUpAsync(int bookId, int chapterId, bool check, CancellationToken ct, string? alsoCheck = null)
    {
        var chapter = await repo.GetChapterAsync(bookId, chapterId);
        if (chapter is null || chapter.IsArchived || chapter.Content.Length == 0) return;
        var lines = new List<string>();
        var actions = new List<RawChatAction>();

        if (check)
        {
            try { lines.Add(await CheckIntoAsync(bookId, chapter, actions, ct, alsoCheck)); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "[Book {BookId}] Checking chapter {ChapterId} failed.", bookId, chapterId);
                lines.Add(Texts.T("chat.checkFailed", new { detail = ex.Message }));
            }
        }

        if (actions.Count > 0 || await HasOpenProseFixesAsync(bookId, chapterId))
            lines.Add(Texts.T("chat.summaryAfterFixes"));
        else
            await TrySummarizeIntoAsync(bookId, chapter, actions, lines, ct);

        var header = $"✍️ Chapter {chapter.Number} \"{chapter.Title}\" is {(check ? "written" : "updated")} ({WordCount(chapter.Content)} words).";
        if (actions.Count > 0) lines.Add(Texts.T("chat.followUps"));
        if (actions.Count > 0 && (await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Queued)).FirstOrDefault() is { } next)
            lines.Add(Texts.T("chat.next", new { label = next.Label }));
        await chat.ProposeAsync(bookId, string.Join("\n\n", lines.Prepend(header)), actions);

        if (check && (await repo.GetByIdAsync(bookId))?.IllustrationsEnabled == true)
        {
            await state.ReportStepAsync(notifier, bookId, AgentRole.IllustrationPlanner, chapterId);
            var fresh = await repo.GetChapterAsync(bookId, chapterId);
            if (fresh is not null) await illustrationPlanner.PlanChapterOrNoteAsync(bookId, fresh, ct);
        }
    }

    /// <summary>Rewrites the chapter's summary and adds proposals for the new characters and plot-thread changes it found.</summary>
    private async Task SummarizeIntoAsync(int bookId, Chapter chapter, List<RawChatAction> actions, CancellationToken ct)
    {
        await state.ReportStepAsync(notifier, bookId, AgentRole.ChapterSummarizer, chapter.Id);
        if (await summarizer.SummarizeAsync(bookId, chapter.Id, ct) is not { } summary) return;
        // Characters' and threads' chapter-number fields count sections.
        var section = chapter.SectionId is int sid ? await repo.GetSectionAsync(bookId, sid) : null;
        var sectionNumber = (section?.Number ?? chapter.Number).ToString();
        foreach (var c in summary.NewCharacters)
            actions.Add(Raw(BookChatActions.UpsertCharacter, Texts.T("chat.addCharacter", new { name = c.Name, n = chapter.Number }), name: c.Name,
                changes: [new("role", c.Role.ToString()), new("notes", c.Description), new("firstAppearanceChapterNumber", sectionNumber)]));
        var statuses = (await repo.GetPlotThreadsAsync(bookId))
            .ToDictionary(t => t.Name, t => t.Status, StringComparer.OrdinalIgnoreCase);
        // A "change" to the status the thread already has is no change.
        foreach (var t in summary.ThreadChanges.Where(t => statuses.GetValueOrDefault(t.Name) != t.Status))
        {
            List<KeyValuePair<string, string>> changes = [new("status", t.Status.ToString())];
            if (t.Status == PlotThreadStatus.Resolved) changes.Add(new("resolvedChapterNumber", sectionNumber));
            actions.Add(Raw(BookChatActions.UpsertPlotThread, $"Mark {t.Name} {t.Status.ToString().ToLowerInvariant()}: {t.Note}",
                name: t.Name, changes: changes));
        }
        // Changes an earlier version of this chapter recorded that the prose no longer shows: offered for removal,
        // before the new ones, so a rewrite does not leave the book holding both.
        foreach (var d in summary.DroppedChanges)
            actions.Add(Raw(BookChatActions.ArchiveChange, Texts.T("actions.archiveChange", new { n = d.Number, name = d.Subject }),
                name: $"T{d.Number}"));
        // Lasting changes to characters and places: from this chapter on, the card is no longer the whole story.
        foreach (var c in summary.StateChanges)
            actions.Add(Raw(BookChatActions.AddChange, Texts.T("actions.addChange", new { name = c.Name, n = chapter.Number }),
                chapter: chapter.Number, name: c.Name, instructions: c.Change));
        // Details planted for later that no thread covers: offered as Foreshadowing threads, introduced in this section.
        foreach (var s in summary.Setups)
            actions.Add(Raw(BookChatActions.UpsertPlotThread, Texts.T("chat.addSetup", new { name = s.Name, n = chapter.Number }), name: s.Name,
                changes: [new("type", PlotThreadType.Foreshadowing.ToString()), new("description", s.Description),
                          new("introducedChapterNumber", sectionNumber)]));
    }

    /// <summary>
    /// <see cref="SummarizeIntoAsync"/> as a follow-up: a failure is reported in <paramref name="lines"/> with a
    /// summarize_chapter card in <paramref name="actions"/>, so the author can run it again.
    /// </summary>
    private async Task TrySummarizeIntoAsync(int bookId, Chapter chapter, List<RawChatAction> actions, List<string> lines, CancellationToken ct)
    {
        try { await SummarizeIntoAsync(bookId, chapter, actions, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Book {BookId}] Summarizing chapter {ChapterId} failed.", bookId, chapter.Id);
            repo.DiscardPendingChanges();
            lines.Add(Texts.T("chat.summaryFailed", new { detail = ex.Message }));
            actions.Add(Raw(BookChatActions.SummarizeChapter, Texts.T("chat.summarizeLabel", new { n = chapter.Number }), chapter: chapter.Number));
        }
    }

    /// <summary>Of <paramref name="chapterIds"/>, the chapters whose summary was written from their active version.</summary>
    private async Task<HashSet<int>> CurrentSummariesAsync(int bookId, IEnumerable<int> chapterIds)
    {
        var ids = chapterIds.ToHashSet();
        var active = await repo.GetActiveChapterVersionIdsAsync(bookId);
        return (await repo.GetChaptersAsync(bookId))
            .Where(c => ids.Contains(c.Id) && ChapterSummarizer.IsSummaryCurrent(c, active))
            .Select(c => c.Id)
            .ToHashSet();
    }

    /// <summary>Open (pending or queued) patches and revisions of the chapter: applying one would change its prose again.</summary>
    private async Task<bool> HasOpenProseFixesAsync(int bookId, int chapterId)
    {
        var open = (await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Pending))
            .Concat(await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Queued));
        return open.Any(p => p.Type is BookChatActions.PatchChapter or BookChatActions.ReviseChapter
                             && ChatActionPayload.FromJson(p.PayloadJson).ChapterId == chapterId);
    }

    /// <summary>
    /// Writes the summaries a follow-up held back while fixes were open (<see cref="FollowUpAsync"/>), once those fixes
    /// are settled — the author rejected the rest rather than applying them. Only chapters whose prose the book chat
    /// changed and whose summary is missing or was written from another version; what each summary found is posted as
    /// proposals. Returns how many chapters were summarized (or tried).
    /// </summary>
    public async Task<int> SummarizeSettledAsync(int bookId, CancellationToken ct)
    {
        var done = 0;
        foreach (var chapter in await SettledStaleChaptersAsync(bookId))
        {
            ct.ThrowIfCancellationRequested();
            var actions = new List<RawChatAction>();
            var lines = new List<string>();
            await TrySummarizeIntoAsync(bookId, chapter, actions, lines, ct);
            var name = Texts.T("chat.chapterQuoted", new { n = chapter.Number, title = chapter.Title });
            if (lines.Count == 0) lines.Add(Texts.T("chat.summarizedSettled", new { name }));
            if (actions.Count > 0 && actions.Any(a => a.Type != BookChatActions.SummarizeChapter)) lines.Add(Texts.T("chat.followUps"));
            await chat.ProposeAsync(bookId, string.Join("\n\n", lines), actions);
            done++;
        }
        return done;
    }

    /// <summary>
    /// The chapters <see cref="SummarizeSettledAsync"/> would summarize now: changed by an applied write, revision or
    /// patch of the book chat, with a stale summary and no open fix, and no failed-summary card waiting for the author.
    /// </summary>
    public async Task<IReadOnlyList<Chapter>> SettledStaleChaptersAsync(int bookId)
    {
        var applied = await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Applied);
        var changed = applied.Where(p => BookChatActions.ProseActions.Contains(p.Type))
            .Select(p => TargetIdOrZero(p, "prose:"))
            .Where(id => id > 0)
            .ToHashSet();
        if (changed.Count == 0) return [];
        // A failed fix does not hold the summary back (it rarely applies later); a failed summary card waits for the author.
        var open = (await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Pending))
            .Concat(await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Queued))
            .Where(p => p.Type is BookChatActions.PatchChapter or BookChatActions.ReviseChapter or BookChatActions.SummarizeChapter)
            .Concat((await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Failed))
                .Where(p => p.Type == BookChatActions.SummarizeChapter))
            .Select(p => ChatActionPayload.FromJson(p.PayloadJson).ChapterId)
            .OfType<int>()
            .ToHashSet();
        var active = await repo.GetActiveChapterVersionIdsAsync(bookId);
        return (await repo.GetChaptersAsync(bookId))
            .Where(c => changed.Contains(c.Id) && !open.Contains(c.Id) && c.Content.Trim().Length > 0
                        && !ChapterSummarizer.IsSummaryCurrent(c, active))
            .ToList();
    }

    /// <summary>Runs the continuity check on the chapter and adds patches and a revision for what it found. Returns the result line.</summary>
    private async Task<string> CheckIntoAsync(int bookId, Chapter chapter, List<RawChatAction> actions, CancellationToken ct, string? alsoCheck = null)
    {
        await state.ReportStepAsync(notifier, bookId, AgentRole.ContinuityChecker, chapter.Id);
        var result = await checker.CheckAsync(bookId, chapter.Id, ct, alsoCheck);
        var found = result.HasIssues ? EditorAgent.SelectPatches(result) : [];
        var rewrites = result.HasIssues ? EditorAgent.SelectRewrites(result) : [];
        // A patch whose text is not in the chapter as quoted would be dropped when its card is made: it goes to the
        // revision instead, as an instruction, so every issue the check found reaches the author.
        // Blocking fixes first; minor ones are marked so the author can skip them.
        var patches = found.Where(i => EditorAgent.FindPatchLocation(chapter.Content, i).Offset >= 0).OrderBy(i => i.IsMinor).ToArray();
        rewrites.AddRange(found.Except(patches).Select(i => i with
        {
            Type = "rewrite",
            Problem = i.Problem ?? i.Description,
            SuggestedRewrite = i.SuggestedRewrite ?? Prompts.Current.UnlocatedPatch(i.OriginalText, i.ReplacementText),
        }));
        foreach (var issue in patches)
            actions.Add(Raw(BookChatActions.PatchChapter, PatchLabel(issue), chapter: chapter.Number,
                originalText: issue.OriginalText, replacementText: issue.ReplacementText));
        if (rewrites.Count > 0)
            actions.Add(Raw(BookChatActions.ReviseChapter, Texts.T("chat.reviseForIssues", new { n = chapter.Number, count = rewrites.Count }),
                chapter: chapter.Number, instructions: Prompts.Current.RewriteInstructions(rewrites, null)));
        return patches.Length + rewrites.Count == 0
            ? Texts.T("chat.checkNoIssues")
            : Texts.T("chat.checkFound", new { count = patches.Length + rewrites.Count, summary = result.Summary });
    }

    /// <summary>
    /// A fix's caption: the checker's short description, cut to its first sentence and a few words when it ran long (the
    /// patch itself shows the change).
    /// </summary>
    internal static string PatchLabel(CheckerIssue issue)
    {
        var text = issue.Description.Trim();
        var end = new[] { text.IndexOf(". ", StringComparison.Ordinal), text.IndexOf(';'), text.IndexOf('\n') }
            .Where(i => i > 0).DefaultIfEmpty(-1).Min();
        if (end > 0) text = text[..end].Trim();
        text = text.TrimEnd('.');
        const int max = 80;
        if (text.Length > max) text = text[..(text.LastIndexOf(' ', max) is var space and > 20 ? space : max)].TrimEnd(',', ' ', '—', '-') + "…";
        if (text.Length == 0) text = issue.Type;
        return issue.IsMinor ? Texts.T("chat.minorFix", new { label = text }) : text;
    }

    /// <summary>
    /// The check_chapter / summarize_chapter step: re-runs the continuity check or the summary of a written chapter
    /// on request and posts what it found as proposals. Failures propagate, so the step shows as Failed and can be
    /// run again.
    /// </summary>
    private async Task<ContentChange> ChapterStepAsync(int bookId, int chapterId, bool check, CancellationToken ct)
    {
        var chapter = AgentBase.EnsureNotArchived(await repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));
        if (chapter.Content.Trim().Length == 0) throw new InvalidOperationException(Texts.T("chat.notWritten", new { n = chapter.Number }));
        // The checker reviews finished chapters only; any other status would turn it into a whole-book review.
        if (check && chapter.Status is not (ChapterStatus.Done or ChapterStatus.Review))
            throw new InvalidOperationException(Texts.T("chat.notFinished", new { n = chapter.Number, status = chapter.Status }));

        var actions = new List<RawChatAction>();
        var name = Texts.T("chat.chapterQuoted", new { n = chapter.Number, title = chapter.Title });
        string text, note;
        if (check)
        {
            var line = await CheckIntoAsync(bookId, chapter, actions, ct);
            text = Texts.T("chat.checkOf", new { name, line });
            note = actions.Count == 0 ? Texts.T("chat.noIssues") : Texts.T("chat.foundFixes", new { count = actions.Count });
        }
        else
        {
            await SummarizeIntoAsync(bookId, chapter, actions, ct);
            text = Texts.T("chat.summarizedAgain", new { name }) + (actions.Count == 0 ? Texts.T("chat.noNewThings") : "");
            note = actions.Count == 0 ? Texts.T("chat.summaryRewritten") : Texts.T("chat.summaryRewrittenProposed", new { count = actions.Count });
        }
        if (actions.Count > 0) text += "\n\n" + Texts.T("chat.followUps");
        await chat.ProposeAsync(bookId, text, actions);
        return new ContentChange(note, "", "", chapterId);
    }

    /// <summary>
    /// The check_outline step: checks the chapter's outline against what the book has established and, when it
    /// contradicts it, proposes the corrected outline. Nothing is changed until the author applies that proposal.
    /// </summary>
    private async Task<ContentChange> CheckOutlineStepAsync(int bookId, int chapterId, CancellationToken ct)
    {
        var chapter = AgentBase.EnsureNotArchived(await repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));
        if (chapter.Outline.Trim().Length == 0) throw new InvalidOperationException(Texts.T("chat.noOutline", new { n = chapter.Number }));

        await state.ReportStepAsync(notifier, bookId, AgentRole.ContinuityChecker, chapterId);
        var result = await checker.CheckOutlineAsync(bookId, chapterId, ct);
        var name = Texts.T("chat.chapterQuoted", new { n = chapter.Number, title = chapter.Title });
        if (result.Issues is null)
        {
            await chat.ProposeAsync(bookId, Texts.T("chat.outlineConsistent", new { name }), []);
            return new ContentChange(Texts.T("chat.noIssues"), "", "", chapterId);
        }

        List<RawChatAction> actions = result.FixedOutline is { } fixedOutline
            ? [Raw(BookChatActions.UpdateChapterOutline, Texts.T("chat.fixOutlineLabel", new { n = chapter.Number }), chapter: chapter.Number,
                changes: [new("outline", fixedOutline)])]
            : [];
        var text = Texts.T("chat.outlineContradictions", new { name, issues = result.Issues }) +
                   (actions.Count > 0 ? Texts.T("chat.correctedProposed") : Texts.T("chat.noCorrection"));
        await chat.ProposeAsync(bookId, text, actions);
        return new ContentChange(actions.Count > 0 ? Texts.T("chat.foundContradictionsFix") : Texts.T("chat.foundContradictions"),
            "", "", chapterId);
    }

    /// <summary>
    /// The break_down_section step: the planner divides the section into chapters (the same LLM call as the Chapters
    /// page's Break down) and the result is posted as proposals instead of being saved — add_chapter for the new
    /// chapters at the end of the section, update_chapter_outline for the chapters it has, archive_chapter for the ones
    /// it no longer needs. For a section of one chapter, that chapter's new outline depends on the first added
    /// chapter: once the section has two chapters it keeps its own overall plan instead of following the first one.
    /// </summary>
    private async Task<ContentChange> BreakDownStepAsync(int bookId, int sectionId, int? chapterCount, CancellationToken ct)
    {
        var section = await repo.GetSectionAsync(bookId, sectionId) ?? throw new InvalidOperationException(Texts.T("chat.sectionGone"));
        if (section.IsArchived) throw new InvalidOperationException($"Section {section.Number} is archived.");
        var count = chapterCount ?? (section.PlannedChapters > 1 ? section.PlannedChapters : null);

        await state.ReportStepAsync(notifier, bookId, AgentRole.ChaptersAgent, null);
        var plan = await planner.PlanBreakdownAsync(bookId, sectionId, count, ct);
        var parts = plan.Parts;
        var current = plan.Current;
        var n = plan.Section.Number;
        var name = Texts.T("chat.sectionQuoted", new { n, title = plan.Section.Title });
        if (parts.Count < 2)
        {
            await chat.ProposeAsync(bookId,
                Texts.T("chat.breakdownTooFew", new { name, count = parts.Count }), []);
            return new ContentChange(Texts.T("chat.breakdownTooFewNote"), "", "");
        }

        static List<KeyValuePair<string, string>> Plan(Chapter part) =>
            BookContentRender.Fields(part).Where(kv => kv.Key != "number").ToList();
        var actions = new List<RawChatAction>();
        for (var i = current.Count; i < parts.Count; i++)
            actions.Add(Raw(BookChatActions.AddChapter, Texts.T("chat.addPartLabel", new { i = i + 1, count = parts.Count, n, title = parts[i].Title }),
                section: n, changes: Plan(parts[i])));
        for (var i = 0; i < current.Count && i < parts.Count; i++)
            actions.Add(Raw(BookChatActions.UpdateChapterOutline, Texts.T("chat.makeChapterLabel", new { n = current[i].Number, i = i + 1, count = parts.Count, title = parts[i].Title }),
                chapter: current[i].Number, changes: Plan(parts[i])));
        foreach (var extra in current.Skip(parts.Count))
            actions.Add(Raw(BookChatActions.ArchiveChapter, Texts.T("chat.removeExtraLabel", new { n = extra.Number, title = extra.Title }),
                chapter: extra.Number));

        var list = string.Join("\n", parts.Select((c, i) => $"{i + 1}. **{c.Title}** — {c.Outline}"));
        var message = await chat.ProposeAsync(bookId,
            Texts.T("chat.divided", new { name, count = parts.Count, list }) +
            (current.Count == 1 ? Texts.T("chat.dividedFirst") : ".") +
            (plan.Unplaced.Count > 0 ? "\n\n" + PlannerAgent.UnplacedNote(plan) : ""),
            actions, maxActions: actions.Count);

        if (current.Count == 1
            && message.Proposals.Where(p => p.Type == BookChatActions.AddChapter).MinBy(p => p.Ordinal) is { } firstAdd
            && message.Proposals.FirstOrDefault(p => p.Type == BookChatActions.UpdateChapterOutline) is { } firstOutline)
        {
            firstOutline.DependsOnProposalId = firstAdd.Id;
            await repo.UpdateProposalAsync(firstOutline);
        }
        return new ContentChange(Texts.T("chat.dividedNote", new { count = parts.Count }), "", "");
    }

    private static RawChatAction Raw(string type, string label, int? chapter = null, string? name = null,
        List<KeyValuePair<string, string>>? changes = null, string? instructions = null,
        string? originalText = null, string? replacementText = null, int? section = null) =>
        new(type, label.Length > 300 ? label[..300] + "…" : label, chapter, name, changes ?? [], instructions, originalText, replacementText,
            null, null, section);

    // ── Undo ────────────────────────────────────────────────────────────────────

    public async Task UndoAsync(int bookId, int proposalId, CancellationToken ct)
    {
        var p = await repo.GetProposalAsync(bookId, proposalId)
            ?? throw new InvalidOperationException($"Proposal {proposalId} not found.");
        if (await UndoBlockerAsync(bookId, p) is { } blocker) throw new InvalidOperationException(blocker);

        var a = ChatActionPayload.FromJson(p.PayloadJson);
        var before = p.BeforeJson ?? "";
        try
        {
            ContentChange change = a.Type switch
            {
                BookChatActions.UpdatePremise => await content.UpdatePremiseAsync(bookId, before),
                BookChatActions.UpdateStoryBible => await content.RestoreStoryBibleAsync(bookId, before),
                BookChatActions.UpsertCharacter or BookChatActions.ArchiveCharacter =>
                    await content.RestoreCharacterAsync(bookId, a.Name!, before),
                BookChatActions.UpsertPlotThread or BookChatActions.ArchivePlotThread =>
                    await content.RestorePlotThreadAsync(bookId, a.Name!, before),
                BookChatActions.UpsertLocation or BookChatActions.ArchiveLocation =>
                    await content.RestoreLocationAsync(bookId, a.Name!, before),
                BookChatActions.AddChapter => await content.ArchiveLastChapterAsync(bookId, TargetId(p, "chapter:")),
                BookChatActions.UpdateChapterOutline => await content.UpdateChapterOutlineAsync(bookId, a.ChapterId!.Value,
                    BookContentRender.Parse(before).Where(kv => kv.Key != "number").ToDictionary()),
                BookChatActions.AddDetail => a.SectionId is int detailSection
                    ? await content.RemoveSectionDetailAsync(bookId, detailSection, a.Text ?? "")
                    : await content.RemoveDetailAsync(bookId, a.ChapterId!.Value, a.Text ?? ""),
                BookChatActions.ArchiveChapter => await content.RestoreLastChapterAsync(bookId, a.ChapterId!.Value),
                BookChatActions.MoveChapter => await content.MoveChapterAsync(bookId, a.ChapterId!.Value,
                    a.UndoAtStart ? null : a.UndoAfterChapterId),
                BookChatActions.AddSection => await content.ArchiveSectionAsync(bookId, TargetId(p, "section:")),
                BookChatActions.UpdateSectionPlan => await content.UpdateSectionPlanAsync(bookId, a.SectionId!.Value,
                    BookContentRender.Parse(before).Where(kv => kv.Key != "number").ToDictionary()),
                BookChatActions.MoveSection => await content.MoveSectionAsync(bookId, a.SectionId!.Value,
                    a.UndoAtStart ? null : a.UndoAfterSectionId),
                BookChatActions.ArchiveSection => await content.RestoreSectionAsync(bookId, a.SectionId!.Value),
                BookChatActions.AddNote => await content.ArchiveNoteAsync(bookId, TargetId(p, "note:")),
                BookChatActions.AddChange => await content.ArchiveStoryChangeAsync(bookId, TargetId(p, "change:")),
                BookChatActions.ArchiveChange => await content.RestoreStoryChangeAsync(bookId, TargetId(p, "change:")),
                BookChatActions.UpdateNote => await content.UpdateNoteAsync(bookId, TargetId(p, "note:"), before,
                    NoteScope.From(a.Changes, NoteScope.UndoPrefix)),
                BookChatActions.ArchiveNote => await content.RestoreNoteAsync(bookId, TargetId(p, "note:")),
                BookChatActions.SetPartRequests => await content.SetPartRequestsAsync(bookId, before == "on"),
                _ => await content.RestoreProseAsync(bookId, TargetId(p, "prose:"), p.BeforeVersionId, ct),
            };
            p.Status = ChatProposalStatus.Undone;
            p.ResultNote = $"Undone: {change.Note}";

            // Patches applied as one edit share its versions: restoring the version before it undid them all.
            if (a.Type == BookChatActions.PatchChapter && p.AfterVersionId is int afterVersion)
                foreach (var sibling in await repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Applied))
                    if (sibling.Id != p.Id && sibling.Type == BookChatActions.PatchChapter && sibling.AfterVersionId == afterVersion)
                    {
                        sibling.Status = ChatProposalStatus.Undone;
                        sibling.ResultNote = Texts.T("chat.undo.together", new { label = p.Label });
                        await repo.UpdateProposalAsync(sibling);
                        await notifier.NotifyBookChatAsync(bookId, sibling.MessageId, ct);
                    }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Book {BookId}] Undoing proposal {ProposalId} failed.", bookId, p.Id);
            repo.DiscardPendingChanges();
            p = await repo.GetProposalAsync(bookId, proposalId) ?? p;
            p.ResultNote = Texts.T("chat.undo.failed", new { detail = ex.Message });
        }
        await repo.UpdateProposalAsync(p);
        await notifier.NotifyBookChatAsync(bookId, p.MessageId, ct);
    }

    private static int TargetId(ChatProposal p, string prefix) =>
        p.Target is { } t && t.StartsWith(prefix) && int.TryParse(t[prefix.Length..], out var id)
            ? id
            : throw new InvalidOperationException(Texts.T("chat.undo.noTarget"));
}
