using System.Text.Json;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>A named character the summarizer found in a chapter but not among the book's characters.</summary>
public sealed record SummaryCharacter(string Name, CharacterRole Role, string Description);

/// <summary>A known plot thread whose state a chapter changed.</summary>
public sealed record SummaryThreadChange(string Name, PlotThreadStatus Status, string Note);

/// <summary>A lasting change a chapter made to a known character or location (a <see cref="StoryChange"/> to propose).</summary>
public sealed record SummaryStateChange(string Name, string Change);

/// <summary>A detail a chapter plants for later that no known thread covers (a Foreshadowing thread to propose).</summary>
public sealed record SummarySetup(string Name, string Description);

/// <summary>What the summarizer recorded about one chapter.</summary>
public sealed record ChapterSummaryResult(
    string Summary, IReadOnlyList<SummaryCharacter> NewCharacters, IReadOnlyList<SummaryThreadChange> ThreadChanges,
    IReadOnlyList<SummaryStateChange>? StateChanges = null, string State = "",
    IReadOnlyList<string>? ThreadsAdvanced = null, IReadOnlyList<SummarySetup>? Setups = null,
    IReadOnlyList<StoryChangeLine>? DroppedChanges = null, string Inner = "", string Relationships = "")
{
    public IReadOnlyList<SummaryStateChange> StateChanges { get; init; } = StateChanges ?? [];
    /// <summary>Known threads the chapter moved forward (exact names).</summary>
    public IReadOnlyList<string> ThreadsAdvanced { get; init; } = ThreadsAdvanced ?? [];
    public IReadOnlyList<SummarySetup> Setups { get; init; } = Setups ?? [];
    /// <summary>Changes recorded from this chapter (by an earlier version of it) that its prose no longer shows.</summary>
    public IReadOnlyList<StoryChangeLine> DroppedChanges { get; init; } = DroppedChanges ?? [];
}

/// <summary>A character, thread or change the book records, or one suggested and not applied yet, as the summarizer sees it.</summary>
/// <param name="Tag">A character's role, a thread's status.</param>
public sealed record SummaryKnownItem(string Name, string Tag, string Note, bool Suggested = false);

/// <summary>
/// What the book already records, for the summarizer — so a rewritten chapter is compared with what its earlier
/// version (and the rest of the book) left behind rather than reported as new again.
/// </summary>
/// <param name="Changes">The recorded changes in effect at the chapter, numbered T1, T2 … as the book chat numbers them.</param>
/// <param name="SuggestedChanges">Changes suggested and not applied yet (Name = subject, Note = the change).</param>
public sealed record ChapterSummaryKnown(
    IReadOnlyList<SummaryKnownItem> Characters, IReadOnlyList<SummaryKnownItem> Threads, IReadOnlyList<string> Locations,
    IReadOnlyList<StoryChangeLine> Changes, IReadOnlyList<SummaryKnownItem> SuggestedChanges)
{
    public static readonly ChapterSummaryKnown None = new([], [], [], [], []);
}

/// <summary>
/// Records what a written chapter actually tells — a short account plus the facts it establishes — on
/// <see cref="Chapter.Summary"/>, so prompts describe the book as written rather than as planned. It also
/// reports characters and plot-thread changes the chapter introduced, for the book chat to offer as updates.
/// </summary>
public class ChapterSummarizer : AgentBase
{
    public ChapterSummarizer(
        IBookRepository repo,
        ILlmProviderFactory llmFactory,
        IVectorStoreService vectorStore,
        IBookNotifier notifier,
        AgentRunStateService stateService,
        ILoggerFactory loggerFactory)
        : base(repo, llmFactory, vectorStore, notifier, stateService, loggerFactory) { }

    /// <summary>Summarizes the chapter's active version and saves it. Null when the chapter has no prose.</summary>
    public async Task<ChapterSummaryResult?> SummarizeAsync(int bookId, int chapterId, CancellationToken ct)
    {
        var book = await Repo.GetByIdAsync(bookId) ?? throw new InvalidOperationException($"Book {bookId} not found.");
        var chapter = EnsureNotArchived(await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));
        if (string.IsNullOrWhiteSpace(chapter.Content)) return null;

        var versionId = (await Repo.GetActiveChapterVersionIdsAsync(bookId)).GetValueOrDefault(chapterId);
        var threadRows = (await Repo.GetPlotThreadsAsync(bookId)).ToList();
        var known = await KnownAsync(bookId, chapter, threadRows);
        // Suggested characters and threads count as known: a rewrite must not offer them a second time.
        var characters = known.Characters.Select(c => c.Name).ToList();
        var threads = threadRows.Select(t => t.Name).ToList();
        // The state is rolled forward: the one after the previous written chapter, updated with this one.
        var before = await StoryStateBeforeAsync(bookId, chapter);

        await StateService.ReportStepAsync(Notifier, bookId, AgentRole.ChapterSummarizer, chapterId, ct);
        var (client, config) = await GetChatClientAsync(bookId);
        var messages = new List<LlmMessage>
        {
            LlmMessage.System(Prompts.Current.ChapterSummarySystem(book)),
            LlmMessage.User(Prompts.Current.ChapterSummaryUser(chapter, known, before?.State)),
        };
        var raw = await StreamResponseAsync(client, config, messages, bookId, chapterId, AgentRole.ChapterSummarizer, ct,
            suspiciousThreshold: 0, jsonSchema: JsonSchemas.ChapterSummary, forwardToUi: false);

        var result = Parse(raw, characters, threads, known.Locations,
            known.Threads.Where(t => t.Suggested).Select(t => t.Name).ToList(),
            known.Changes.Where(c => c.FromChapterNumber == chapter.Number).ToList());
        // A change needs a card to hang on: not one of a character only suggested so far.
        var suggestedCast = known.Characters.Where(c => c.Suggested).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (result.StateChanges.Any(c => suggestedCast.Contains(c.Name)))
            result = result with { StateChanges = result.StateChanges.Where(c => !suggestedCast.Contains(c.Name)).ToList() };
        // Re-read: the chapter row may have been saved by someone else while the model was writing.
        var fresh = await Repo.GetChapterAsync(bookId, chapterId) ?? chapter;
        fresh.Summary = result.Summary;
        fresh.StateAfter = result.State;
        fresh.InnerAfter = result.Inner;
        fresh.RelationshipsAfter = result.Relationships;
        fresh.SummaryVersionId = versionId == 0 ? null : versionId;
        await Repo.UpdateChapterAsync(fresh);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);

        // Threads the chapter moved (or changed): metadata for dormancy, recorded directly, never proposed.
        var moved = result.ThreadsAdvanced.Concat(result.ThreadChanges.Select(t => t.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var thread in threadRows.Where(t => moved.Contains(t.Name) && t.LastAdvancedChapterId != chapterId))
            await MarkAdvancedAsync(bookId, thread.Id, chapterId);
        return result;
    }

    /// <summary>
    /// The characters, threads, locations and changes the book records, plus the ones the book chat suggested and the
    /// author has not applied yet (a rewrite's summary comes while the first version's suggestions may still be open).
    /// </summary>
    private async Task<ChapterSummaryKnown> KnownAsync(int bookId, Chapter chapter, IReadOnlyList<PlotThread> threadRows)
    {
        var cards = (await Repo.GetCharacterCardsAsync(bookId)).ToList();
        var characters = cards.Select(c => new SummaryKnownItem(c.Name, c.Role.ToString(),
            Brief(FirstNonBlank(c.Notes, c.Personality, c.Backstory)))).ToList();
        var threads = threadRows.Select(t => new SummaryKnownItem(t.Name, t.Status.ToString(), Brief(t.Description))).ToList();
        var locations = (await Repo.GetLocationsAsync(bookId)).Select(l => l.Name).ToList();
        var changes = StoryChanges.InEffectAt(await ChangeLinesAsync(bookId), chapter.Number);

        var suggestedChanges = new List<SummaryKnownItem>();
        foreach (var p in await Repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Pending))
        {
            if (p.Type is not (BookChatActions.UpsertCharacter or BookChatActions.UpsertPlotThread or BookChatActions.AddChange)) continue;
            var a = ChatActionPayload.FromJson(p.PayloadJson);
            if (string.IsNullOrWhiteSpace(a.Name)) continue;
            switch (p.Type)
            {
                case BookChatActions.UpsertCharacter when !characters.Any(c => SameName(c.Name, a.Name)):
                    characters.Add(new(a.Name, a.Changes.GetValueOrDefault("role") ?? "",
                        Brief(FirstNonBlank(a.Changes.GetValueOrDefault("notes"), a.Changes.GetValueOrDefault("personality"))), Suggested: true));
                    break;
                case BookChatActions.UpsertPlotThread when !threads.Any(t => string.Equals(t.Name, a.Name, StringComparison.OrdinalIgnoreCase)):
                    threads.Add(new(a.Name, a.Changes.GetValueOrDefault("status") ?? "", Brief(a.Changes.GetValueOrDefault("description")), Suggested: true));
                    break;
                case BookChatActions.AddChange when (a.ChapterNumber ?? 0) <= chapter.Number && !string.IsNullOrWhiteSpace(a.Text):
                    suggestedChanges.Add(new(a.Name, a.ChapterNumber?.ToString() ?? "", Brief(a.Text), Suggested: true));
                    break;
            }
        }
        return new ChapterSummaryKnown(characters, threads, locations, changes, suggestedChanges);
    }

    private static string FirstNonBlank(params string?[] texts) => texts.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "";

    /// <summary>The start of a card's text on one line — enough to tell who or what it is.</summary>
    internal static string Brief(string? text, int max = 160)
    {
        var line = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= max) return line;
        var cut = line.LastIndexOf(' ', max);
        return line[..(cut > max / 2 ? cut : max)] + "…";
    }

    /// <summary>
    /// True when two character names are the same person as far as names go: equal, or one is part of the other
    /// ("Mara" and "Mara Voss", "Captain Voss" and "Captain Ilya Voss") — every word of the shorter name is in the longer.
    /// </summary>
    internal static bool SameName(string a, string b)
    {
        var wa = NameWords(a);
        var wb = NameWords(b);
        if (wa.Count == 0 || wb.Count == 0) return false;
        return wa.Count <= wb.Count ? wa.IsSubsetOf(wb) : wb.IsSubsetOf(wa);
    }

    private static HashSet<string> NameWords(string name) =>
        name.Split([' ', '\t', '.', ',', '"', '\'', '«', '»', '(', ')', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 1)
            .Select(w => w.ToLowerInvariant())
            .ToHashSet();

    /// <summary>
    /// Records that a chapter moved a thread — unless the thread already moved in a later chapter (re-summarizing
    /// an earlier chapter must not make a thread look quieter than it is).
    /// </summary>
    private async Task MarkAdvancedAsync(int bookId, int threadId, int chapterId)
    {
        var thread = await Repo.GetPlotThreadAsync(bookId, threadId);
        if (thread is null) return;
        if (thread.LastAdvancedChapterId is int current && current != chapterId)
        {
            var chapters = (await Repo.GetChaptersAsync(bookId)).ToDictionary(c => c.Id, c => c.SortOrder);
            if (chapters.TryGetValue(current, out var at) && chapters.TryGetValue(chapterId, out var now) && at > now) return;
        }
        thread.LastAdvancedChapterId = chapterId;
        await Repo.UpdatePlotThreadAsync(thread);
    }

    /// <summary>
    /// True when the chapter has a summary written from its active version (<paramref name="activeVersions"/>:
    /// chapter id → active version id, as <see cref="IBookRepository.GetActiveChapterVersionIdsAsync"/> gives it).
    /// </summary>
    public static bool IsSummaryCurrent(Chapter c, IReadOnlyDictionary<int, int> activeVersions) =>
        !string.IsNullOrWhiteSpace(c.Summary) && (c.SummaryVersionId ?? 0) == activeVersions.GetValueOrDefault(c.Id);

    /// <summary>
    /// Summarizes up to <paramref name="max"/> written chapters whose summary is missing or was written from
    /// another version (the prose changed since). A failure is logged, never thrown: a stale summary is only
    /// less precise. Returns the number refreshed.
    /// </summary>
    public async Task<int> RefreshStaleAsync(int bookId, int max, CancellationToken ct)
    {
        var active = await Repo.GetActiveChapterVersionIdsAsync(bookId);
        var stale = (await Repo.GetChaptersAsync(bookId))
            .Where(c => !string.IsNullOrWhiteSpace(c.Content) && !IsSummaryCurrent(c, active))
            .OrderBy(c => c.Number)
            .Take(max)
            .ToList();
        var done = 0;
        foreach (var chapter in stale)
        {
            try { if (await SummarizeAsync(bookId, chapter.Id, ct) is not null) done++; }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Summarizing chapter {Number} failed.", bookId, chapter.Number); }
        }
        return done;
    }

    /// <summary>
    /// Before a chapter is written: every written chapter before it answers searches and is summarized as it reads
    /// now. The author's edits only mark their chapter (no embeddings, a summary of another text), so however many there
    /// were, one pass here covers them. In book order, as each state is rolled forward from the one before. Best effort:
    /// a failure is logged and the chapter is tried again before the next one.
    /// </summary>
    /// <param name="summarize">Summarizes one chapter; by default <see cref="SummarizeAsync"/>.</param>
    public async Task CatchUpBeforeAsync(int bookId, int chapterId, CancellationToken ct, Func<int, Task>? summarize = null)
    {
        try
        {
            // Edits came through other contexts: rows this run read earlier would hide them.
            Repo.DiscardPendingChanges();
            if (await Repo.GetChapterAsync(bookId, chapterId) is not { } target) return;
            var active = await Repo.GetActiveChapterVersionIdsAsync(bookId);
            var unembedded = await Repo.GetUnembeddedVersionIdsAsync(bookId);
            var behind = ChapterOrdering.InOrder((await Repo.GetChaptersAsync(bookId)).Where(ChapterOrdering.IsWritten))
                .Where(c => c.SortOrder < target.SortOrder)
                .Select(c => (c.Id, c.Number, VersionId: unembedded.TryGetValue(c.Id, out var v) ? v : (int?)null, Summarize: !IsSummaryCurrent(c, active)))
                .Where(c => c.VersionId is not null || c.Summarize)
                .ToList();
            foreach (var c in behind)
            {
                ct.ThrowIfCancellationRequested();
                await Notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.catchUp", new { n = c.Number }), false, ct);
                try
                {
                    if (c.VersionId is int versionId)
                    {
                        var (_, config) = await GetChatClientAsync(bookId);
                        await IndexChapterAsync(bookId, c.Id, versionId, config, ct, onlyIfMissing: true);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Embedding chapter {Number} failed.", bookId, c.Number); }
                if (!c.Summarize) continue;
                try { await (summarize?.Invoke(c.Id) ?? SummarizeAsync(bookId, c.Id, ct)); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Summarizing chapter {Number} failed.", bookId, c.Number); }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Catching up with edited chapters failed.", bookId); }
    }

    /// <summary>
    /// Reads the summarizer's JSON. Characters already known and threads that are not are dropped — the model
    /// is only asked about the others, but small models do not always listen.
    /// </summary>
    /// <param name="suggestedThreads">Threads suggested and not applied yet: a setup with one of their names is that thread.</param>
    /// <param name="changesHere">The recorded changes from this chapter: the only ones "dropChanges" may name.</param>
    internal static ChapterSummaryResult Parse(string raw, IReadOnlyCollection<string> knownCharacters, IReadOnlyCollection<string> knownThreads,
        IReadOnlyCollection<string>? knownLocations = null, IReadOnlyCollection<string>? suggestedThreads = null,
        IReadOnlyList<StoryChangeLine>? changesHere = null)
    {
        using var doc = PlanningParse.OpenObject(raw, "Chapter summary");
        var root = doc.RootElement;
        var summary = LenientJson.Text(root, "summary").Trim();
        if (summary.Length == 0)
            throw new FormatException($"Chapter summary response had no summary. {PlanningParse.Describe(raw)}");

        var facts = Items(root, "facts").Select(LenientJson.Text).Where(f => f.Trim().Length > 0).ToList();

        var newCharacters = Items(root, "newCharacters")
            .Select(e => new SummaryCharacter(
                LenientJson.Text(e, "name").Trim(),
                Enum.TryParse<CharacterRole>(LenientJson.Text(e, "role"), true, out var r) ? r : CharacterRole.Minor,
                LenientJson.Text(e, "description").Trim()))
            // Known under another form of the name ("Mara" for "Mara Voss") is known.
            .Where(c => c.Name.Length > 0 && !knownCharacters.Any(k => SameName(k, c.Name)))
            .DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var threads = knownThreads.ToDictionary(t => t, t => t, StringComparer.OrdinalIgnoreCase);
        var threadChanges = Items(root, "threadChanges")
            .Select(e => (Name: LenientJson.Text(e, "name").Trim(), Status: LenientJson.Text(e, "status"), Note: LenientJson.Text(e, "note").Trim()))
            .Where(t => threads.ContainsKey(t.Name) && Enum.TryParse<PlotThreadStatus>(t.Status, true, out _))
            .Select(t => new SummaryThreadChange(threads[t.Name], Enum.Parse<PlotThreadStatus>(t.Status, true), t.Note))
            .DistinctBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Lasting changes to known characters and locations, by their exact name.
        var subjects = knownCharacters.Concat(knownLocations ?? []).DistinctBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(n => n, n => n, StringComparer.OrdinalIgnoreCase);
        var stateChanges = Items(root, "stateChanges")
            .Select(e => (Name: LenientJson.Text(e, "name").Trim(), Change: LenientJson.Text(e, "change").Trim()))
            .Where(c => c.Change.Length > 0 && subjects.ContainsKey(c.Name))
            .Select(c => new SummaryStateChange(subjects[c.Name], c.Change))
            .ToList();

        var state = LenientJson.Text(root, "state").Trim();

        var advanced = Items(root, "threadsAdvanced")
            .Select(e => LenientJson.Text(e).Trim())
            .Where(threads.ContainsKey)
            .Select(n => threads[n])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        // Setups that name a known thread are that thread, not a new one.
        var setups = Items(root, "setups")
            .Select(e => new SummarySetup(LenientJson.Text(e, "name").Trim(), LenientJson.Text(e, "description").Trim()))
            .Where(s => s.Name.Length > 0 && s.Description.Length > 0 && !threads.ContainsKey(s.Name)
                        && !(suggestedThreads ?? []).Contains(s.Name, StringComparer.OrdinalIgnoreCase))
            .DistinctBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();
        // Changes an earlier version of this chapter recorded that it no longer shows: "T3", "3" or 3.
        var here = (changesHere ?? []).ToDictionary(c => c.Number);
        var dropped = Items(root, "dropChanges")
            .Select(e => int.TryParse(LenientJson.Text(e).Trim().TrimStart('T', 't').Trim(), out var n) ? n : 0)
            .Where(here.ContainsKey)
            .Distinct()
            .Select(n => here[n])
            .ToList();
        return new ChapterSummaryResult(Prompts.Current.ChapterSummaryText(summary, facts), newCharacters, threadChanges, stateChanges, state,
            advanced, setups, dropped, Lines("inner"), Lines("relationships"));

        // Asked for as text with one line per entry; some models send a list.
        string Lines(string key) =>
            root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array
                ? string.Join("\n", v.EnumerateArray().Select(e => LenientJson.Text(e).Trim()).Where(l => l.Length > 0)
                    .Select(l => l.StartsWith('-') ? l : $"- {l}"))
                : LenientJson.Text(root, key).Trim();
    }

    private static IEnumerable<JsonElement> Items(JsonElement root, string key) =>
        root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().ToList()
            : [];
}
