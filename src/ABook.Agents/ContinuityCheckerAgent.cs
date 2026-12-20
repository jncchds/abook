using System.Text.Json;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using ABook.Core.Text;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>An outline check: the contradictions found (null when none) and the outline rewritten to resolve them.</summary>
public sealed record OutlineCheck(string? Issues, string? FixedOutline);

public partial class ContinuityCheckerAgent : AgentBase
{
    public ContinuityCheckerAgent(
        IBookRepository repo,
        ILlmProviderFactory llmFactory,
        IVectorStoreService vectorStore,
        IBookNotifier notifier,
        AgentRunStateService stateService,
        ILoggerFactory loggerFactory)
        : base(repo, llmFactory, vectorStore, notifier, stateService, loggerFactory) { }

    /// <summary>
    /// Pre-write two-step check: detects outline contradictions in a single chapter against
    /// established facts (CharacterCards, PlotThreads, prior chapter synopses), then
    /// automatically fixes the outline if issues are found.
    /// Never blocks the workflow — always returns so writing can proceed.
    /// </summary>
    public async Task PreWriteCheckAndFixAsync(int bookId, int chapterId, CancellationToken ct = default)
    {
        var check = await CheckOutlineAsync(bookId, chapterId, ct);
        if (check.FixedOutline is not { } fixedOutline) return;

        var chapter = await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
        var originalOutline = chapter.Outline;
        await SaveOutlineAsync(bookId, chapterId, fixedOutline, ct);

        // Persist a SystemNote so the correction is visible in the chat panel
        await Repo.AddMessageAsync(new AgentMessage
        {
            BookId = bookId,
            ChapterId = chapterId,
            AgentRole = AgentRole.ContinuityChecker,
            MessageType = MessageType.SystemNote,
            Content = Texts.T("agents.outlineAutoCorrected", new { n = chapter.Number, issues = check.Issues, outline = originalOutline }),
            IsResolved = true
        });
    }

    /// <summary>Saves an unwritten chapter's corrected outline; a section of one chapter sharing its plan takes it too.</summary>
    private async Task SaveOutlineAsync(int bookId, int chapterId, string outline, CancellationToken ct)
    {
        var chapter = await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
        // A section of one chapter sharing its plan takes the fix too (else the writer would get the old outline as
        // the section's plan).
        var section = chapter.SectionId is int sid ? await Repo.GetSectionAsync(bookId, sid) : null;
        var sectionFollows = section is not null && section.HasPlanOf(chapter)
            && (await Repo.GetChaptersAsync(bookId)).Count(c => c.SectionId == section.Id) == 1;
        chapter.Outline = outline;
        await Repo.UpdateChapterAsync(chapter);
        if (sectionFollows)
        {
            section!.Outline = outline;
            await Repo.UpdateSectionAsync(section);
        }
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
    }

    /// <summary>
    /// Checks one chapter's outline against the established facts (world rules, its characters and threads, the
    /// chapters before it) and, when it contradicts them, writes a corrected outline. Saves nothing — the caller
    /// decides what to do with the result. <see cref="OutlineCheck.Issues"/> is null when none were found.
    /// </summary>
    public async Task<OutlineCheck> CheckOutlineAsync(int bookId, int chapterId, CancellationToken ct = default)
    {
        var book = await Repo.GetByIdAsync(bookId)
            ?? throw new InvalidOperationException($"Book {bookId} not found.");
        var chapter = EnsureNotArchived(await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));

        await ReportRunningAsync(bookId, AgentRole.ContinuityChecker, chapterId, ct);

        var (client, config) = await GetChatClientAsync(bookId);
        // The outline must keep the author's rules for this chapter and fit how things stand. The brief comes along so
        // that a fix keeps every detail of it.
        var (cast, _) = await ChapterCastAsync(bookId, chapter);
        var establishedFacts = await SeriesBlockAsync(bookId, ct)
                               + await BuildEstablishedFactsAsync(bookId, chapter)
                               + await StoryTimeBlockAsync(bookId, chapter, cast)
                               + Prompts.Current.ChapterNotesBlock(await ChapterNotesAsync(book, chapter))
                               + Prompts.Current.BriefBlock(chapter);

        // ── Step 1: Detect ────────────────────────────────────────────────────
        var detectHistory = new List<LlmMessage>
        {
            LlmMessage.System(Prompts.Current.PreWriteDetectSystem(book)),
            LlmMessage.User(Prompts.Current.PreWriteDetectUser(establishedFacts, chapter)),
        };

        var detectResponse = (await StreamResponseAsync(client, config, detectHistory, bookId, chapterId, AgentRole.ContinuityChecker, ct,
            forwardToUi: false)).Trim();

        if (detectResponse.Length == 0
            || detectResponse.StartsWith(PromptTemplates.PreWriteNoIssuesMarker, StringComparison.OrdinalIgnoreCase))
        {
            await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.ContinuityChecker, RunStates.Done, chapterId, ct);
            return new OutlineCheck(null, null);
        }

        // ── Step 2: Fix ───────────────────────────────────────────────────────
        var fixHistory = new List<LlmMessage>
        {
            LlmMessage.System(Prompts.Current.PreWriteFixSystem(book)),
            LlmMessage.User(Prompts.Current.PreWriteFixUser(establishedFacts, chapter, detectResponse)),
        };

        var fixedOutline = (await StreamResponseAsync(client, config, fixHistory, bookId, chapterId, AgentRole.ContinuityChecker, ct,
            forwardToUi: false)).Trim();

        await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.ContinuityChecker, RunStates.Done, chapterId, ct);
        return new OutlineCheck(detectResponse, fixedOutline.Length > 0 ? fixedOutline : null);
    }

    /// <summary>
    /// Checks quality (continuity + style). When <paramref name="chapterId"/> is provided, only
    /// reports issues introduced by that chapter. When null, performs a full manuscript review.
    /// Returns a structured <see cref="CheckerResult"/> so the Editor can fix precise issues.
    /// The result is also saved as a formatted SystemNote for the chat panel.
    /// </summary>
    /// <param name="alsoCheck">What the chapter was just revised for; the check also reports whatever of it is still not done.</param>
    public async Task<CheckerResult> CheckAsync(int bookId, int? chapterId = null, CancellationToken ct = default, string? alsoCheck = null)
    {
        var book = await Repo.GetByIdWithActiveDetailsAsync(bookId)
            ?? throw new InvalidOperationException($"Book {bookId} not found.");

        await ReportRunningAsync(bookId, AgentRole.ContinuityChecker, chapterId, ct);

        var (client, config) = await GetChatClientAsync(bookId);
        var doneChapters = book.Chapters.Where(c => c.Status == ChapterStatus.Done || c.Status == ChapterStatus.Review).ToList();

        if (doneChapters.Count == 0)
        {
            await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.ContinuityChecker, RunStates.Done, chapterId, ct);
            return new CheckerResult(false, [], Texts.T("agents.noChaptersToReview"));
        }

        var currentChapter = chapterId.HasValue
            ? doneChapters.FirstOrDefault(c => c.Id == chapterId.Value)
            : null;
        var previousChapters = currentChapter != null
            ? doneChapters.Where(c => c.Number < currentChapter.Number).ToList()
            : doneChapters;
        var chaptersToSummarise = currentChapter != null
            ? doneChapters.Where(c => c.Number <= currentChapter.Number).ToList()
            : doneChapters;

        // Structured context from planning artifacts (also returns the bible to avoid a second fetch)
        var (structuredContext, bible) = await BuildStructuredContextAsync(bookId, currentChapter);

        // RAG passages
        var ragContext = string.Empty;
        {
            var ragParts = new List<string>();
            foreach (var q in RagQueries.Checker)
            {
                // A chapter is checked against what came before it (and itself); the whole-book check sees everything.
                var part = await GetRagContextAsync(bookId, q, 4, LlmFactory, config, chapterId, ct,
                    currentChapter is null ? null : currentChapter.SortOrder + 1);
                if (!string.IsNullOrWhiteSpace(part)) ragParts.Add(part);
            }
            if (ragParts.Count > 0)
                ragContext = PromptTemplates.JoinRagGroups(ragParts);
        }

        // A chapter is checked against the author's notes for it: its rules, state and style (memos come with the premise).
        var notes = currentChapter != null ? await ChapterNotesAsync(book, currentChapter) : null;
        if (notes is not null)
        {
            structuredContext += Prompts.Current.ChapterNotesBlock(notes) + Prompts.Current.VoiceBlock(notes);
            if (notes.Rules.Count > 0) structuredContext += "\n" + Prompts.Current.CheckerRulesInstruction + "\n";
        }
        structuredContext += await SeriesBlockAsync(bookId, ct);
        // A chapter is also checked against the state it starts from, the story's time and its own brief. These go with the
        // request, not the system prompt, so a book with its own checker prompt gets them too.
        var briefItems = currentChapter is null ? [] : ChapterBrief.Lines(currentChapter.MustInclude);
        if (currentChapter != null)
        {
            structuredContext += await StoryStateBlockAsync(bookId, currentChapter)
                                 + await StoryTimeBlockAsync(bookId, currentChapter, await Repo.GetCharacterCardsAsync(bookId))
                                 + "\n" + Prompts.Current.CheckerCharacterRule + "\n"
                                 + Prompts.Current.BriefBlock(currentChapter);
            if (currentChapter.MustInclude.Trim().Length + currentChapter.KeepOut.Trim().Length > 0)
                structuredContext += "\n" + Prompts.Current.CheckerBriefRule + "\n";
            if (!string.IsNullOrWhiteSpace(alsoCheck)) structuredContext += "\n" + Prompts.Current.CheckerAlsoCheck(alsoCheck.Trim()) + "\n";
        }

        // The wordings this chapter shares with the rest of the book, counted: repetitions to vary.
        if (currentChapter != null)
        {
            var repeated = PhraseLedger.In(currentChapter.Content, (await RepetitionAsync(bookId, currentChapter, includeChapter: true)).Phrases);
            if (repeated.Count > 0)
                ragContext += $"\n\n{Prompts.Current.EditorRagPhrasesHeading}\n{Prompts.Current.RepeatedPhraseLines(repeated)}";
        }

        string systemPrompt;
        if (!string.IsNullOrWhiteSpace(book.ContinuityCheckerSystemPrompt))
            systemPrompt = InterpolateSystemPrompt(book.ContinuityCheckerSystemPrompt, book, bible, notes: notes);
        else if (currentChapter != null)
            systemPrompt = InterpolateSystemPrompt(DefaultPrompts.ContinuityCheckerPerChapter, book, bible, notes: notes)
                + Prompts.Current.CheckerPerChapterFocus(currentChapter);
        else
            systemPrompt = InterpolateSystemPrompt(DefaultPrompts.ContinuityCheckerFull, book, bible);

        var userMessage = currentChapter != null
            ? Prompts.Current.CheckerChapterUser(currentChapter, previousChapters, structuredContext, ragContext)
            : Prompts.Current.CheckerFullUser(chaptersToSummarise, structuredContext, ragContext);

        var messages = new List<LlmMessage>
        {
            LlmMessage.System(systemPrompt),
            LlmMessage.User(userMessage),
        };

        var responseJson = await StreamResponseAsync(client, config, messages, bookId, (int?)null, AgentRole.ContinuityChecker, ct,
            jsonSchema: CheckerResultDto.JsonSchema, forwardToUi: false);

        // Parse structured JSON result; gracefully degrade on parse failure
        CheckerResult result;
        try
        {
            var json = ExtractJson(responseJson, '{', '}');
            var dto = System.Text.Json.JsonSerializer.Deserialize<CheckerResultDto>(json, _jsonOptions);
            var issues = dto?.Issues?.Select(i => new CheckerIssue(
                i.Type ?? "continuity",
                i.Description ?? string.Empty,
                i.ProposedFix ?? string.Empty,
                i.OriginalText ?? string.Empty,
                i.ReplacementText ?? string.Empty,
                i.Position,
                i.Location,
                i.Problem,
                i.CanonicalFact,
                i.SuggestedRewrite,
                CheckerIssue.SeverityOf(i.Severity))).ToArray() ?? [];
            result = WithBrief(new CheckerResult(dto?.HasIssues ?? false, issues, dto?.Summary ?? string.Empty), briefItems,
                dto?.Brief?.Select(b => new BriefCheck(b.Item ?? "", b.Status ?? "", b.Evidence ?? "")).ToList() ?? [],
                currentChapter?.Content ?? "");
        }
        catch
        {
            Logger.LogWarning("[Book {BookId}] Checker response was not valid JSON — treating as issues found.", bookId);
            result = new CheckerResult(true, [], Texts.T("agents.checkerUnparsed", new { raw = responseJson.Trim() }));
        }

        // Persist formatted report so it is readable in the chat panel
        await Repo.AddMessageAsync(new AgentMessage
        {
            BookId = bookId,
            ChapterId = chapterId,
            AgentRole = AgentRole.ContinuityChecker,
            MessageType = MessageType.SystemNote,
            Content = FormatCheckerReport(result),
            IsResolved = false
        });

        await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.ContinuityChecker, RunStates.Done, chapterId, ct);
        return result;
    }

    /// <summary>
    /// Adds how the chapter covers its brief: one entry per agreed detail (matched by its text, else by its place in the
    /// answer), and a rewrite issue for each detail that is missing or only touched on — blocking, except that a detail of the
    /// planner's only has to be there somehow (touched on is minor for it). A detail the model calls
    /// present counts only as touched on when its quote is not in the chapter; one it did not answer for is left unchecked.
    /// </summary>
    internal static CheckerResult WithBrief(CheckerResult result, IReadOnlyList<BriefItem> items, IReadOnlyList<BriefCheck> answers, string content)
    {
        if (items.Count == 0 || answers.Count == 0) return result;
        static string Key(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        var text = Key(content);
        // A quote may leave words out ("The umbrella was yellow… a rib had snapped"): each piece has to be in the chapter.
        bool Quoted(string quote) =>
            quote.Split(["...", "…"], StringSplitOptions.None).Select(Key).Where(k => k.Length > 0).ToList() is { Count: > 0 } pieces
            && pieces.All(text.Contains);
        var checks = new List<BriefCheck>();
        for (var i = 0; i < items.Count; i++)
        {
            var answer = answers.FirstOrDefault(a => Key(a.Item).Length > 0 && Key(a.Item) == Key(items[i].Text))
                         ?? (answers.Count == items.Count ? answers[i] : null);
            var status = answer?.Status.Trim().ToLowerInvariant();
            if (status is not (BriefCheck.Present or BriefCheck.Weak or BriefCheck.Missing)) continue;
            if (status == BriefCheck.Present && !Quoted(answer!.Evidence))
                status = BriefCheck.Unconfirmed;
            checks.Add(new BriefCheck(items[i].Text, status, answer!.Evidence, items[i].Planned));
        }
        var gaps = checks.Where(c => c.Status is BriefCheck.Missing or BriefCheck.Weak).Select(c =>
        {
            var problem = c.Status == BriefCheck.Missing ? Prompts.Current.BriefMissing(c.Item) : Prompts.Current.BriefWeak(c.Item);
            return new CheckerIssue("rewrite", problem, "", "", "", SuggestedRewrite: Prompts.Current.BriefFixHint,
                Severity: c.Planned && c.Status == BriefCheck.Weak ? CheckerIssue.Minor : CheckerIssue.Blocking);
        }).ToArray();
        return result with { HasIssues = result.HasIssues || gaps.Length > 0, Issues = [.. result.Issues, .. gaps], Brief = checks };
    }

    internal static string FormatCheckerReport(CheckerResult result)
    {
        var sb = new System.Text.StringBuilder();
        var types = new[] { "continuity", "grammar", "repetition", "style", "rewrite" };
        var grouped = types.Select(t => (t, items: result.Issues.Where(i => i.Type == t).ToArray())).Where(g => g.items.Length > 0).ToList();

        sb.AppendLine(result.HasIssues ? Texts.T("agents.checker.issuesFound", new { count = result.Issues.Length }) : Texts.T("agents.checker.noIssues"));
        if (!string.IsNullOrWhiteSpace(result.Summary))
            sb.AppendLine($"\n{result.Summary}");
        if (result.Brief.Count > 0)
        {
            sb.AppendLine("\n### " + Texts.T("agents.checker.brief",
                new { done = result.Brief.Count(b => b.Status is BriefCheck.Present or BriefCheck.Unconfirmed), count = result.Brief.Count }));
            foreach (var b in result.Brief)
                sb.AppendLine($"- {b.Mark} {b.Item}" + (b.Planned ? $" ({Texts.T("agents.checker.briefPlanned")})" : "") +
                              (b.Status == BriefCheck.Present ? "" : $" — {Texts.T($"agents.checker.briefStatus.{b.Status}")}"));
        }

        foreach (var (typeName, items) in grouped)
        {
            sb.AppendLine("\n### " + Texts.T("agents.checker.typeHeader", new { type = Texts.T($"agents.editor.type.{typeName}"), count = items.Length }));
            for (int n = 0; n < items.Length; n++)
            {
                var issue = items[n];
                if (issue.Type == "rewrite")
                {
                    var locationHint = !string.IsNullOrWhiteSpace(issue.Location)
                        ? Texts.T("agents.checker.rewriteIn", new { location = issue.Location })
                        : string.Empty;
                    sb.AppendLine($"{n + 1}. **{Texts.T("agents.checker.rewrite")}{locationHint}**{MinorMark(issue)}: {issue.Description}");
                    if (!string.IsNullOrWhiteSpace(issue.Problem))
                        sb.AppendLine($"   {Texts.T("agents.checker.problem")}: {issue.Problem}");
                    if (!string.IsNullOrWhiteSpace(issue.CanonicalFact))
                        sb.AppendLine($"   {Texts.T("agents.checker.canonicalFact")}: {issue.CanonicalFact}");
                }
                else
                {
                    var lineHint = issue.Position.HasValue ? Texts.T("agents.checker.onLine", new { n = issue.Position.Value }) : string.Empty;
                    sb.AppendLine($"{n + 1}. **{Texts.T($"agents.editor.type.{issue.Type}")}{lineHint}**{MinorMark(issue)}: {issue.Description}");
                    if (!string.IsNullOrWhiteSpace(issue.OriginalText))
                        sb.Append($"   {Texts.T("agents.editor.original")}: `{EscapeMarkdown(issue.OriginalText)}`\n");
                }
            }
        }

        return sb.ToString().Trim();
    }

    private static string MinorMark(CheckerIssue issue) => issue.IsMinor ? " " + Texts.T("agents.checker.minor") : "";


    private static readonly System.Text.Json.JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
    };

    /// <summary>DTO for deserializing the ContinuityChecker JSON response.</summary>
    private sealed class CheckerIssueDto
    {
        public string Type { get; set; } = "continuity";
        public string Description { get; set; } = string.Empty;
        public string ProposedFix { get; set; } = string.Empty;
        public string OriginalText { get; set; } = string.Empty;
        public string ReplacementText { get; set; } = string.Empty;
        public int? Position { get; set; }
        public string? Location { get; set; }
        public string? Problem { get; set; }
        public string? CanonicalFact { get; set; }
        public string? SuggestedRewrite { get; set; }
        public string? Severity { get; set; }
    }

    private sealed class BriefCheckDto
    {
        public string? Item { get; set; }
        public string? Status { get; set; }
        public string? Evidence { get; set; }
    }

    /// <summary>DTO for deserializing the ContinuityChecker JSON response.</summary>
    private sealed class CheckerResultDto
    {
        public BriefCheckDto[]? Brief { get; set; }
        public bool HasIssues { get; set; }
        public CheckerIssueDto[] Issues { get; set; } = [];
        public string Summary { get; set; } = string.Empty;

        public static readonly string JsonSchema = """
            {
              "type": "object",
              "properties": {
                "hasIssues": { "type": "boolean" },
                "issues": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "type": { "type": "string", "enum": ["continuity", "grammar", "repetition", "style", "rewrite"] },
                      "description": { "type": "string" },
                      "proposedFix": { "type": "string" },
                      "originalText": { "type": "string" },
                      "replacementText": { "type": "string" },
                      "position": { "type": ["integer", "null"], "minimum": 1 },
                      "location": { "type": ["string", "null"] },
                      "problem": { "type": ["string", "null"] },
                      "canonicalFact": { "type": ["string", "null"] },
                      "suggestedRewrite": { "type": ["string", "null"] },
                      "severity": { "type": "string", "enum": ["blocking", "minor"] }
                    },
                    "required": ["type", "description", "proposedFix", "originalText", "replacementText", "severity"],
                    "additionalProperties": false
                  }
                },
                "brief": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "item": { "type": "string" },
                      "status": { "type": "string", "enum": ["present", "weak", "missing"] },
                      "evidence": { "type": "string" }
                    },
                    "required": ["item", "status", "evidence"],
                    "additionalProperties": false
                  }
                },
                "summary": { "type": "string" }
              },
              "required": ["hasIssues", "issues", "brief", "summary"],
              "additionalProperties": false
            }
            """;
    }


    // ── Private Helpers ───────────────────────────────────────────────────────

    /// <summary>
    /// Builds a compact "established facts" block for a specific chapter's pre-write check:
    /// relevant CharacterCards + PlotThreads + synopses of prior done chapters.
    /// </summary>
    private async Task<string> BuildEstablishedFactsAsync(int bookId, Chapter chapter)
    {
        var bible = await Repo.GetStoryBibleAsync(bookId);

        var allCards = await Repo.GetCharacterCardsAsync(bookId);
        var names = ParseNameList(chapter.CharactersInvolvedJson);
        var cards = names.Count > 0
            ? allCards.Where(c => names.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).ToList()
            : allCards.ToList();

        var allThreads = await Repo.GetPlotThreadsAsync(bookId);
        var threadNames = ParseNameList(chapter.PlotThreadsJson);
        var threads = threadNames.Count > 0
            ? allThreads.Where(t => threadNames.Contains(t.Name, StringComparer.OrdinalIgnoreCase)).ToList()
            : allThreads.ToList();

        // Synopses of done/review chapters before this one
        var priorChapters = (await Repo.GetChaptersAsync(bookId))
            .Where(c => c.Number < chapter.Number
                && (c.Status == ChapterStatus.Done || c.Status == ChapterStatus.Review))
            .OrderBy(c => c.Number)
            .ToList();

        var locations = await ChapterLocationsAsync(bookId, chapter);
        return Prompts.Current.EstablishedFacts(bible, cards, threads, priorChapters, locations) +
               await ChangesAtAsync(bookId, chapter, cards.Select(c => c.Name).Concat(locations.Select(l => l.Name))) +
               await StoryStateBlockAsync(bookId, chapter);
    }

    /// <summary>
    /// Builds the full structured context block for the complete CheckAsync (Story Bible + all characters + all threads).
    /// Returns both the formatted context string and the fetched StoryBible to avoid a second DB round-trip.
    /// </summary>
    private async Task<(string context, StoryBible? bible)> BuildStructuredContextAsync(int bookId, Chapter? chapter)
    {
        var bible = await Repo.GetStoryBibleAsync(bookId);
        var cards = (await Repo.GetCharacterCardsAsync(bookId)).ToList();
        var threads = (await Repo.GetPlotThreadsAsync(bookId)).ToList();
        // Every location: its rules are canon wherever a scene takes place there.
        // How characters and places have changed: at the chapter checked, or every change for the whole book —
        // a chapter showing the state before a change is no contradiction.
        var changes = chapter is not null
            ? await ChangesAtAsync(bookId, chapter)
            : Prompts.Current.DigestChanges(await ChangeLinesAsync(bookId));
        return (Prompts.Current.CheckerStructuredContext(bible, cards, threads, await Repo.GetLocationsAsync(bookId)) + changes, bible);
    }
}
