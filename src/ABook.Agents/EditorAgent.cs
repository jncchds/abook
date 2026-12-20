using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

public class EditorAgent : AgentBase
{
    private static readonly System.Text.RegularExpressions.Regex _notesHeadingRegex =
        new(@"^##\s+(editorial notes?|editor'?s? notes?|feedback|changes made|notes?|revisions?)\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline);

    public EditorAgent(
        IBookRepository repo,
        ILlmProviderFactory llmFactory,
        IVectorStoreService vectorStore,
        IBookNotifier notifier,
        AgentRunStateService stateService,
        ILoggerFactory loggerFactory)
        : base(repo, llmFactory, vectorStore, notifier, stateService, loggerFactory) { }

    public async Task EditAsync(int bookId, int chapterId, CancellationToken ct = default,
        CheckerResult? checkerResult = null, string? humanAttentionPoints = null, bool finalizeStatus = true)
    {
        await BeginEditAsync(bookId, chapterId, ct);

        if (checkerResult is { HasIssues: true, Issues.Length: > 0 })
        {
            var patches = SelectPatches(checkerResult);
            var rewrites = SelectRewrites(checkerResult);

            if (patches.Length > 0)
                await ApplyPatchesAsync(bookId, chapterId, new CheckerResult(true, patches, string.Empty), finalizeStatus, ct);

            if (rewrites.Count > 0)
                await EditWithLlmForRewrites(bookId, chapterId, rewrites, humanAttentionPoints, finalizeStatus, ct);
            else if (patches.Length == 0)
                await EditWithLlmAsync(bookId, chapterId, humanAttentionPoints, finalizeStatus, ct);
        }
        else
        {
            await EditWithLlmAsync(bookId, chapterId, humanAttentionPoints, finalizeStatus, ct);
        }
    }

    /// <summary>Verbatim patches from a checker result — everything the Editor can apply without an LLM.</summary>
    public static CheckerIssue[] SelectPatches(CheckerResult result) =>
        result.Issues.Where(i => i.Type != "rewrite" && !string.IsNullOrEmpty(i.OriginalText)).ToArray();

    /// <summary>Issues the checker flagged as needing a creative rewrite rather than a patch.</summary>
    public static List<CheckerIssue> SelectRewrites(CheckerResult result) =>
        result.Issues.Where(i => i.Type == "rewrite").ToList();

    /// <summary>
    /// What the Autonomous pipeline fixes on its own: blocking issues, and grammar of any severity (a grammar patch is
    /// cheap and safe). Minor continuity, repetition and style issues are only reported — nobody reviews them there.
    /// </summary>
    public static CheckerResult AutoApplied(CheckerResult result) =>
        result with { Issues = result.Issues.Where(i => !i.IsMinor || i.Type == "grammar").ToArray() };

    /// <summary>
    /// Applies verbatim patches only — no LLM call. Split out from the rewrite pass so the
    /// workflow can let the author read the mechanically corrected prose before deciding what
    /// the creative pass should do.
    /// </summary>
    public async Task ApplyMechanicalFixesAsync(int bookId, int chapterId, CheckerResult result,
        bool finalizeStatus, CancellationToken ct)
    {
        await BeginEditAsync(bookId, chapterId, ct);
        await ApplyPatchesAsync(bookId, chapterId, result, finalizeStatus, ct);
    }

    /// <summary>
    /// Creative pass over a chapter, driven by the checker's rewrite issues, the author's notes,
    /// or both. The chapter is re-read from the DB, so any edit the author made while the run was
    /// paused is the text being rewritten.
    /// </summary>
    public async Task RewriteAsync(int bookId, int chapterId, IReadOnlyList<CheckerIssue> rewrites,
        string? authorNotes, bool finalizeStatus, CancellationToken ct)
    {
        await BeginEditAsync(bookId, chapterId, ct);
        await EditWithLlmForRewrites(bookId, chapterId, rewrites, authorNotes, finalizeStatus, ct);
    }

    /// <summary>Marks the chapter as being edited and announces the Editor as the running agent.</summary>
    private async Task BeginEditAsync(int bookId, int chapterId, CancellationToken ct)
    {
        var chapter = EnsureNotArchived(await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));

        chapter.Status = ChapterStatus.Editing;
        await Repo.UpdateChapterAsync(chapter);
        await ReportRunningAsync(bookId, AgentRole.Editor, chapterId, ct);
    }

    /// <summary>
    /// Applies verbatim patches the author approved — no LLM call and no status change. A new version is
    /// saved (and indexed) only when at least one patch applied.
    /// </summary>
    public async Task<PatchOutcome> PatchAsync(int bookId, int chapterId, IReadOnlyList<CheckerIssue> patches,
        string createdBy, CancellationToken ct)
    {
        var chapter = EnsureNotArchived(await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));
        return await ApplyPatchesCoreAsync(bookId, chapter, patches, chapter.Status, createdBy,
            saveWhenNothingApplied: false, postFeedback: false, ct);
    }

    private async Task ApplyPatchesAsync(int bookId, int chapterId, CheckerResult result,
        bool finalizeStatus, CancellationToken ct)
    {
        var chapter = await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
        await ApplyPatchesCoreAsync(bookId, chapter, result.Issues,
            finalizeStatus ? ChapterStatus.Done : ChapterStatus.Review, AgentCreatedBy.Editor,
            saveWhenNothingApplied: true, postFeedback: true, ct);
        await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.Editor, RunStates.Done, chapterId, ct);
    }

    /// <summary>The patches applied, the ones skipped (with why) and the version saved, if any.</summary>
    public sealed record PatchOutcome(
        IReadOnlyList<CheckerIssue> Applied, IReadOnlyList<(CheckerIssue Issue, string Reason)> Skipped, int? VersionId);

    private async Task<PatchOutcome> ApplyPatchesCoreAsync(int bookId, Chapter chapter, IReadOnlyList<CheckerIssue> issues,
        ChapterStatus patchedStatus, string createdBy, bool saveWhenNothingApplied, bool postFeedback, CancellationToken ct)
    {
        var chapterId = chapter.Id;
        var content = NormalizeWhitespace(chapter.Content ?? string.Empty);

        var appliedPatches = new List<(int Offset, CheckerIssue Issue)>();
        var skippedIssues = new List<(CheckerIssue Issue, string Reason)>();

        foreach (var issue in issues)
        {
            if (string.IsNullOrEmpty(issue.OriginalText))
            {
                skippedIssues.Add((issue, Texts.T("agents.editor.noVerbatim")));
                continue;
            }

            var match = FindPatchLocation(content, issue);
            if (match.Offset >= 0)
                appliedPatches.Add((match.Offset, issue));
            else
                skippedIssues.Add((issue, match.Reason ?? Texts.T("agents.editor.notFound")));
        }

        appliedPatches.Sort((a, b) => b.Offset.CompareTo(a.Offset));

        // Applied end-first; a patch reaching into text a later one already replaced would corrupt it — skip it.
        var applied = new List<CheckerIssue>();
        var limit = int.MaxValue;
        foreach (var (offset, issue) in appliedPatches)
        {
            var removeLength = NormalizeWhitespace(issue.OriginalText).Length;
            if (offset + removeLength > limit)
            {
                skippedIssues.Add((issue, Texts.T("agents.editor.overlaps")));
                continue;
            }
            content = content.Remove(offset, removeLength)
                             .Insert(offset, issue.ReplacementText ?? string.Empty);
            applied.Add(issue);
            limit = offset;
        }
        applied.Reverse();
        if (applied.Count == 0 && !saveWhenNothingApplied)
            return new PatchOutcome(applied, skippedIssues, null);

        var patchedContent = StripLeadingChapterHeading(content, chapter.Number, chapter.Title);

        if (postFeedback)
        {
            var feedbackSb = BuildEditorialFeedback(applied, skippedIssues);
            await Repo.AddMessageAsync(new AgentMessage
            {
                BookId = bookId,
                ChapterId = chapterId,
                AgentRole = AgentRole.Editor,
                MessageType = MessageType.Feedback,
                Content = feedbackSb.ToString(),
                IsResolved = true
            });
        }

        var patchVersion = CreateChapterVersion(chapter, patchedContent, patchedStatus, createdBy);
        await Repo.AddChapterVersionAsync(patchVersion);

        var (_, config) = await GetChatClientAsync(bookId);
        try { await IndexChapterAsync(bookId, chapterId, patchVersion.Id, config!, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "[Book {BookId}] Failed to index edited chapter version for embeddings.", bookId);
        }

        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
        return new PatchOutcome(applied, skippedIssues, patchVersion.Id);
    }

    /// <summary>
    /// The editor's system prompt with the chapter's context — its plan, the book's canon it touches and the author's
    /// notes for it (<see cref="PromptTemplates.EditorChapterContext"/>) — and whether the chapter has rules to keep.
    /// </summary>
    private async Task<(string System, bool HasRules)> EditorSystemPromptAsync(Book book, StoryBible? bible, Chapter chapter)
    {
        var notes = await ChapterNotesAsync(book, chapter);
        var (cards, threads) = await ChapterCastAsync(book.Id, chapter);
        var section = await BuildSectionContextAsync(book.Id, chapter);
        var system = InterpolateSystemPrompt(
            !string.IsNullOrWhiteSpace(book.EditorSystemPrompt) ? book.EditorSystemPrompt : DefaultPrompts.Editor,
            book, bible, notes: notes);
        var locations = await ChapterLocationsAsync(book.Id, chapter);
        return (system + "\n" + Prompts.Current.EditorChapterContext(book, chapter, notes, section, bible, cards, threads, locations,
                    await StoryTimeBlockAsync(book.Id, chapter, cards) + await StoryStateBlockAsync(book.Id, chapter)) +
                await ChangesAtAsync(book.Id, chapter, cards.Select(c => c.Name).Concat(locations.Select(l => l.Name))),
            notes.Rules.Count > 0);
    }

    private static string WithRulesReminder(string user, bool hasRules) =>
        hasRules ? user.TrimEnd() + "\n\n" + Prompts.Current.KeepRulesReminder : user;

    private async Task EditWithLlmAsync(int bookId, int chapterId, string? humanAttentionPoints,
        bool finalizeStatus, CancellationToken ct)
    {
        var chapter = await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
        var book = await Repo.GetByIdAsync(bookId)
            ?? throw new InvalidOperationException($"Book {bookId} not found.");

        var (client, config) = await GetChatClientAsync(bookId);
        var bible = await Repo.GetStoryBibleAsync(bookId);

        var synopsesBlock = await BuildChapterSynopsesAsync(bookId, chapter.Number, ct);
        var rag = await GetChapterRagAsync(bookId, chapter, config, includeRepeatedPhrases: true, ct);

        var (system, hasRules) = await EditorSystemPromptAsync(book, bible, chapter);
        var messages = new List<LlmMessage>
        {
            LlmMessage.System(system),
            LlmMessage.User(WithRulesReminder(Prompts.Current.EditorPolishUser(chapter, synopsesBlock, rag, humanAttentionPoints), hasRules)),
        };

        var edited = await StreamResponseAsync(client, config, messages, bookId, chapterId, AgentRole.Editor, ct,
            stopStreamingAt: _notesHeadingRegex);

        var notesMatch = _notesHeadingRegex.Match(edited);

        string prose;
        if (notesMatch.Success)
        {
            var notes = edited[notesMatch.Index..];
            prose = edited[..notesMatch.Index].Trim();
            await Repo.AddMessageAsync(new AgentMessage
            {
                BookId = bookId,
                ChapterId = chapterId,
                AgentRole = AgentRole.Editor,
                MessageType = MessageType.Feedback,
                Content = notes,
                IsResolved = true
            });
        }
        else
        {
            prose = edited;
        }

        var editedContent = StripLeadingChapterHeading(prose, chapter.Number, chapter.Title);
        var editedStatus = finalizeStatus ? ChapterStatus.Done : ChapterStatus.Review;

        var version = CreateChapterVersion(chapter, editedContent, editedStatus, AgentCreatedBy.Editor);
        await Repo.AddChapterVersionAsync(version);

        try { await IndexChapterAsync(bookId, chapterId, version.Id, config!, ct); }
        catch (OperationCanceledException) { throw; }
        catch { /* non-fatal */ }

        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
        await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.Editor, RunStates.Done, chapterId, ct);
    }

    private async Task EditWithLlmForRewrites(int bookId, int chapterId,
        IReadOnlyList<CheckerIssue> rewrites, string? authorNotes, bool finalizeStatus,
        CancellationToken ct)
    {
        var book = await Repo.GetByIdAsync(bookId)
            ?? throw new InvalidOperationException($"Book {bookId} not found.");
        // Read fresh: mechanical patches — and any author edit made during a human-assisted
        // pause — are already synced onto the chapter row.
        var chapter = await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");

        var (client, config) = await GetChatClientAsync(bookId);
        var bible = await Repo.GetStoryBibleAsync(bookId);

        var synopsesBlock = await BuildChapterSynopsesAsync(bookId, chapter.Number, ct);
        var rag = await GetChapterRagAsync(bookId, chapter, config, includeRepeatedPhrases: true, ct);

        var (system, hasRules) = await EditorSystemPromptAsync(book, bible, chapter);
        var messages = new List<LlmMessage>
        {
            LlmMessage.System(system),
            LlmMessage.User(WithRulesReminder(Prompts.Current.EditorRewriteUser(chapter, synopsesBlock, rag, rewrites, authorNotes), hasRules)),
        };

        var edited = await StreamResponseAsync(client, config, messages, bookId, chapterId, AgentRole.Editor, ct,
            stopStreamingAt: _notesHeadingRegex);

        var notesMatch = _notesHeadingRegex.Match(edited);

        string prose;
        if (notesMatch.Success)
        {
            var notes = edited[notesMatch.Index..];
            prose = edited[..notesMatch.Index].Trim();
            await Repo.AddMessageAsync(new AgentMessage
            {
                BookId = bookId,
                ChapterId = chapterId,
                AgentRole = AgentRole.Editor,
                MessageType = MessageType.Feedback,
                Content = notes,
                IsResolved = true
            });
        }
        else
        {
            prose = edited;
        }

        var editedContent = StripLeadingChapterHeading(prose, chapter.Number, chapter.Title);
        var editedStatus = finalizeStatus ? ChapterStatus.Done : ChapterStatus.Review;

        var version = CreateChapterVersion(chapter, editedContent, editedStatus, AgentCreatedBy.Editor);
        await Repo.AddChapterVersionAsync(version);

        try { await IndexChapterAsync(bookId, chapterId, version.Id, config!, ct); }
        catch (OperationCanceledException) { throw; }
        catch { /* non-fatal */ }

        var noteSb = new System.Text.StringBuilder();
        noteSb.AppendLine(rewrites.Count > 0
            ? Texts.T("agents.editor.creativeResolved", new { count = rewrites.Count })
            : Texts.T("agents.editor.creativeInstructions"));
        foreach (var issue in rewrites)
            noteSb.AppendLine($"  - {issue.Description}");
        if (!string.IsNullOrWhiteSpace(authorNotes))
            noteSb.AppendLine("  - " + Texts.T("agents.editor.authorNotes", new { notes = authorNotes.Trim() }));
        await Repo.AddMessageAsync(new AgentMessage
        {
            BookId = bookId,
            ChapterId = chapterId,
            AgentRole = AgentRole.Editor,
            MessageType = MessageType.SystemNote,
            Content = noteSb.ToString(),
            IsResolved = true
        });

        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
        await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.Editor, RunStates.Done, chapterId, ct);
    }

    internal static PatchMatch FindPatchLocation(string content, CheckerIssue issue)
    {
        var normalized = NormalizeWhitespace(content);
        var normOriginal = NormalizeWhitespace(issue.OriginalText);

        if (string.IsNullOrEmpty(normOriginal))
            return PatchMatch.Skipped(Texts.T("agents.editor.emptyOriginal"));

        var p1 = TryLocate(normalized, normOriginal, issue.Position);
        if (p1.Offset >= 0) return p1;

        var p2 = TryLocate(NormalizeQuotes(normalized), NormalizeQuotes(normOriginal), issue.Position);
        if (p2.Offset >= 0) return p2;

        return PatchMatch.Skipped(Texts.T("agents.editor.notFound"));
    }

    internal static PatchMatch TryLocate(string haystack, string needle, int? positionHint)
    {
        if (positionHint.HasValue && positionHint.Value > 0)
        {
            var lines = haystack.Split('\n');
            int windowIdx = FindInLineWindow(lines, needle, positionHint.Value, window: 5);
            if (windowIdx >= 0) return PatchMatch.Found(windowIdx);
        }

        int firstIdx = haystack.IndexOf(needle, StringComparison.Ordinal);
        if (firstIdx < 0) return PatchMatch.Skipped(Texts.T("agents.editor.notFoundShort"));

        int count = CountOccurrences(haystack, needle);
        if (count == 1) return PatchMatch.Found(firstIdx);

        if (positionHint.HasValue && positionHint.Value > 0)
        {
            var lines = haystack.Split('\n');
            if (positionHint.Value <= lines.Length)
            {
                int lineStart = GetLineStartOffset(lines, positionHint.Value);
                int localIdx = lines[positionHint.Value - 1].IndexOf(needle, StringComparison.Ordinal);
                if (localIdx >= 0) return PatchMatch.Found(lineStart + localIdx);
            }

            int targetOffset = GetLineStartOffset(lines, positionHint.Value);
            int best = -1, bestDist = int.MaxValue, idx = 0;
            while ((idx = haystack.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
            {
                int dist = Math.Abs(idx - targetOffset);
                if (dist < bestDist) { bestDist = dist; best = idx; }
                idx += needle.Length;
            }
            if (best >= 0) return PatchMatch.Found(best);
        }

        return PatchMatch.Skipped(Texts.T("agents.editor.ambiguous"));
    }

    internal static int FindInLineWindow(string[] lines, string needle, int lineNumber, int window = 3)
    {
        int startLine = Math.Max(0, lineNumber - 1 - window);
        int endLine = Math.Min(lines.Length - 1, lineNumber - 1 + window);

        for (int i = startLine; i <= endLine; i++)
        {
            int offset = GetLineStartOffset(lines, i + 1);
            int localIdx = lines[i].IndexOf(needle, StringComparison.Ordinal);
            if (localIdx >= 0) return offset + localIdx;
        }

        return -1;
    }

    internal static string NormalizeWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
            lines[i] = lines[i].TrimEnd(' ', '\r', '\t');
        return string.Join("\n", lines);
    }

    internal static string NormalizeQuotes(string text) =>
        text.Replace('‘', '\'').Replace('’', '\'')
            .Replace('“', '"').Replace('”', '"');

    internal static int CountOccurrences(string haystack, string needle)
    {
        int count = 0, idx = 0;
        while ((idx = haystack.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0) { count++; idx += needle.Length; }
        return count;
    }

    internal static int GetLineStartOffset(string[] lines, int lineNumber)
    {
        int offset = 0;
        for (int i = 0; i < lineNumber - 1 && i < lines.Length; i++)
            offset += lines[i].Length + 1;
        return offset;
    }

    internal static System.Text.StringBuilder BuildEditorialFeedback(
        IEnumerable<CheckerIssue> applied, IEnumerable<(CheckerIssue Issue, string Reason)> skipped)
    {
        var sb = new System.Text.StringBuilder();
        var types = new[] { "continuity", "grammar", "repetition", "style" };

        var appliedList = applied.ToList();
        var skippedList = skipped.ToList();
        var appliedByType = appliedList.GroupBy(i => i.Type).ToDictionary(g => g.Key, g => g.ToList());

        var skippedPart = skippedList.Count > 0 ? Texts.T("agents.editor.skippedPart", new { count = skippedList.Count }) : string.Empty;
        sb.AppendLine(Texts.T("agents.editor.notesHeader", new { count = appliedList.Count, skipped = skippedPart }));

        foreach (var typeName in types)
        {
            if (!appliedByType.TryGetValue(typeName, out var items) || items.Count == 0) continue;

            sb.AppendLine("\n### " + Texts.T("agents.editor.typeHeader", new { type = Texts.T($"agents.editor.type.{typeName}"), count = items.Count }));
            for (int n = 0; n < items.Count; n++)
            {
                var issue = items[n];
                var lineHint = issue.Position.HasValue ? Texts.T("agents.editor.line", new { n = issue.Position.Value }) : string.Empty;
                if (!string.IsNullOrWhiteSpace(issue.ReplacementText) && !string.IsNullOrEmpty(issue.OriginalText))
                    sb.AppendLine($"{n + 1}. **{lineHint}`{EscapeMarkdown(issue.OriginalText)}` → `{EscapeMarkdown(issue.ReplacementText)}`** — {issue.Description}");
                else
                    sb.AppendLine($"{n + 1}. **{lineHint}{issue.Description}**");
                if (!string.IsNullOrWhiteSpace(issue.OriginalText))
                    sb.Append($"   {Texts.T("agents.editor.original")}: `{EscapeMarkdown(issue.OriginalText)}`\n");
            }
        }

        if (skippedList.Count > 0)
        {
            sb.AppendLine("\n" + Texts.T("agents.editor.couldNotApply"));
            foreach (var (issue, reason) in skippedList)
            {
                var posHint = issue.Position.HasValue ? Texts.T("agents.editor.onLine", new { n = issue.Position.Value }) : string.Empty;
                sb.AppendLine($"- {Texts.T($"agents.editor.type.{issue.Type}")}{posHint} — {reason}");
            }
        }

        return sb;
    }

    internal sealed record PatchMatch(int Offset, string? Reason)
    {
        public static PatchMatch Found(int offset) => new(offset, null);
        public static PatchMatch Skipped(string reason) => new(-1, reason);
    }

}
