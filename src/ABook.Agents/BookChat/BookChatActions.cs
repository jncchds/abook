using System.Text.Json;
using ABook.Core.Models;

namespace ABook.Agents;

/// <summary>A conflict with the book's canon the LLM flagged in a reply.</summary>
/// <param name="AcceptedNoteId">Set when the author marked the conflict as intended: the note that records it.</param>
public sealed record ChatConflict(string Description, string Canon, int? Chapter, int? AcceptedNoteId = null)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
    public static List<ChatConflict> ListOf(string json)
    {
        try { return JsonSerializer.Deserialize<List<ChatConflict>>(json, Options) ?? []; }
        catch (JsonException) { return []; }
    }
    public static string Json(IEnumerable<ChatConflict> conflicts) => JsonSerializer.Serialize(conflicts, Options);
}

/// <summary>One action as the LLM wrote it, before it is checked against the book.</summary>
/// <param name="Section">The section the action refers to (Section N), for the section actions and add_chapter.</param>
public sealed record RawChatAction(
    string Type, string Label, int? Chapter, string? Name, IReadOnlyList<KeyValuePair<string, string>> Changes,
    string? Instructions, string? OriginalText, string? ReplacementText, string? Text, string? Option, int? Section = null);

/// <summary>A parsed reply: the message to the author, the conflicts it flags and the changes it proposes.</summary>
public sealed record ParsedChatReply(
    string Message, IReadOnlyList<ChatConflict> Conflicts, IReadOnlyList<RawChatAction> Actions, IReadOnlyList<ChatPartRequest>? Parts = null)
{
    /// <summary>The parts of the book the reply asks to read before answering (two-step replies); empty when none.</summary>
    public IReadOnlyList<ChatPartRequest> Parts { get; init; } = Parts ?? [];
}

/// <summary>A part of the book the chat asks to read in full: one of <see cref="BookChatActions.PartKinds"/>.</summary>
public sealed record ChatPartRequest(string Kind, int? Chapter, string? Name, int? Section = null);

/// <summary>A checked action, resolved against the book — what a <see cref="ChatProposal"/> stores as its payload.</summary>
/// <param name="AfterChapterId">add_chapter / move_chapter: the chapter it goes after (with <paramref name="AtStart"/> false; neither = at the end).</param>
/// <param name="UndoAfterChapterId">move_chapter, set when applied: where it was (after this chapter, or at the start) — for undo.</param>
/// <param name="SectionId">The section actions' section; add_chapter: the section it is added at the end of.</param>
/// <param name="AfterSectionId">add_section / move_section: the section it goes after (with <paramref name="AtStart"/> false; neither = at the end).</param>
/// <param name="UndoAfterSectionId">move_section, set when applied: where it was (after this section, or at the start) — for undo.</param>
public sealed record ChatActionPayload(
    string Type, int? ChapterId, int? ChapterNumber, string? Name, Dictionary<string, string> Changes,
    string? Instructions, string? OriginalText, string? ReplacementText, string? Text,
    int? AfterChapterId = null, bool AtStart = false, int? UndoAfterChapterId = null, bool UndoAtStart = false,
    int? SectionId = null, int? SectionNumber = null, int? AfterSectionId = null, int? UndoAfterSectionId = null)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public string ToJson() => JsonSerializer.Serialize(this, Options);
    public static ChatActionPayload FromJson(string json) =>
        JsonSerializer.Deserialize<ChatActionPayload>(json, Options) ?? throw new InvalidOperationException("Unreadable proposal.");
}

/// <summary>A proposal ready to save: its payload plus how it relates to the rest of the reply.</summary>
public sealed record NormalizedAction(
    ChatActionPayload Payload, string Label, string? Target, int? DependsOnIndex, string? OptionGroup);

/// <summary>The parts of the book the normalizer checks actions against.</summary>
public sealed record BookChatState(
    bool BibleLocked,
    IReadOnlyList<string> Characters,
    IReadOnlyList<string> Threads,
    IReadOnlyList<BookChatChapter> Chapters,
    IReadOnlyList<BookChatNote>? Notes = null,
    IReadOnlyList<BookChatSection>? Sections = null,
    IReadOnlyList<string>? Locations = null,
    IReadOnlyList<StoryChangeLine>? Changes = null)
{
    /// <summary>The state of a book as the chat sees it: active chapters with their sections, notes, cast and threads.</summary>
    public static BookChatState Of(Book book, bool bibleLocked, IEnumerable<CharacterCard> characters, IEnumerable<PlotThread> threads,
        IEnumerable<Chapter> chapters, IEnumerable<Section> sections, IEnumerable<LocationCard>? locations = null,
        IReadOnlyList<StoryChangeLine>? changes = null) => new(
        bibleLocked,
        characters.Select(c => c.Name).ToList(),
        threads.Select(t => t.Name).ToList(),
        chapters.Select(c => new BookChatChapter(c.Id, c.Number, c.Title, c.Content, c.Outline, c.SectionId)).ToList(),
        BookChatNote.Of(book.Clarifications),
        sections.Where(s => !s.IsArchived).Select(s => new BookChatSection(s.Id, s.Number, s.Title, s.PlannedChapters)).ToList(),
        (locations ?? []).Select(l => l.Name).ToList(),
        changes ?? []);
}

/// <summary>An active section as the chat numbers it (Section N).</summary>
public sealed record BookChatSection(int Id, int Number, string Title, int PlannedChapters = 1);

/// <summary>An answered clarification as the chat numbers it (N1, N2 … — <see cref="PromptTemplates.AnsweredClarifications"/>).</summary>
public sealed record BookChatNote(int Id, int Number, string Text)
{
    public static IReadOnlyList<BookChatNote> Of(IEnumerable<Clarification> clarifications) =>
        PromptTemplates.AnsweredClarifications(clarifications).Select((c, i) => new BookChatNote(c.Id, i + 1, c.Answer)).ToList();
}

public sealed record BookChatChapter(int Id, int Number, string Title, string Content, string Outline = "", int? SectionId = null);

/// <summary>
/// The book chat's action catalogue: the JSON schema its replies follow, the parser, and the normalizer that
/// checks each proposed action against the book — resolving chapter numbers and names, keeping only the fields
/// an action may change, and dropping (with a note for the author) whatever cannot be applied.
/// </summary>
public static partial class BookChatActions
{
    public const string UpdatePremise = "update_premise";
    public const string UpdateStoryBible = "update_story_bible";
    public const string UpsertCharacter = "upsert_character";
    public const string ArchiveCharacter = "archive_character";
    public const string UpsertPlotThread = "upsert_plot_thread";
    public const string ArchivePlotThread = "archive_plot_thread";
    public const string UpsertLocation = "upsert_location";
    public const string ArchiveLocation = "archive_location";
    public const string AddChange = "add_change";
    public const string ArchiveChange = "archive_change";
    public const string AddChapter = "add_chapter";
    public const string UpdateChapterOutline = "update_chapter_outline";
    /// <summary>Adds agreed details to a chapter's (or section's) brief, leaving the rest of the plan as it is.</summary>
    public const string AddDetail = "add_detail";
    public const string ArchiveChapter = "archive_chapter";
    public const string MoveChapter = "move_chapter";
    public const string WriteChapter = "write_chapter";
    public const string ReviseChapter = "revise_chapter";
    public const string PatchChapter = "patch_chapter";
    public const string AddNote = "add_note";
    public const string UpdateNote = "update_note";
    public const string ArchiveNote = "archive_note";
    public const string SetPartRequests = "set_part_requests";
    public const string CheckOutline = "check_outline";
    public const string CheckChapter = "check_chapter";
    public const string SummarizeChapter = "summarize_chapter";
    public const string AddSection = "add_section";
    public const string UpdateSectionPlan = "update_section_plan";
    public const string MoveSection = "move_section";
    public const string ArchiveSection = "archive_section";
    public const string WriteSection = "write_section";
    public const string BreakDownSection = "break_down_section";

    /// <summary>Actions only offered before the premise and Story Bible are locked.</summary>
    public static readonly string[] FoundationOnly = [UpdatePremise, UpdateStoryBible];

    public static readonly string[] All =
    [
        UpdatePremise, UpdateStoryBible, UpsertCharacter, ArchiveCharacter, UpsertPlotThread, ArchivePlotThread, UpsertLocation, ArchiveLocation,
        AddChange, ArchiveChange, AddSection, UpdateSectionPlan, MoveSection, ArchiveSection, AddChapter, AddDetail, UpdateChapterOutline, ArchiveChapter,
        MoveChapter, WriteChapter, WriteSection, ReviseChapter, PatchChapter, AddNote, UpdateNote, ArchiveNote,
        SetPartRequests, CheckOutline, CheckChapter, SummarizeChapter, BreakDownSection,
    ];

    /// <summary>Actions that change chapter prose — they run the Writer, the Editor or the patcher.</summary>
    public static readonly string[] ProseActions = [WriteChapter, ReviseChapter, PatchChapter];

    /// <summary>
    /// Actions that re-run a generation step (outline check, chapter check, chapter summary, section breakdown). They
    /// change nothing themselves: what they find is posted as new proposals. They run after every other change of the
    /// batch, can be run again once done, and have nothing to undo.
    /// </summary>
    public static readonly string[] StepActions = [CheckOutline, CheckChapter, SummarizeChapter, BreakDownSection];

    public static bool IsStep(string type) => StepActions.Contains(type);

    /// <summary>
    /// Whether an applied proposal of this type can be undone: not a step, and not write_section — it only queues the
    /// section's chapter writes, which are undone one by one.
    /// </summary>
    public static bool HasUndo(string type) => !IsStep(type) && type != WriteSection;

    /// <summary>
    /// The most chapters a section is recommended to be planned for or broken down into (the prompts say so); any
    /// number from 1 up is accepted.
    /// </summary>
    public const int RecommendedSectionChapters = Section.RecommendedMaxChapters;

    /// <summary>The most actions one reply may propose; the rest are dropped.</summary>
    public const int MaxActions = 8;

    public static IReadOnlyList<string> Available(bool bibleLocked) =>
        bibleLocked ? All.Except(FoundationOnly).ToList() : All;

    public const string PartChapterText = "chapter_text";
    public const string PartChapterPlan = "chapter_plan";
    public const string PartCharacter = "character";
    public const string PartPlotThread = "plot_thread";
    public const string PartLocation = "location";
    public const string PartSectionPlan = "section_plan";
    public const string PartRepeatedPhrases = "repeated_phrases";
    /// <summary>The kinds of part a two-step reply may ask for.</summary>
    public static readonly string[] PartKinds = [PartChapterText, PartChapterPlan, PartSectionPlan, PartCharacter, PartPlotThread, PartLocation, PartRepeatedPhrases];

    /// <summary>
    /// The reply schema for the book's stage: once the bible is locked, bible actions do not exist. With
    /// <paramref name="partRequests"/> (the first step of a two-step reply) it also has the "parts" key.
    /// </summary>
    public static string ReplySchema(bool bibleLocked, bool partRequests = false)
    {
        var types = JsonSerializer.Serialize(Available(bibleLocked));
        var parts = partRequests
            ? $$"""
              ,
                "parts": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "kind": { "type": "string", "enum": {{JsonSerializer.Serialize(PartKinds)}} },
                      "chapter": { "type": ["integer", "null"] },
                      "section": { "type": ["integer", "null"] },
                      "name": { "type": ["string", "null"] }
                    },
                    "required": ["kind", "chapter", "section", "name"],
                    "additionalProperties": false
                  }
                }
              """
            : "";
        var required = partRequests ? "\"message\", \"conflicts\", \"actions\", \"parts\"" : "\"message\", \"conflicts\", \"actions\"";
        return $$"""
            {
              "type": "object",
              "properties": {
                "message": { "type": "string" },
                "conflicts": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "description": { "type": "string" },
                      "canon": { "type": "string" },
                      "chapter": { "type": ["integer", "null"] }
                    },
                    "required": ["description", "canon", "chapter"],
                    "additionalProperties": false
                  }
                },
                "actions": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "type": { "type": "string", "enum": {{types}} },
                      "label": { "type": "string" },
                      "chapter": { "type": ["integer", "null"] },
                      "section": { "type": ["integer", "null"] },
                      "name": { "type": ["string", "null"] },
                      "changes": {
                        "type": "array",
                        "items": {
                          "type": "object",
                          "properties": { "field": { "type": "string" }, "value": { "type": "string" } },
                          "required": ["field", "value"],
                          "additionalProperties": false
                        }
                      },
                      "instructions": { "type": ["string", "null"] },
                      "originalText": { "type": ["string", "null"] },
                      "replacementText": { "type": ["string", "null"] },
                      "text": { "type": ["string", "null"] },
                      "option": { "type": ["string", "null"] }
                    },
                    "required": ["type", "label", "chapter", "section", "name", "changes", "instructions", "originalText", "replacementText", "text", "option"],
                    "additionalProperties": false
                  }
                }{{parts}}
              },
              "required": [{{required}}],
              "additionalProperties": false
            }
            """;
    }

    /// <summary>The fields each action may change (canonical spelling).</summary>
    /// <summary>
    /// A note's scope fields: "kind" (memo, rule, state, style) and its chapter range "from" / "to" (chapter numbers; ""
    /// or 0 = the start / the end of the book).
    /// </summary>
    public static readonly string[] NoteFields = ["kind", "from", "to"];

    public static IReadOnlyList<string> FieldsOf(string type) => type switch
    {
        UpdateStoryBible => BookContentRender.BibleFields,
        UpsertCharacter => BookContentRender.CharacterFields,
        UpsertPlotThread => BookContentRender.ThreadFields,
        UpsertLocation => BookContentRender.LocationFields,
        AddChapter or UpdateChapterOutline => BookContentRender.ChapterFields,
        AddSection or UpdateSectionPlan => BookContentRender.SectionPlanFields,
        MoveChapter or MoveSection => ["after"],
        AddNote or UpdateNote => NoteFields,
        BreakDownSection => [BookContentRender.PlannedChaptersField],
        _ => [],
    };

    // ── Parsing ─────────────────────────────────────────────────────────────────

    /// <summary>Reads a reply. Null when it holds no JSON object with a message — the caller may ask for a repair.</summary>
    public static ParsedChatReply? Parse(string raw)
    {
        JsonDocument doc;
        try { doc = PlanningParse.OpenObject(raw, "Chat reply"); }
        catch (FormatException) { return null; }
        using (doc)
        {
            var root = doc.RootElement;
            if (!root.TryGetProperty("message", out _)) return null;
            var message = LenientJson.Text(root, "message").Trim();

            var conflicts = Items(root, "conflicts")
                .Select(c => new ChatConflict(LenientJson.Text(c, "description").Trim(), LenientJson.Text(c, "canon").Trim(), LenientJson.Int(c, "chapter")))
                .Where(c => c.Description.Length > 0)
                .ToList();

            var actions = Items(root, "actions").Select(a => new RawChatAction(
                LenientJson.Text(a, "type").Trim().ToLowerInvariant(),
                LenientJson.Text(a, "label").Trim(),
                LenientJson.Int(a, "chapter"),
                NullIfBlank(LenientJson.Text(a, "name")),
                Changes(a),
                NullIfBlank(LenientJson.Text(a, "instructions")),
                NullIfEmpty(LenientJson.Text(a, "originalText")),
                a.TryGetProperty("replacementText", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null,
                NullIfBlank(LenientJson.Text(a, "text")),
                NullIfBlank(LenientJson.Text(a, "option"))?.ToUpperInvariant(),
                LenientJson.Int(a, "section"))).ToList();

            var parts = Items(root, "parts")
                .Select(p => p.ValueKind == JsonValueKind.String
                    ? PartFromText(p.GetString() ?? "")
                    : new ChatPartRequest(LenientJson.Text(p, "kind").Trim().ToLowerInvariant(), LenientJson.Int(p, "chapter"),
                        NullIfBlank(LenientJson.Text(p, "name")), LenientJson.Int(p, "section")))
                .Where(p => p.Kind.Length > 0)
                .ToList();

            return new ParsedChatReply(message, conflicts, actions, parts);
        }
    }

    /// <summary>A part asked for as plain text ("chapter_text 3", "character Mara") by a model that ignored the schema.</summary>
    private static ChatPartRequest PartFromText(string text)
    {
        var words = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return new("", null, null);
        var rest = words.Length > 1 ? words[1] : null;
        return int.TryParse(rest, out var n)
            ? new(words[0].ToLowerInvariant(), n, null)
            : new(words[0].ToLowerInvariant(), null, rest);
    }

    /// <summary>
    /// Accepts the schema's [{field, value}] list, and what models write instead: "name" or "key" for "field", list
    /// items that are plain {field: value} objects, and a plain {field: value} object.
    /// </summary>
    private static List<KeyValuePair<string, string>> Changes(JsonElement action)
    {
        if (!action.TryGetProperty("changes", out var c)) return [];
        if (c.ValueKind == JsonValueKind.Object) return Pairs(c).ToList();
        if (c.ValueKind != JsonValueKind.Array) return [];
        return c.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).SelectMany(e =>
        {
            var field = new[] { "field", "name", "key" }.Select(k => LenientJson.Text(e, k).Trim()).FirstOrDefault(f => f.Length > 0);
            return field is not null && e.TryGetProperty("value", out var value)
                ? [KeyValuePair.Create(field, LenientJson.Text(value))]
                : Pairs(e);
        }).Where(kv => kv.Key.Length > 0).ToList();

        static IEnumerable<KeyValuePair<string, string>> Pairs(JsonElement o) =>
            o.EnumerateObject().Select(p => KeyValuePair.Create(p.Name.Trim(), LenientJson.Text(p.Value)));
    }

    private static IEnumerable<JsonElement> Items(JsonElement root, string key) =>
        root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().ToList() : [];

    private static string? NullIfBlank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

    // ── Normalizing ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Checks the reply's actions against the book. Returns the actions that can be proposed, in order, and a
    /// note for each one dropped.
    /// </summary>
    public static (IReadOnlyList<NormalizedAction> Actions, IReadOnlyList<string> Dropped) Normalize(
        IReadOnlyList<RawChatAction> raw, BookChatState state, int maxActions = MaxActions)
    {
        var actions = new List<NormalizedAction>();
        var dropped = new List<string>();
        var chapters = state.Chapters.OrderBy(c => c.Number).ToList();
        var lastNumber = chapters.Count == 0 ? 0 : chapters[^1].Number;
        // Chapters this reply adds at the end: number → index of the add_chapter / add_section action in `actions`.
        var added = new Dictionary<int, int>();
        var sections = (state.Sections ?? []).OrderBy(s => s.Number).ToList();
        var lastSection = sections.Count == 0 ? 0 : sections[^1].Number;
        // Sections this reply adds at the end: number → index of the add_section action in `actions`.
        var addedSections = new Dictionary<int, int>();
        // The section at the end of the book while it is still an existing one: chapters added to it go at the end.
        int? tailSectionId = sections.Count == 0 ? null : sections[^1].Id;
        // New sections this reply adds at the end (by add_section, or by an add_chapter of a section of its own).
        var appendedSections = 0;
        List<BookChatChapter> ChaptersOf(BookChatSection s) => chapters.Where(c => c.SectionId == s.Id).ToList();
        static bool Written(BookChatChapter c) => c.Content.Trim().Length > 0;
        // The last written chapter: nothing may land before it (between written chapters).
        var frontier = chapters.Where(Written).Select(c => c.Number).DefaultIfEmpty(0).Max();
        string? BeforeWritten(int landsAfterNumber) =>
            landsAfterNumber < frontier ? Texts.T("actions.beforeWritten", new { n = frontier }) : null;
        int LastNumberOf(BookChatSection? s) => s is null ? 0 : ChaptersOf(s).Select(c => c.Number).DefaultIfEmpty(0).Max();
        var characters = state.Characters.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var threads = state.Threads.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var locations = (state.Locations ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Chapters listed for a section this reply adds: section number → how many so far. The first one becomes the
        // section's own chapter (the one add_section makes with the section's plan): held here until the next chapter of
        // the section is added — it then depends on that one, so the section, holding two chapters by then, keeps its
        // own overall plan — or until the end of the reply (then it depends on the add_section).
        var newSectionChapters = new Dictionary<int, int>();
        var heldFirst = new Dictionary<int, NormalizedAction>();

        foreach (var (a, i) in raw.Select((a, i) => (a, i + 1)))
        {
            if (actions.Count >= maxActions) { dropped.Add(Texts.T("actions.tooMany", new { i, type = a.Type, max = maxActions })); continue; }
            var error = Check(a, i);
            if (error is not null) dropped.Add($"#{i} {(a.Label.Length > 0 ? a.Label : a.Type)}: {error}");
        }
        foreach (var (sectionNumber, first) in heldFirst.ToList())
            EmitFirst(sectionNumber, first, addedSections[sectionNumber]);
        return (actions, dropped);

        void EmitFirst(int sectionNumber, NormalizedAction first, int dependsOn)
        {
            heldFirst.Remove(sectionNumber);
            added[first.Payload.ChapterNumber!.Value] = actions.Count;
            actions.Add(first with { DependsOnIndex = dependsOn });
        }

        string? Check(RawChatAction a, int index)
        {
            if (!All.Contains(a.Type)) return Texts.T("actions.unknown", new { type = a.Type });
            if (state.BibleLocked && FoundationOnly.Contains(a.Type))
                return Texts.T("actions.locked");

            var (changes, unknown) = Fields(a);
            if (a.Type is AddChapter or AddSection) PlanFromText(a, changes);
            string? group = a.Option is { Length: > 0 } o ? o[..Math.Min(o.Length, 20)] : null;
            NormalizedAction Make(ChatActionPayload p, string label, string? target, int? dependsOn = null) =>
                new(p, a.Label.Length > 0 ? a.Label : label, target, dependsOn, group);
            string UnknownNote() =>
                unknown.Count > 0 ? Texts.T("actions.ignoredFields", new { fields = string.Join(", ", unknown) })
                : a.Changes.Count == 0 ? Texts.T("actions.changesEmpty") : "";

            switch (a.Type)
            {
                case UpdatePremise:
                    if (a.Text is null) return Texts.T("actions.noPremise");
                    actions.Add(Make(Payload(a.Type, text: a.Text), Texts.T("actions.updatePremise"), BookContentService.PremiseTarget));
                    return null;

                case UpdateStoryBible:
                    if (changes.Count == 0) return Texts.T("actions.noBibleFields") + UnknownNote();
                    actions.Add(Make(Payload(a.Type, changes: changes), Texts.T("actions.updateBible"), BookContentService.BibleTarget));
                    return null;

                case UpsertCharacter or UpsertPlotThread:
                {
                    if (a.Name is null) return Texts.T("actions.noName");
                    var isCharacter = a.Type == UpsertCharacter;
                    var known = (isCharacter ? characters : threads).TryGetValue(a.Name, out var existing);
                    var name = known ? existing! : a.Name;
                    if (known && changes.Count == 0) return Texts.T("actions.nothingToChange") + UnknownNote();
                    (isCharacter ? characters : threads).Add(name);
                    actions.Add(Make(Payload(a.Type, name: name, changes: changes),
                        Texts.T(isCharacter ? (known ? "actions.updateCharacter" : "actions.addCharacter") : (known ? "actions.updateThread" : "actions.addThread"), new { name }),
                        isCharacter ? BookContentService.CharacterTarget(name) : BookContentService.ThreadTarget(name)));
                    return null;
                }

                case ArchiveCharacter or ArchivePlotThread:
                {
                    if (a.Name is null) return Texts.T("actions.noName");
                    var isCharacter = a.Type == ArchiveCharacter;
                    if (!(isCharacter ? characters : threads).TryGetValue(a.Name, out var name))
                        return Texts.T(isCharacter ? "actions.noCharacter" : "actions.noThread", new { name = a.Name });
                    actions.Add(Make(Payload(a.Type, name: name), Texts.T(isCharacter ? "actions.archiveCharacter" : "actions.archiveThread", new { name }),
                        isCharacter ? BookContentService.CharacterTarget(name) : BookContentService.ThreadTarget(name)));
                    return null;
                }

                case UpsertLocation:
                {
                    if (a.Name is null) return Texts.T("actions.noName");
                    var known = locations.TryGetValue(a.Name, out var existing);
                    var name = known ? existing! : a.Name;
                    if (known && changes.Count == 0) return Texts.T("actions.nothingToChange") + UnknownNote();
                    locations.Add(name);
                    actions.Add(Make(Payload(a.Type, name: name, changes: changes),
                        Texts.T(known ? "actions.updateLocation" : "actions.addLocation", new { name }), BookContentService.LocationTarget(name)));
                    return null;
                }

                case ArchiveLocation:
                {
                    if (a.Name is null) return Texts.T("actions.noName");
                    if (!locations.TryGetValue(a.Name, out var name)) return Texts.T("actions.noLocation", new { name = a.Name });
                    actions.Add(Make(Payload(a.Type, name: name), Texts.T("actions.archiveLocation", new { name }), BookContentService.LocationTarget(name)));
                    return null;
                }

                // A lasting change to a character or a location, from an existing chapter on.
                case AddChange:
                {
                    if (a.Name is null) return Texts.T("actions.noName");
                    string name;
                    bool isLocation;
                    if (characters.TryGetValue(a.Name, out var character)) (name, isLocation) = (character, false);
                    else if (locations.TryGetValue(a.Name, out var place)) (name, isLocation) = (place, true);
                    else return Texts.T("actions.noChangeSubject", new { name = a.Name });
                    var from = a.Chapter is int n ? chapters.FirstOrDefault(c => c.Number == n) : null;
                    if (from is null) return Texts.T("actions.noChangeChapter");
                    if ((a.Text ?? a.Instructions)?.Trim() is not { Length: > 0 } text) return Texts.T("actions.noChangeText");
                    actions.Add(Make(Payload(a.Type, chapterId: from.Id, number: from.Number, name: name, text: text,
                            changes: new() { [ChangeKindField] = isLocation ? ChangeKindLocation : ChangeKindCharacter }),
                        Texts.T("actions.addChange", new { name, n = from.Number }), BookContentService.ChangeTarget));
                    return null;
                }

                case ArchiveChange:
                {
                    var reference = a.Name ?? a.Text;
                    var number = reference is null ? null : BookContentRender.Number(reference.Trim().TrimStart('T', 't', '[').TrimEnd(']'));
                    if (number is null) return Texts.T("actions.noChangeNumber");
                    var change = (state.Changes ?? []).FirstOrDefault(c => c.Number == number);
                    if (change is null) return Texts.T("actions.noChange", new { n = number });
                    actions.Add(Make(Payload(a.Type, name: $"T{number}"), Texts.T("actions.archiveChange", new { n = number, name = change.Subject }),
                        BookContentService.ChangeIdTarget(change.Id)));
                    return null;
                }

                // At the end of Section N: a chapter number of its own only when that is the end of the book.
                case AddChapter when a.Section is int sectionNumber:
                {
                    if (!changes.ContainsKey("title") && !changes.ContainsKey("outline")) return Texts.T("actions.noTitleOutline") + UnknownNote();
                    var title = changes.GetValueOrDefault("title", "").Trim();
                    var titlePart = title.Length > 0 ? $": {title}" : "";
                    if (addedSections.TryGetValue(sectionNumber, out var sectionIndex))
                    {
                        // A section this reply adds: its chapters go at its end while it is the last section added.
                        if (sectionNumber != lastSection + appendedSections)
                            return Texts.T("actions.sectionAddedNotLast", new { n = sectionNumber });
                        var count = newSectionChapters.GetValueOrDefault(sectionNumber);
                        newSectionChapters[sectionNumber] = count + 1;
                        if (count == 0)
                        {
                            // The first: the section's own chapter, given this plan instead of the section's.
                            var own = actions[sectionIndex].Payload.ChapterNumber!.Value;
                            heldFirst[sectionNumber] = Make(Payload(UpdateChapterOutline, number: own, changes: changes) with { SectionNumber = sectionNumber },
                                Texts.T("actions.firstChapterOfNewSection", new { number = own, n = sectionNumber, title = titlePart }), null);
                            return null;
                        }
                        var number = lastNumber + added.Count + 1;
                        added[number] = actions.Count;
                        actions.Add(Make(Payload(a.Type, number: number, changes: changes) with { SectionNumber = sectionNumber },
                            Texts.T("actions.addChapterToSection", new { number, n = sectionNumber, title = titlePart }), null, sectionIndex));
                        if (heldFirst.TryGetValue(sectionNumber, out var first)) EmitFirst(sectionNumber, first, actions.Count - 1);
                        return null;
                    }
                    var section = sections.FirstOrDefault(s => s.Number == sectionNumber);
                    if (section is null) return Texts.T("actions.noSection", new { n = sectionNumber });
                    if (section.Id == tailSectionId)
                    {
                        var number = lastNumber + added.Count + 1;
                        added[number] = actions.Count;
                        actions.Add(Make(Payload(a.Type, number: number, changes: changes) with { SectionId = section.Id, SectionNumber = sectionNumber },
                            Texts.T("actions.addChapterToSection", new { number, n = sectionNumber, title = titlePart }), null));
                        return null;
                    }
                    // Mid-book: later chapters move down, so it cannot be referred to by number in the same reply.
                    var lastOfSection = ChaptersOf(section).LastOrDefault();
                    if (BeforeWritten(lastOfSection?.Number ?? 0) is { } beforeWritten) return beforeWritten;
                    actions.Add(Make(Payload(a.Type, number: (lastOfSection?.Number ?? 0) + 1, changes: changes) with { SectionId = section.Id, SectionNumber = sectionNumber },
                        Texts.T("actions.addChapterEndOfSection", new { n = sectionNumber, title = titlePart }), null));
                    return null;
                }

                // "chapter" past the last one (or null) = at the end, as before.
                case AddChapter when a.Chapter is int anchor && anchor >= 0 && anchor < lastNumber:
                {
                    // Inserted after chapter `anchor` (0 = at the start): later chapters move down. It cannot be
                    // referred to by number in the same reply — its Write card comes once it is applied.
                    if (!changes.ContainsKey("title") && !changes.ContainsKey("outline")) return Texts.T("actions.noTitleOutline") + UnknownNote();
                    var after = anchor == 0 ? null : chapters.FirstOrDefault(c => c.Number == anchor);
                    if (anchor != 0 && after is null) return Texts.T("actions.noChapterToInsertAfter", new { n = anchor });
                    if (BeforeWritten(anchor) is { } beforeWritten) return beforeWritten;
                    var title = changes.GetValueOrDefault("title", "").Trim();
                    actions.Add(Make(Payload(a.Type, number: anchor + 1, changes: changes) with { AfterChapterId = after?.Id, AtStart = after is null },
                        (anchor == 0 ? Texts.T("actions.insertChapterStart") : Texts.T("actions.insertChapterAfter", new { n = anchor })) + (title.Length > 0 ? $": {title}" : ""),
                        null));
                    return null;
                }

                case AddChapter:
                {
                    if (!changes.ContainsKey("title") && !changes.ContainsKey("outline")) return Texts.T("actions.noTitleOutline") + UnknownNote();
                    var number = lastNumber + added.Count + 1;
                    added[number] = actions.Count;
                    // It goes in a section of its own at the end.
                    appendedSections++;
                    tailSectionId = null;
                    var title = changes.GetValueOrDefault("title", "").Trim();
                    actions.Add(Make(Payload(a.Type, number: number, changes: changes),
                        title.Length > 0 ? $"Add Chapter {number}: {title}" : $"Add Chapter {number}", null));
                    return null;
                }

                case AddSection:
                {
                    if (!changes.ContainsKey("title") && !changes.ContainsKey("outline")) return Texts.T("actions.noTitleOutlinePlan") + UnknownNote();
                    if (PlannedError(changes, 1) is { } error) return error;
                    var title = changes.GetValueOrDefault("title", "").Trim();
                    var planned = BookContentRender.Number(changes.GetValueOrDefault(BookContentRender.PlannedChaptersField)) ?? 1;
                    var detail = (planned > 1 ? Texts.T("actions.plannedChapters", new { count = planned }) : "") + (title.Length > 0 ? $": {title}" : "");
                    if (a.Section is int anchor && anchor >= 0 && anchor < lastSection)
                    {
                        // Inserted after Section `anchor` (0 = at the start); like an inserted chapter, it cannot be
                        // referred to by number in the same reply.
                        var after = anchor == 0 ? null : sections.FirstOrDefault(s => s.Number == anchor);
                        if (anchor != 0 && after is null) return Texts.T("actions.noSectionToInsertAfter", new { n = anchor });
                        if (BeforeWritten(LastNumberOf(after)) is { } beforeWritten) return beforeWritten;
                        actions.Add(Make(Payload(a.Type, changes: changes) with { SectionNumber = anchor + 1, AfterSectionId = after?.Id, AtStart = after is null },
                            (anchor == 0 ? Texts.T("actions.insertSectionStart") : Texts.T("actions.insertSectionAfter", new { n = anchor })) + detail, null));
                        return null;
                    }
                    var number = lastSection + appendedSections + 1;
                    var chapterNumber = lastNumber + added.Count + 1;
                    addedSections[number] = actions.Count;
                    added[chapterNumber] = actions.Count;
                    appendedSections++;
                    tailSectionId = null;
                    actions.Add(Make(Payload(a.Type, number: chapterNumber, changes: changes) with { SectionNumber = number },
                        $"Add Section {number}" + detail, null));
                    return null;
                }

                case UpdateSectionPlan or MoveSection or ArchiveSection or WriteSection or BreakDownSection:
                {
                    if (a.Section is not int number) return Texts.T("actions.noSectionNumber");
                    // Either the reply lists the section's chapters or the planner divides it: both would replace each other.
                    if (a.Type == BreakDownSection && raw.Any(r => r.Type == AddChapter && r.Section == number
                                                                   && (r.Option is null || a.Option is null || r.Option == a.Option)))
                        return Texts.T("actions.breakdownHasChapters", new { n = number });
                    var section = sections.FirstOrDefault(s => s.Number == number);
                    if (section is null)
                    {
                        if (a.Type == BreakDownSection && addedSections.TryGetValue(number, out var addIndex))
                        {
                            if (PlannedError(changes, 2) is { } addedError) return addedError;
                            actions.Add(Make(Payload(a.Type, changes: changes) with { SectionNumber = number },
                                BreakDownLabel(number, changes), null, addIndex));
                            return null;
                        }
                        return addedSections.ContainsKey(number)
                            ? Texts.T("actions.sectionPlanSameReply", new { n = number })
                            : Texts.T("actions.noSection", new { n = number });
                    }
                    var own = ChaptersOf(section);
                    var written = own.Where(Written).ToList();
                    var target = BookContentService.SectionTarget(section.Id);
                    ChatActionPayload SectionPayload(Dictionary<string, string>? fields = null) =>
                        Payload(a.Type, changes: fields) with { SectionId = section.Id, SectionNumber = number };
                    switch (a.Type)
                    {
                        case UpdateSectionPlan:
                            if (changes.Count == 0) return Texts.T("actions.noPlanFields") + UnknownNote();
                            if (PlannedError(changes, 1) is { } planError) return planError;
                            actions.Add(Make(SectionPayload(changes), Texts.T("actions.updateSectionPlan", new { n = number }), target));
                            return null;
                        case MoveSection:
                        {
                            if (written.Count > 0) return Texts.T("actions.sectionWrittenMove", new { n = number });
                            var afterText = changes.GetValueOrDefault("after")?.Trim();
                            if (BookContentRender.Number(afterText) is null && afterText != "0")
                                return Texts.T("actions.noAfterSection") + UnknownNote();
                            var to = BookContentRender.Number(afterText) ?? 0;
                            var afterSection = to == 0 ? null : sections.FirstOrDefault(s => s.Number == to);
                            if (to != 0 && afterSection is null) return Texts.T("actions.noSectionToMoveAfter", new { n = to });
                            if (to == number || to == number - 1) return Texts.T("actions.sectionAlreadyThere", new { n = number });
                            if (BeforeWritten(LastNumberOf(afterSection)) is { } movedBeforeWritten) return movedBeforeWritten;
                            actions.Add(Make(SectionPayload() with { AfterSectionId = afterSection?.Id, AtStart = afterSection is null },
                                to == 0 ? Texts.T("actions.moveSectionStart", new { n = number }) : Texts.T("actions.moveSectionAfter", new { n = number, to }), target));
                            return null;
                        }
                        case ArchiveSection:
                            if (written.Count > 0) return Texts.T("actions.sectionWrittenRemove", new { n = number });
                            actions.Add(Make(SectionPayload(),
                                $"Remove Section {number}: {section.Title}" + (own.Count > 1 ? $" ({own.Count} chapters)" : ""), target));
                            return null;
                        case WriteSection:
                        {
                            var unwritten = own.Where(c => !Written(c)).ToList();
                            if (unwritten.Count == 0) return Texts.T("actions.sectionAllWritten", new { n = number });
                            if (own.Count == 1 && section.PlannedChapters > 1)
                                return Texts.T("actions.sectionNeedsBreakdown", new { n = number, count = section.PlannedChapters });
                            var list = string.Join("\n", unwritten.Select(c => $"Chapter {c.Number}: {c.Title}"));
                            actions.Add(Make(SectionPayload() with { Instructions = a.Instructions, Text = list },
                                unwritten.Count == 1
                                    ? Texts.T("actions.writeSectionOne", new { n = number, chapter = unwritten[0].Number })
                                    : Texts.T("actions.writeSectionMany", new { n = number, chapters = string.Join(", ", unwritten.Select(c => c.Number)) }),
                                null));
                            return null;
                        }
                        default: // BreakDownSection — a step: no target
                            if (written.Count > 0)
                                return Texts.T("actions.sectionNoBreakdown", new { n = number });
                            // Its new chapters would go before written ones.
                            if (BeforeWritten(LastNumberOf(section)) is { } beforeWritten) return beforeWritten;
                            if (PlannedError(changes, 2) is { } countError) return countError;
                            if (!changes.ContainsKey(BookContentRender.PlannedChaptersField) && section.PlannedChapters > 1)
                                changes[BookContentRender.PlannedChaptersField] = section.PlannedChapters.ToString();
                            actions.Add(Make(SectionPayload(changes), BreakDownLabel(number, changes), null));
                            return null;
                    }
                }

                // Agreed details for a brief: they are added to it, so several replies can each add their own.
                case AddDetail:
                {
                    var details = ChapterBrief.Text(ChapterBrief.Items(a.Text ?? a.Instructions));
                    if (details.Length == 0) return Texts.T("actions.noDetailText");
                    if (a.Chapter is int number)
                    {
                        var label = Texts.T("actions.addDetail", new { n = number });
                        if (chapters.FirstOrDefault(c => c.Number == number) is { } chapter)
                            actions.Add(Make(Payload(a.Type, chapter.Id, number, text: details), label, BookContentService.DetailTarget));
                        else if (added.TryGetValue(number, out var addIndex))
                            actions.Add(Make(Payload(a.Type, number: number, text: details), label, BookContentService.DetailTarget, addIndex));
                        else return Texts.T("actions.noChapter", new { n = number });
                        return null;
                    }
                    if (a.Section is not int sectionNumber) return Texts.T("actions.noChapterNumber");
                    if (sections.FirstOrDefault(s => s.Number == sectionNumber) is not { } section)
                        return Texts.T("actions.noSection", new { n = sectionNumber });
                    actions.Add(Make(Payload(a.Type, text: details) with { SectionId = section.Id, SectionNumber = sectionNumber },
                        Texts.T("actions.addSectionDetail", new { n = sectionNumber }), BookContentService.DetailTarget));
                    return null;
                }

                case UpdateChapterOutline or ArchiveChapter or MoveChapter or WriteChapter or ReviseChapter or PatchChapter
                    or CheckOutline or CheckChapter or SummarizeChapter:
                {
                    if (a.Chapter is not int number) return Texts.T("actions.noChapterNumber");
                    var chapter = chapters.FirstOrDefault(c => c.Number == number);
                    if (chapter is null)
                    {
                        if (added.TryGetValue(number, out var addIndex) && a.Type is WriteChapter or CheckOutline)
                        {
                            actions.Add(Make(Payload(a.Type, number: number, instructions: a.Instructions),
                                a.Type == WriteChapter ? Texts.T("actions.writeChapter", new { n = number }) : Texts.T("actions.checkOutline", new { n = number }),
                                null, addIndex));
                            return null;
                        }
                        return added.ContainsKey(number)
                            ? Texts.T("actions.chapterOutlineSameReply", new { n = number })
                            : Texts.T("actions.noChapter", new { n = number });
                    }
                    var hasProse = chapter.Content.Trim().Length > 0;
                    switch (a.Type)
                    {
                        case UpdateChapterOutline:
                            if (changes.Count == 0) return Texts.T("actions.noOutlineFields") + UnknownNote();
                            actions.Add(Make(Payload(a.Type, chapter.Id, number, changes: changes),
                                Texts.T("actions.updateOutline", new { n = number }), BookContentService.ChapterTarget(chapter.Id)));
                            return null;
                        case ArchiveChapter:
                            if (hasProse && (number != lastNumber || added.Count > 0))
                                return Texts.T("actions.onlyLastRemovable", new { n = number, last = lastNumber });
                            actions.Add(Make(Payload(a.Type, chapter.Id, number),
                                $"Remove Chapter {number}: {chapter.Title}", BookContentService.ChapterTarget(chapter.Id)));
                            return null;
                        case MoveChapter:
                        {
                            if (hasProse) return Texts.T("actions.chapterWrittenMove", new { n = number });
                            var afterText = changes.GetValueOrDefault("after")?.Trim();
                            if (BookContentRender.Number(afterText) is null && afterText != "0")
                                return Texts.T("actions.noAfterChapter") + UnknownNote();
                            var target = BookContentRender.Number(afterText) ?? 0;
                            var afterChapter = target == 0 ? null : chapters.FirstOrDefault(c => c.Number == target);
                            if (target != 0 && afterChapter is null) return Texts.T("actions.noChapterToMoveAfter", new { n = target });
                            if (target == number || target == number - 1) return Texts.T("actions.chapterAlreadyThere", new { n = number });
                            if (BeforeWritten(target) is { } beforeWritten) return beforeWritten;
                            actions.Add(Make(Payload(a.Type, chapter.Id, number) with { AfterChapterId = afterChapter?.Id, AtStart = afterChapter is null },
                                target == 0 ? Texts.T("actions.moveChapterStart", new { n = number }) : Texts.T("actions.moveChapterAfter", new { n = number, to = target }),
                                BookContentService.ChapterTarget(chapter.Id)));
                            return null;
                        }
                        case WriteChapter:
                            actions.Add(Make(Payload(a.Type, chapter.Id, number, instructions: a.Instructions),
                                hasProse ? Texts.T("actions.rewriteChapter", new { n = number }) : Texts.T("actions.writeChapter", new { n = number }),
                                BookContentService.ProseTarget(chapter.Id)));
                            return null;
                        case ReviseChapter:
                            if (!hasProse) return Texts.T("actions.notWrittenFirst", new { n = number });
                            if (a.Instructions is null) return Texts.T("actions.noInstructions");
                            actions.Add(Make(Payload(a.Type, chapter.Id, number, instructions: a.Instructions),
                                $"Revise Chapter {number}", BookContentService.ProseTarget(chapter.Id)));
                            return null;
                        // Steps have no target: they change nothing, so they never supersede or block a change.
                        case CheckOutline:
                            if (chapter.Outline.Trim().Length == 0) return Texts.T("actions.noOutline", new { n = number });
                            actions.Add(Make(Payload(a.Type, chapter.Id, number),
                                Texts.T("actions.checkOutline", new { n = number }), null));
                            return null;
                        case CheckChapter:
                            if (!hasProse) return Texts.T("actions.notWrittenCheckOutline", new { n = number });
                            actions.Add(Make(Payload(a.Type, chapter.Id, number),
                                Texts.T("actions.runCheck", new { n = number }), null));
                            return null;
                        case SummarizeChapter:
                            if (!hasProse) return Texts.T("actions.notWritten", new { n = number });
                            actions.Add(Make(Payload(a.Type, chapter.Id, number),
                                $"Re-summarize Chapter {number}", null));
                            return null;
                        default: // PatchChapter
                            if (!hasProse) return Texts.T("actions.notWritten", new { n = number });
                            if (a.OriginalText is null) return Texts.T("actions.noTextToReplace");
                            var match = EditorAgent.FindPatchLocation(chapter.Content,
                                new CheckerIssue("continuity", "", "", a.OriginalText, a.ReplacementText ?? "", null));
                            if (match.Offset < 0) return Texts.T("actions.textNotFound", new { n = number, reason = match.Reason });
                            actions.Add(Make(Payload(a.Type, chapter.Id, number, originalText: a.OriginalText, replacementText: a.ReplacementText ?? ""),
                                Texts.T("actions.editPassage", new { n = number }), BookContentService.ProseTarget(chapter.Id)));
                            return null;
                    }
                }

                case AddNote:
                {
                    if ((a.Text ?? a.Instructions) is not string note) return Texts.T("actions.noNoteText");
                    if (NoteScopeOf(changes) is { Error: { } scopeError }) return scopeError;
                    actions.Add(Make(Payload(a.Type, text: note, changes: NoteScopeOf(changes).Scope?.ToChanges()), "Note a decision", BookContentService.NoteTarget));
                    return null;
                }

                case UpdateNote or ArchiveNote:
                {
                    var notes = state.Notes ?? [];
                    var reference = a.Name ?? a.Chapter?.ToString();
                    var number = reference is null ? null : BookContentRender.Number(reference.TrimStart('N', 'n', '[').TrimEnd(']'));
                    if (number is null) return Texts.T("actions.noNoteNumber");
                    var target = notes.FirstOrDefault(n => n.Number == number);
                    if (target is null) return Texts.T("actions.noNote", new { n = number });
                    if (a.Type == ArchiveNote)
                    {
                        actions.Add(Make(Payload(a.Type, name: $"N{number}"), Texts.T("actions.archiveNote", new { n = number }), BookContentService.NoteIdTarget(target.Id)));
                        return null;
                    }
                    var (scope, error) = NoteScopeOf(changes);
                    if (error is not null) return error;
                    var text = a.Text ?? a.Instructions;
                    if (text is null && scope is null) return Texts.T("actions.noNewNoteText");
                    if (scope is null && text!.Trim() == target.Text.Trim()) return Texts.T("actions.noteSame", new { n = number });
                    actions.Add(Make(Payload(a.Type, name: $"N{number}", text: text, changes: scope?.ToChanges()),
                        Texts.T("actions.updateNote", new { n = number }), BookContentService.NoteIdTarget(target.Id)));
                    return null;
                }

                case SetPartRequests:
                {
                    if (OnOff(a.Text ?? a.Instructions) is not bool on) return Texts.T("actions.onOff");
                    actions.Add(Make(Payload(a.Type, text: on ? "on" : "off"),
                        on ? Texts.T("actions.partRequestsOn") : Texts.T("actions.partRequestsOff"),
                        BookContentService.PartRequestsTarget));
                    return null;
                }
            }
            return Texts.T("actions.unknown", new { type = a.Type });
        }

        // A note's "kind" / "from" / "to" as a scope with chapter ids (chapters may move before it is applied).
        (NoteScope? Scope, string? Error) NoteScopeOf(Dictionary<string, string> fields)
        {
            ClarificationKind? kind = null;
            if (fields.TryGetValue("kind", out var k) && k.Trim().Length > 0)
            {
                if (!Enum.TryParse<ClarificationKind>(k.Trim(), true, out var parsed) || int.TryParse(k, out _))
                    return (null, Texts.T("actions.noteKind", new { kind = k }));
                kind = parsed;
            }
            var hasRange = fields.ContainsKey("from") || fields.ContainsKey("to");
            int? Bound(string key, out string? err)
            {
                err = null;
                if (!fields.TryGetValue(key, out var v) || v.Trim() is "" or "0" or "start" or "end") return null;
                var n = BookContentRender.Number(v);
                var chapter = n is null ? null : chapters.FirstOrDefault(c => c.Number == n);
                if (chapter is null) err = Texts.T("actions.noChapter", new { n = v.Trim() });
                return chapter?.Id;
            }
            var from = Bound("from", out var fromError);
            var to = Bound("to", out var toError);
            if ((fromError ?? toError) is { } e) return (null, e);
            if (from is int f && to is int t
                && chapters.FindIndex(c => c.Id == f) > chapters.FindIndex(c => c.Id == t)) (from, to) = (to, from);
            var scope = new NoteScope(kind, hasRange, from, to);
            return (scope.IsEmpty ? null : scope, null);
        }

        (Dictionary<string, string> Known, List<string> Unknown) Fields(RawChatAction a)
        {
            var allowed = FieldsOf(a.Type);
            var known = new Dictionary<string, string>();
            var unknown = new List<string>();
            foreach (var (field, value) in a.Changes)
            {
                var canonical = allowed.FirstOrDefault(f => f.Equals(field, StringComparison.OrdinalIgnoreCase));
                if (canonical is null) unknown.Add(field);
                else known[canonical] = value;
            }
            return (known, unknown);
        }
    }

    /// <summary>
    /// A new chapter's or section's plan given outside "changes" — models sometimes leave "changes" empty and put the
    /// plan in "text" or "instructions": that becomes the outline, and the label (without a "Section 2:" lead) the title.
    /// </summary>
    private static void PlanFromText(RawChatAction a, Dictionary<string, string> changes)
    {
        if (changes.ContainsKey("title") || changes.ContainsKey("outline")) return;
        if ((a.Text ?? a.Instructions) is not { } plan) return;
        changes["outline"] = plan;
        var title = LabelLead().Replace(a.Label, "").Trim();
        if (title.Length > 0) changes["title"] = title;
    }

    /// <summary>"Section 2: ", "Секція 2 — ", "Add Chapter 5: " — what a label puts before the title.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^[^:—–\d]{0,40}\d+\s*[:.—–-]\s*")]
    private static partial System.Text.RegularExpressions.Regex LabelLead();

    /// <summary>
    /// Checks the "chapters" field (how many chapters a section is planned for), when given: a number from
    /// <paramref name="min"/> up (no upper limit: <see cref="RecommendedSectionChapters"/> is only advised), rewritten
    /// as plain digits. Accepts the number in words around it ("4 chapters") and a range ("3-4", taken as its top).
    /// Null when it is fine.
    /// </summary>
    private static string? PlannedError(Dictionary<string, string> changes, int min)
    {
        if (!changes.TryGetValue(BookContentRender.PlannedChaptersField, out var value)) return null;
        var numbers = System.Text.RegularExpressions.Regex.Matches(value, @"\d+")
            .Select(m => int.TryParse(m.Value, out var x) ? x : 0).ToList();
        var n = numbers.Count is 1 or 2 ? numbers.Max() : 0;
        if (n >= min)
        {
            changes[BookContentRender.PlannedChaptersField] = n.ToString();
            return null;
        }
        return Texts.T("actions.chaptersRange", new { min, value = Clip(value, 30) });
    }

    private static string Clip(string s, int max) => s.Length <= max ? s.Trim() : s[..max].Trim() + "…";

    private static string BreakDownLabel(int section, IReadOnlyDictionary<string, string> changes) =>
        changes.TryGetValue(BookContentRender.PlannedChaptersField, out var n)
            ? Texts.T("actions.breakDownInto", new { n = section, count = n })
            : Texts.T("actions.breakDown", new { n = section });

    /// <summary>add_change: which kind of subject "name" is, in the payload's changes.</summary>
    public const string ChangeKindField = "kind";
    public const string ChangeKindCharacter = "character";
    public const string ChangeKindLocation = "location";

    /// <summary>"on"/"off" and the usual synonyms; null when it is neither.</summary>
    public static bool? OnOff(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "on" or "true" or "yes" or "enable" or "enabled" or "1" => true,
        "off" or "false" or "no" or "disable" or "disabled" or "0" => false,
        _ => null,
    };

    private static ChatActionPayload Payload(
        string type, int? chapterId = null, int? number = null, string? name = null, Dictionary<string, string>? changes = null,
        string? instructions = null, string? originalText = null, string? replacementText = null, string? text = null) =>
        new(type, chapterId, number, name, changes ?? [], instructions, originalText, replacementText, text);
}
