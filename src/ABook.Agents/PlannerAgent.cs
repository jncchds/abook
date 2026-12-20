using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>Planning Phase 4: generates and persists Chapter Outlines. Also owns Q&amp;A helpers used by AgentOrchestrator.</summary>
public class PlannerAgent : AgentBase
{
    public PlannerAgent(
        IBookRepository repo,
        ILlmProviderFactory llmFactory,
        IVectorStoreService vectorStore,
        IBookNotifier notifier,
        AgentRunStateService stateService,
        ILoggerFactory loggerFactory)
        : base(repo, llmFactory, vectorStore, notifier, stateService, loggerFactory) { }

    /// <summary>
    /// Phase 4: generates chapter outlines from the completed Story Bible, Characters, and Plot Threads,
    /// persists them, marks the phase Complete, and returns the saved chapters.
    /// Any outlines already saved are fed back to the model so a re-run refines and extends them instead
    /// of starting over. If the call fails part-way through streaming, the outlines that finished
    /// streaming are merged into the existing chapters before the failure is rethrown.
    /// </summary>
    public async Task<IReadOnlyList<Chapter>> RunAsync(
        Book book,
        StoryBible bible,
        IReadOnlyList<CharacterCard> characters,
        IReadOnlyList<PlotThread> threads,
        CancellationToken ct = default)
    {
        var bookId = book.Id;
        await ReportRunningAsync(bookId, AgentRole.ChaptersAgent, null, ct);
        await Notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.phaseChapterOutlines"), false, ct);

        var (client, config) = await GetChatClientAsync(bookId);
        var ancestorReference = await BuildAncestorReferenceAsync(bookId, ct);

        // Archived sections and chapters are excluded — they must never reach the model or be overwritten.
        var existing = await Repo.GetSectionsAsync(bookId);
        var existingChapters = (await Repo.GetChaptersAsync(bookId)).ToList();


        var messages = new List<LlmMessage>();
        var systemPrompt = !string.IsNullOrWhiteSpace(book.ChapterOutlinesSystemPrompt)
            ? InterpolateSystemPrompt(book.ChapterOutlinesSystemPrompt, book, bible)
            : InterpolateSystemPrompt(DefaultPrompts.ChapterOutlines, book, bible);
        messages.Add(LlmMessage.System(systemPrompt));
        messages.Add(LlmMessage.User(
            Prompts.Current.ChapterOutlinesUser(book, bible, characters, threads, ancestorReference, BuildExistingBlock(existing, existingChapters))));

        var (chapterRaw, failure) = await StreamJsonResponseAsync(
            client, config, messages, bookId, null, AgentRole.ChaptersAgent, JsonSchemas.ChapterOutlines, ct);

        List<Section> chapters = [];
        List<string> skipped = [];
        Exception? parseError = null;
        try { chapters = ParseSectionOutlines(bookId, chapterRaw, skipped); }
        catch (Exception ex)
        {
            parseError = ex;
            Logger.LogError(ex, "[Book {BookId}] PlannerAgent: could not parse Chapter Outlines JSON.", bookId);
        }

        // A stream can also end cleanly on a truncated array — typically the model hitting MaxTokens, which long outlines
        // reach sooner. The model is asked to go on from there before the run gives up.
        var complete = failure is null && parseError is null && PartialJson.SalvageArrayJson(chapterRaw).Complete;
        if (failure is null && parseError is null && !complete)
            (complete, failure) = await ContinueOutlinesAsync(client, config, messages, bookId, chapters, skipped, ct);
        // A model can also close the array too early: one section of three reads as a finished plan. It is asked for the rest
        // ("[]" when it meant it), and what there is stays the plan if that brings nothing.
        else if (failure is null && parseError is null && IsShort(chapters, book.TargetChapterCount))
        {
            for (var attempt = 0; attempt < MaxContinuations && failure is null && IsShort(chapters, book.TargetChapterCount); attempt++)
            {
                var before = chapters.Count;
                (_, failure) = await ContinueOutlinesAsync(client, config, messages, bookId, chapters, skipped, ct);
                if (chapters.Count == before) break;
            }
            if (failure is null && IsShort(chapters, book.TargetChapterCount))
                await ReportNoteAsync(bookId, null, AgentRole.ChaptersAgent,
                    Texts.T("agents.fewerSections", new { count = chapters.Count, target = book.TargetChapterCount }), ct);
        }
        if (failure is null && parseError is null && !complete)
        {
            parseError = new FormatException(
                Texts.T("agents.outlinesCutOff"));
            Logger.LogWarning("[Book {BookId}] PlannerAgent: response truncated — salvaged {Count} outline(s).",
                bookId, chapters.Count);
        }

        if (failure is not null || parseError is not null)
        {
            await KeepPartialAsync(bookId, chapters, parseError);
            Rethrow(failure ?? parseError!);
        }

        if (skipped.Count > 0)
        {
            Logger.LogWarning("[Book {BookId}] PlannerAgent: dropped {Count} unusable element(s): {Detail}",
                bookId, skipped.Count, string.Join(" | ", skipped));
            await ReportNoteAsync(bookId, null, AgentRole.ChaptersAgent,
                PlanningParse.KeptSummary(skipped, Texts.T("agents.keptOutlines", new { count = chapters.Count })), ct);
        }

        KeepBriefs(chapters, existing);

        // Sync existing sections *after* a successful parse so a failed re-plan does not wipe the book.
        // Matching sections keep their chapters, prose and versions; the whole sync runs in one transaction.
        var saved = await Repo.ReplaceSectionsAsync(bookId, chapters);
        book.ChaptersStatus = PlanningPhaseStatus.Complete;
        await Repo.UpdateAsync(book);
        await Notifier.NotifyWorkflowProgressAsync(bookId,
            $"Planning: {chapters.Count} section{(chapters.Count == 1 ? "" : "s")} outlined. (complete)", false, ct);
        return saved;
    }

    /// <summary>
    /// Asks for the sections missing from a cut-off answer, up to <see cref="MaxContinuations"/> times, adding them to
    /// <paramref name="outlines"/>. Each request carries the outlines so far, so the next ones follow from them. Complete is
    /// true when an answer ended properly; a failed call is returned, with everything read before it kept.
    /// </summary>
    private async Task<(bool Complete, Exception? Failure)> ContinueOutlinesAsync(ILlmChatClient client, LlmConfiguration config,
        IReadOnlyList<LlmMessage> messages, int bookId, List<Section> outlines, List<string> skipped, CancellationToken ct)
    {
        for (var attempt = 0; attempt < MaxContinuations; attempt++)
        {
            var next = outlines.Max(s => s.Number) + 1;
            Logger.LogInformation("[Book {BookId}] PlannerAgent: outlines cut off — continuing from section {Next}.", bookId, next);
            await Notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.outlinesContinue", new { n = next }), false, ct);
            var (raw, failure) = await StreamJsonResponseAsync(client, config,
                [.. messages, LlmMessage.Assistant(OutlinesJson(outlines, [])), LlmMessage.User(Prompts.Current.ContinueOutlines(next))],
                bookId, null, AgentRole.ChaptersAgent, JsonSchemas.ChapterOutlines, ct);
            var added = NewOutlines(bookId, raw, outlines, skipped);
            outlines.AddRange(added);
            if (failure is not null) return (false, failure);
            if (PartialJson.SalvageArrayJson(raw).Complete) return (true, null);
            if (added.Count == 0) return (false, null);   // no progress: another try would end the same way
        }
        return (false, null);
    }

    private const int MaxContinuations = 8;

    /// <summary>Fewer sections than the book's target, and their chapters don't make up for it either.</summary>
    internal static bool IsShort(IReadOnlyList<Section> sections, int target) =>
        sections.Count > 0 && Math.Max(sections.Count, sections.Sum(s => Math.Max(1, s.PlannedChapters))) < target;

    /// <summary>The outlines of a continuation that are not there yet; none when it holds nothing usable ("[]" = the plan was done).</summary>
    internal static List<Section> NewOutlines(int bookId, string raw, IReadOnlyList<Section> have, List<string>? skipped = null)
    {
        try
        {
            var known = have.Select(s => s.Number).ToHashSet();
            return ParseSectionOutlines(bookId, raw, skipped).Where(s => known.Add(s.Number)).ToList();
        }
        catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException) { return []; }
    }

    /// <summary>
    /// Renders the section outlines already saved for this book so a re-run builds on them. Sections with prose are
    /// flagged so the model knows their outline is committed to. Empty when the book has no sections.
    /// </summary>
    private static string BuildExistingBlock(IReadOnlyList<Section> existing, IReadOnlyList<Chapter> chapters)
    {
        if (existing.Count == 0) return string.Empty;

        return Prompts.Current.ExistingChapterOutlines(OutlinesJson(existing, chapters));
    }

    /// <summary>Section outlines as the JSON the planner answers with, their chapter counts and what is written included.</summary>
    private static string OutlinesJson(IReadOnlyList<Section> sections, IReadOnlyList<Chapter> chapters) =>
        SerializeForPrompt(sections.Select(s => new
        {
            number = s.Number,
            title = s.Title,
            outline = s.Outline,
            povCharacter = s.PovCharacter,
            foreshadowingNotes = s.ForeshadowingNotes,
            payoffNotes = s.PayoffNotes,
            mustInclude = ChapterBrief.Items(s.MustInclude),
            innerLine = s.InnerLine,
            keepOut = s.KeepOut,
            storyDate = s.StoryDate,
            chapters = Math.Max(1, chapters.Count == 0 ? s.PlannedChapters : chapters.Count(c => c.SectionId == s.Id)),
            alreadyWritten = chapters.Any(c => c.SectionId == s.Id && !string.IsNullOrWhiteSpace(c.Content)),
        }));

    // ── Section breakdown ───────────────────────────────────────────────────────

    /// <summary>
    /// Divides a section into chapters with one LLM call: the section keeps its overall plan, its first chapter gets
    /// the first chapter's plan, new chapters are added after it, and any further unwritten chapters it had are
    /// archived. Only a section none of whose chapters is written yet can be broken down (a written one is split).
    /// <paramref name="chapterCount"/> null lets the model decide (2-4).
    /// </summary>
    public async Task<IReadOnlyList<Chapter>> BreakDownSectionAsync(int bookId, int sectionId, int? chapterCount, CancellationToken ct)
    {
        var plan = await PlanBreakdownAsync(bookId, sectionId, chapterCount, ct);
        var result = await ApplyBreakdownAsync(bookId, plan.Section, plan.Current, plan.Parts);
        await Notifier.NotifyWorkflowProgressAsync(bookId,
            Texts.T("agents.sectionHasChapters", new { n = plan.Section.Number, count = result.Count }), false, ct);
        if (plan.Unplaced.Count > 0)
            await ReportNoteAsync(bookId, null, AgentRole.ChaptersAgent, UnplacedNote(plan), ct);
        return result;
    }

    /// <summary>A section breakdown before it is saved: the section, its active chapters now, and the planned chapters in order.</summary>
    /// <param name="Unplaced">Agreed details of the section the planner gave to no chapter: they were added to the last one.</param>
    public sealed record BreakdownPlan(Section Section, List<Chapter> Current, List<Chapter> Parts, IReadOnlyList<BriefItem> Unplaced);

    /// <summary>Tells the author which details ended up in the last chapter because the planner placed them nowhere.</summary>
    public static string UnplacedNote(BreakdownPlan plan) =>
        Texts.T("agents.unplacedDetails", new { n = plan.Section.Number, items = ChapterBrief.Text(plan.Unplaced.Select(i => i.Text)) });

    /// <summary>
    /// The LLM call of <see cref="BreakDownSectionAsync"/> without saving anything: the planned chapters (title, outline,
    /// POV, characters, threads, notes) the section would be divided into. The book chat posts them as proposals.
    /// <paramref name="chapterCount"/> null = the section's <see cref="Section.PlannedChapters"/> when above 1, else as
    /// many as its events need (2-4).
    /// </summary>
    public virtual async Task<BreakdownPlan> PlanBreakdownAsync(int bookId, int sectionId, int? chapterCount, CancellationToken ct)
    {
        var book = await Repo.GetByIdAsync(bookId) ?? throw new InvalidOperationException($"Book {bookId} not found.");
        var section = await Repo.GetSectionAsync(bookId, sectionId)
            ?? throw new InvalidOperationException($"Section {sectionId} not found.");
        if (section.IsArchived) throw new InvalidOperationException(Texts.T("agents.sectionArchived", new { n = section.Number }));
        var active = (await Repo.GetChaptersAsync(bookId)).ToList();
        var current = active.Where(c => c.SectionId == sectionId).ToList();
        if (current.Any(c => !string.IsNullOrWhiteSpace(c.Content)))
            throw new InvalidOperationException(
                Texts.T("agents.sectionWritten", new { n = section.Number }));
        // Its new chapters would land between written ones.
        if (active.Where(ChapterOrdering.IsWritten).Select(c => c.SortOrder).DefaultIfEmpty(int.MinValue).Max()
            > current.Select(c => c.SortOrder).DefaultIfEmpty(int.MaxValue).Max())
            throw new InvalidOperationException(Texts.T("content.beforeWritten"));
        // No count given: the section's planned count (the author may have set it), else the planner decides.
        chapterCount ??= section.PlannedChapters > 1 ? section.PlannedChapters : null;

        await ReportRunningAsync(bookId, AgentRole.ChaptersAgent, null, ct);
        await Notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.breakingDown", new { n = section.Number, title = section.Title }), false, ct);

        var (client, config) = await GetChatClientAsync(bookId);
        var bible = await Repo.GetStoryBibleAsync(bookId);
        var characters = await Repo.GetCharacterCardsAsync(bookId);
        var sections = await Repo.GetSectionsAsync(bookId);
        // The open threads, with where each is heading and how long it has been quiet: the section is where to move them.
        var threads = (await Repo.GetPlotThreadsAsync(bookId)).ToList();
        var openThreads = Prompts.Current.OpenThreadsBlock(threads, PlotThreadPace.Of(threads, active, sections));
        var messages = new List<LlmMessage>
        {
            LlmMessage.System(Prompts.Current.SectionBreakdownSystem),
            LlmMessage.User(Prompts.Current.SectionBreakdownUser(book, bible, characters, sections, section,
                chapterCount, await BuildAncestorReferenceAsync(bookId, ct)).TrimEnd() + "\n" + openThreads),
        };
        var (raw, failure) = await StreamJsonResponseAsync(
            client, config, messages, bookId, null, AgentRole.ChaptersAgent, JsonSchemas.SectionBreakdown, ct, forwardToUi: false);
        if (failure is not null) Rethrow(failure);

        var parts = ParseOutlineItems(bookId, NumberedBreakdown(raw), null).Select(i => i.Chapter).ToList();
        foreach (var p in parts) p.MustInclude = ChapterBrief.FromPlanner(p.MustInclude, section.MustInclude);
        if (chapterCount is int n && parts.Count > n) parts = parts.Take(n).ToList();
        return new BreakdownPlan(section, current, parts, PlaceRest(section, parts));
    }

    /// <summary>
    /// Makes sure no agreed detail of the section is lost in its chapters: the ones no chapter got go to the last chapter
    /// and are returned, so the author can move them. The first chapter starts when the section does, and what must stay out
    /// of the section stays out of every chapter.
    /// </summary>
    internal static IReadOnlyList<BriefItem> PlaceRest(Section section, IReadOnlyList<Chapter> parts)
    {
        if (parts.Count == 0) return [];
        if (parts[0].StoryDate.Length == 0) parts[0].StoryDate = section.StoryDate;
        foreach (var p in parts.Where(p => p.KeepOut.Length == 0)) p.KeepOut = section.KeepOut;
        var unplaced = ChapterBrief.Unplaced(section.MustInclude, parts.Select(p => p.MustInclude));
        if (unplaced.Count > 0) parts[^1].MustInclude = ChapterBrief.Append(parts[^1].MustInclude, ChapterBrief.Text(unplaced));
        return unplaced;
    }

    /// <summary>The breakdown's elements numbered 1..N, so the outline parser reads them like planned sections.</summary>
    private static string NumberedBreakdown(string raw)
    {
        using var doc = PlanningParse.OpenArray(raw, "Section breakdown");
        var items = new List<Dictionary<string, System.Text.Json.JsonElement>>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (el.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
            var item = el.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
            item["number"] = System.Text.Json.JsonSerializer.SerializeToElement(items.Count + 1);
            items.Add(item);
        }
        return System.Text.Json.JsonSerializer.Serialize(items);
    }

    /// <summary>
    /// Writes a breakdown: new chapters are added first (so the section, now holding several, keeps its own overall
    /// plan), then the existing chapters get the plans in order, and existing chapters beyond the new count are archived.
    /// </summary>
    private async Task<IReadOnlyList<Chapter>> ApplyBreakdownAsync(int bookId, Section section, List<Chapter> current, List<Chapter> parts)
    {
        var last = current.LastOrDefault();
        for (var i = current.Count; i < parts.Count; i++)
        {
            var chapter = new Chapter { BookId = bookId, SectionId = section.Id, Status = ChapterStatus.Outlined };
            chapter.CopyPlanFrom(ToSection(parts[i]));
            last = await Repo.InsertChapterAsync(chapter, last?.Id, sameSection: last is not null);
        }
        for (var i = 0; i < current.Count && i < parts.Count; i++)
        {
            var chapter = (await Repo.GetChapterAsync(bookId, current[i].Id))!;
            chapter.CopyPlanFrom(ToSection(parts[i]));
            chapter.Status = ChapterStatus.Outlined;
            await Repo.UpdateChapterAsync(chapter);
        }
        foreach (var extra in current.Skip(parts.Count))
            await Repo.ArchiveChapterAsync(bookId, extra.Id);

        var fresh = (await Repo.GetSectionAsync(bookId, section.Id))!;
        fresh.PlannedChapters = parts.Count;
        await Repo.UpdateSectionAsync(fresh);
        var chapters = (await Repo.GetChaptersAsync(bookId)).Where(c => c.SectionId == section.Id).ToList();
        foreach (var c in chapters) await Notifier.NotifyChapterUpdatedAsync(bookId, c.Id);
        return chapters;
    }

    private static Section ToSection(Chapter plan)
    {
        var s = new Section();
        s.CopyPlanFrom(plan);
        return s;
    }

    /// <summary>
    /// A re-plan adds to the author's brief, it never takes from it: agreed details the planner left out of a section are
    /// put back, and an inner line, keep-out or date it left empty stays as it was. What the planner adds is marked as its own.
    /// </summary>
    internal static void KeepBriefs(IEnumerable<Section> planned, IReadOnlyList<Section> existing)
    {
        foreach (var p in planned)
        {
            var old = existing.FirstOrDefault(s => s.Number == p.Number);
            p.MustInclude = ChapterBrief.FromPlanner(p.MustInclude, old?.MustInclude);
            if (old is null) continue;
            p.MustInclude = ChapterBrief.Append(p.MustInclude, ChapterBrief.Text(ChapterBrief.Unplaced(old.MustInclude, [p.MustInclude])));
            if (p.InnerLine.Length == 0) p.InnerLine = old.InnerLine;
            if (p.KeepOut.Length == 0) p.KeepOut = old.KeepOut;
            if (p.StoryDate.Length == 0) p.StoryDate = old.StoryDate;
        }
    }

    /// <summary>
    /// Keeps the outlines that finished streaming before the run failed. They are merged into the
    /// existing chapters by number — never replacing the set — so nothing the author has already seen
    /// is lost, and the phase is deliberately left incomplete so the next run continues from here.
    /// </summary>
    private async Task KeepPartialAsync(int bookId, IReadOnlyList<Section> salvaged, Exception? parseError)
    {
        if (salvaged.Count == 0)
        {
            await ReportErrorAsync(bookId, null, AgentRole.ChaptersAgent,
                parseError is not null
                    ? Texts.T("agents.noOutlinesSaved", new { detail = parseError.Message })
                    : Texts.T("agents.outlinesFailedNothing"));
            return;
        }

        KeepBriefs(salvaged, await Repo.GetSectionsAsync(bookId));
        await Repo.MergeSectionOutlinesAsync(bookId, salvaged);
        var saved = salvaged;

        Logger.LogWarning("[Book {BookId}] PlannerAgent: kept {Count} chapter outline(s) salvaged from the interrupted run.",
            bookId, saved.Count);
        await ReportErrorAsync(bookId, null, AgentRole.ChaptersAgent,
            Texts.T("agents.outlinesInterrupted", new { count = saved.Count }) +
            (parseError is not null ? Texts.T("agents.reason", new { detail = parseError.Message }) : ""));
        await Notifier.NotifyWorkflowProgressAsync(bookId,
            Texts.T("agents.outlinesKeptProgress", new { count = saved.Count }),
            false, CancellationToken.None);
    }

    // JSON Parser

    /// <param name="skipped">Receives one line per rejected element, naming the reason and the offending JSON.</param>
    internal static List<Chapter> ParseChapterOutlines(int bookId, string raw, List<string>? skipped = null) =>
        ParseOutlineItems(bookId, raw, skipped).Select(i => i.Chapter).ToList();

    /// <summary>
    /// The planned sections: each item's plan (as a chapter, its section's one chapter) with the number of chapters the
    /// planner expects the section to need ("chapters", 1 when missing; at most 6).
    /// </summary>
    internal static List<Section> ParseSectionOutlines(int bookId, string raw, List<string>? skipped = null) =>
        ParseOutlineItems(bookId, raw, skipped).Select(i =>
        {
            var section = new Section { BookId = bookId, Number = i.Chapter.Number, PlannedChapters = i.PlannedChapters };
            section.CopyPlanFrom(i.Chapter);
            return section;
        }).ToList();

    private static List<(Chapter Chapter, int PlannedChapters)> ParseOutlineItems(int bookId, string raw, List<string>? skipped)
    {
        // Salvaging keeps every element that finished streaming and drops only a truncated tail,
        // so a response cut short still yields the outlines the author already saw.
        using var doc = PlanningParse.OpenArray(raw, "Chapter outlines");
        var chapters = new List<(Chapter, int)>();
        var skips = skipped ?? [];
        var index = 0;
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            index++;
            // One malformed outline must not cost the author the whole plan — drop it and say why.
            try
            {
                string Get(string k) => LenientJson.Text(el, k);
                string GetArray(string k)
                {
                    if (el.ValueKind != System.Text.Json.JsonValueKind.Object
                        || !el.TryGetProperty(k, out var v)) return "[]";
                    if (v.ValueKind == System.Text.Json.JsonValueKind.Array)
                        return v.GetRawText();
                    return "[]";
                }
                // A list, or the same as text with one detail per line.
                string Details(string k) =>
                    el.ValueKind == System.Text.Json.JsonValueKind.Object && el.TryGetProperty(k, out var v)
                    && v.ValueKind == System.Text.Json.JsonValueKind.Array
                        ? ChapterBrief.Text(v.EnumerateArray().SelectMany(e => ChapterBrief.Items(LenientJson.Text(e).Replace('\n', ' '))))
                        : ChapterBrief.Text(ChapterBrief.Items(Get(k)));
                chapters.Add((new Chapter
                {
                    BookId = bookId,
                    Number = LenientJson.Int(el, "number") ?? chapters.Count + 1,
                    Title = Get("title"),
                    Outline = Get("outline"),
                    PovCharacter = Get("povCharacter"),
                    CharactersInvolvedJson = GetArray("charactersInvolved"),
                    PlotThreadsJson = GetArray("plotThreads"),
                    ForeshadowingNotes = Get("foreshadowingNotes"),
                    PayoffNotes = Get("payoffNotes"),
                    MustInclude = Details("mustInclude"),
                    InnerLine = Get("innerLine").Trim(),
                    KeepOut = Get("keepOut").Trim(),
                    StoryDate = StoryDates.Clean(Get("storyDate")),
                    Status = ChapterStatus.Outlined
                }, Math.Max(LenientJson.Int(el, "chapters") ?? 1, 1)));
            }
            catch (Exception ex)
            {
                skips.Add(PlanningParse.SkipNote("Chapter outline", index, el, ex));
            }
        }
        // An empty result must not be allowed to wipe the book's existing chapters.
        if (chapters.Count == 0)
            throw new FormatException(
                $"Chapter outlines response contained no usable chapter. {PlanningParse.SkipSummary(skips, index, raw)}");
        return chapters;
    }
}
