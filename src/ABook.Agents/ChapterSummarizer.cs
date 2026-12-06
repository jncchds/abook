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
    IReadOnlyList<string>? ThreadsAdvanced = null, IReadOnlyList<SummarySetup>? Setups = null)
{
    public IReadOnlyList<SummaryStateChange> StateChanges { get; init; } = StateChanges ?? [];
    /// <summary>Known threads the chapter moved forward (exact names).</summary>
    public IReadOnlyList<string> ThreadsAdvanced { get; init; } = ThreadsAdvanced ?? [];
    public IReadOnlyList<SummarySetup> Setups { get; init; } = Setups ?? [];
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
        var characters = (await Repo.GetCharacterCardsAsync(bookId)).Select(c => c.Name).ToList();
        var threadRows = (await Repo.GetPlotThreadsAsync(bookId)).ToList();
        var threads = threadRows.Select(t => t.Name).ToList();
        var locations = (await Repo.GetLocationsAsync(bookId)).Select(l => l.Name).ToList();
        // The state is rolled forward: the one after the previous written chapter, updated with this one.
        var before = await StoryStateBeforeAsync(bookId, chapter);

        await StateService.ReportStepAsync(Notifier, bookId, AgentRole.ChapterSummarizer, chapterId, ct);
        var (client, config) = await GetChatClientAsync(bookId);
        var messages = new List<LlmChatMessage>
        {
            new(LlmChatRole.System, Prompts.Current.ChapterSummarySystem(book)),
            new(LlmChatRole.User, Prompts.Current.ChapterSummaryUser(chapter, characters, threads, locations, before?.State)),
        };
        var raw = await StreamResponseAsync(client, config, messages, bookId, chapterId, AgentRole.ChapterSummarizer, ct,
            suspiciousThreshold: 0, jsonSchema: JsonSchemas.ChapterSummary, forwardToUi: false);

        var result = Parse(raw, characters, threads, locations);
        // Re-read: the chapter row may have been saved by someone else while the model was writing.
        var fresh = await Repo.GetChapterAsync(bookId, chapterId) ?? chapter;
        fresh.Summary = result.Summary;
        fresh.StateAfter = result.State;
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
    /// Reads the summarizer's JSON. Characters already known and threads that are not are dropped — the model
    /// is only asked about the others, but small models do not always listen.
    /// </summary>
    internal static ChapterSummaryResult Parse(string raw, IReadOnlyCollection<string> knownCharacters, IReadOnlyCollection<string> knownThreads,
        IReadOnlyCollection<string>? knownLocations = null)
    {
        using var doc = PlanningParse.OpenObject(raw, "Chapter summary");
        var root = doc.RootElement;
        var summary = LenientJson.Text(root, "summary").Trim();
        if (summary.Length == 0)
            throw new FormatException($"Chapter summary response had no summary. {PlanningParse.Describe(raw)}");

        var facts = Items(root, "facts").Select(LenientJson.Text).Where(f => f.Trim().Length > 0).ToList();

        var cast = knownCharacters.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newCharacters = Items(root, "newCharacters")
            .Select(e => new SummaryCharacter(
                LenientJson.Text(e, "name").Trim(),
                Enum.TryParse<CharacterRole>(LenientJson.Text(e, "role"), true, out var r) ? r : CharacterRole.Minor,
                LenientJson.Text(e, "description").Trim()))
            .Where(c => c.Name.Length > 0 && !cast.Contains(c.Name))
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
            .Where(s => s.Name.Length > 0 && s.Description.Length > 0 && !threads.ContainsKey(s.Name))
            .DistinctBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();
        return new ChapterSummaryResult(Prompts.Current.ChapterSummaryText(summary, facts), newCharacters, threadChanges, stateChanges, state,
            advanced, setups);
    }

    private static IEnumerable<JsonElement> Items(JsonElement root, string key) =>
        root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().ToList()
            : [];
}
