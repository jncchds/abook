using System.Text;
using ABook.Core.Localization;
using ABook.Core.Models;
using ABook.Core.Text;

namespace ABook.Agents;

// ─────────────────────────────────────────────────────────────────────────────
// Single home for every piece of text sent to an LLM (and for the RAG search queries).
//   • PromptPlaceholders — tokens usable in per-book system prompt overrides
//   • Prompts            — picks the prompt set for a book's language (Prompts.Current during a run)
//   • PromptTemplates    — the English prompt set: default system prompts, fixed system prompts,
//                          user-message templates and context blocks, RAG queries. Each other language
//                          is a subclass in Prompts/ that overrides the text (anything it leaves out
//                          stays English).
//   • DefaultPrompts / RagQueries — shortcuts to the current set's overridable prompts and queries
// Agents gather data and call into these; they must not build prompt text themselves.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Placeholder tokens supported in every agent system prompt.
/// Use these in per-book prompt overrides; they are substituted with live book (and optionally
/// Story Bible) data immediately before each LLM call.
/// </summary>
public static class PromptPlaceholders
{
    // ── Book-level ─────────────────────────────────────────────────────────────
    /// <summary>Book title.</summary>
    public const string Title = "{TITLE}";

    /// <summary>Book genre (e.g. "Fantasy", "Thriller").</summary>
    public const string Genre = "{GENRE}";

    /// <summary>Full book premise / plot summary.</summary>
    public const string Premise = "{PREMISE}";

    /// <summary>Target number of chapters.</summary>
    public const string ChapterCount = "{CHAPTER_COUNT}";

    /// <summary>The book's language (e.g. "English", "French"): everything that goes into the book is written in it.</summary>
    public const string Language = "{LANGUAGE}";

    /// <summary>
    /// The author's language (their UI language): what the agents say to the author — findings, notes, questions —
    /// is written in it. Named in the prompt set's own language.
    /// </summary>
    public const string AuthorLanguage = "{AUTHOR_LANGUAGE}";

    // ── Story Bible (available once Phase 1 is complete) ──────────────────────
    /// <summary>Setting description from the Story Bible.</summary>
    public const string Setting = "{SETTING}";

    /// <summary>Comma-separated themes from the Story Bible.</summary>
    public const string Themes = "{THEMES}";

    /// <summary>Tone and style notes from the Story Bible.</summary>
    public const string Tone = "{TONE}";

    /// <summary>World rules / magic system / internal logic from the Story Bible.</summary>
    public const string WorldRules = "{WORLD_RULES}";

    // ── Cross-chapter context (resolved per-call, not from Book entity) ──────────
    /// <summary>
    /// Compact numbered list of all prior chapter synopses (Number · Title — Outline).
    /// Used by Writer and Editor to avoid re-introducing or restating established content.
    /// Resolved by agents that pass the value to <c>InterpolateSystemPrompt</c>.
    /// </summary>
    public const string ChapterSynopses = "{CHAPTER_SYNOPSES}";

    /// <summary>
    /// The visual style set in the image-generation settings (LLM configuration or preset).
    /// Resolved by the illustration planner.
    /// </summary>
    public const string VisualStyle = "{VISUAL_STYLE}";

    /// <summary>
    /// Whether the image model applies negative prompts at the configured CFG (Z-Image Turbo at CFG 1.0
    /// ignores them). Resolved by the illustration planner.
    /// </summary>
    public const string NegativePrompts = "{NEGATIVE_PROMPTS}";
}

/// <summary>
/// The prompt sets, one per supported language (<see cref="SupportedLanguages"/>), and the one in use.
/// A book whose language has no set gets the English one. To add a language: subclass
/// <see cref="PromptTemplates"/> in Prompts/ and add it to <see cref="Sets"/>.
/// </summary>
public static class Prompts
{
    public static readonly PromptTemplates English = new();

    private static readonly IReadOnlyDictionary<string, PromptTemplates> Sets = new Dictionary<string, PromptTemplates>
    {
        [SupportedLanguages.English.Code] = English,
        [SupportedLanguages.Ukrainian.Code] = new UkrainianPrompts(),
        [SupportedLanguages.Russian.Code] = new RussianPrompts(),
        [SupportedLanguages.Polish.Code] = new PolishPrompts(),
        [SupportedLanguages.German.Code] = new GermanPrompts(),
    };

    private sealed record PromptScope(PromptTemplates Set, SupportedLanguage Author);

    private static readonly AsyncLocal<PromptScope?> Scope = new();

    /// <summary>The set for a book's (free-form) language: its translation when abook has one, otherwise English.</summary>
    public static PromptTemplates For(string? language) =>
        SupportedLanguages.Find(language) is { } l && Sets.TryGetValue(l.Code, out var set) ? set : English;

    /// <summary>Whether prompts are translated into this language (otherwise the English ones are used).</summary>
    public static bool IsTranslated(string? language) =>
        SupportedLanguages.Find(language) is { } l && Sets.ContainsKey(l.Code);

    /// <summary>The set in use in this async flow — the run's book language (see <see cref="Use"/>), English outside one.</summary>
    public static PromptTemplates Current => Scope.Value?.Set ?? English;

    /// <summary>The language the agents speak to the author in during this async flow (see <see cref="Use"/>) — also the
    /// language of abook's own texts (<see cref="Texts.Current"/>).</summary>
    public static SupportedLanguage Author => Scope.Value?.Author ?? Texts.Current;

    /// <summary>The author's language for a book: the owner's UI language, else the book's language when supported, else English.</summary>
    public static SupportedLanguage AuthorFor(string? bookLanguage, string? authorLanguage) =>
        SupportedLanguages.AuthorLanguage(bookLanguage, authorLanguage);

    /// <summary>
    /// Makes the set for the book's <paramref name="language"/> current for this async flow until disposed, with the
    /// author spoken to in <paramref name="authorLanguage"/> (see <see cref="AuthorFor"/>) — abook's own texts
    /// (<see cref="Texts"/>) follow the author too.
    /// </summary>
    public static IDisposable Use(string? language, string? authorLanguage = null)
    {
        var previous = Scope.Value;
        var author = AuthorFor(language, authorLanguage);
        Scope.Value = new PromptScope(For(language), author);
        var texts = Texts.Use(author);
        return new Restore(previous, texts);
    }

    private sealed class Restore(PromptScope? previous, IDisposable texts) : IDisposable
    {
        public void Dispose() { texts.Dispose(); Scope.Value = previous; }
    }
}

/// <summary>
/// Default system prompt templates for every agent, in the current prompt language (<see cref="Prompts.Current"/>).
/// All prompts use <see cref="PromptPlaceholders"/> tokens which are substituted
/// at runtime via <c>AgentBase.InterpolateSystemPrompt</c>.
/// </summary>
public static class DefaultPrompts
{
    public static string StoryBible => Prompts.Current.StoryBibleSystem;
    public static string Characters => Prompts.Current.CharactersSystem;
    public static string PlotThreads => Prompts.Current.PlotThreadsSystem;
    public static string ChapterOutlines => Prompts.Current.ChapterOutlinesSystem;
    public static string Writer => Prompts.Current.WriterSystemDefault;
    public static string Illustrator => Prompts.Current.IllustratorSystem;
    public static string Editor => Prompts.Current.EditorSystem;
    public static string ContinuityCheckerPerChapter => Prompts.Current.CheckerPerChapterSystem;
    public static string ContinuityCheckerFull => Prompts.Current.CheckerFullSystem;
}

/// <summary>Embedding search queries used to retrieve prior-chapter passages (RAG), in the current prompt language.</summary>
public static class RagQueries
{
    public static string Characters(IReadOnlyList<string> characterNames) => Prompts.Current.RagCharacters(characterNames);
    public static string Locations(string outline) => Prompts.Current.RagLocations(outline);
    public static string Threads(IReadOnlyList<string> threadNames, string outline) => Prompts.Current.RagThreads(threadNames, outline);
    /// <summary>Queries the quality checker runs to find passages that commonly hold contradictions.</summary>
    public static IReadOnlyList<string> Checker => Prompts.Current.RagChecker;
}

/// <summary>
/// The English prompt set: every text sent to an LLM. Static members are language-neutral (limits, formatting);
/// virtual members are text, which a language subclass overrides. Methods take already-loaded data and only format it.
/// Parsed reply markers ("None", <see cref="PreWriteNoIssuesMarker"/>, "## Editorial Notes") and JSON keys and enum
/// values stay English in every language.
/// </summary>
public partial class PromptTemplates
{
    // ══ Language ═══════════════════════════════════════════════════════════════

    /// <summary>The code of the language this set is written in (a <see cref="SupportedLanguages"/> code).</summary>
    public virtual string Code => SupportedLanguages.English.Code;

    /// <summary>The author's language (<see cref="Prompts.Author"/>), named in this set's language.</summary>
    public string AuthorLanguage => Prompts.Author.NameIn(SupportedLanguages.Find(Code));

    // ══ Labels shared by the templates ═════════════════════════════════════════

    public virtual string TitleLabel => "Title";
    public virtual string BookTitleLabel => "Book title";
    public virtual string GenreLabel => "Genre";
    public virtual string PremiseLabel => "Premise";
    public virtual string TargetChaptersLabel => "Target chapters";
    public virtual string TargetSectionsLabel => "Target section count (parts of the story, most told in one chapter)";
    public virtual string StoryBibleLabel => "Story Bible";
    public virtual string SettingLabel => "Setting";
    public virtual string TimePeriodLabel => "Time period";
    public virtual string ThemesLabel => "Themes";
    public virtual string ToneLabel => "Tone & style";
    public virtual string WorldRulesLabel => "World rules";
    public virtual string CharactersLabel => "Characters";
    public virtual string PlotThreadsLabel => "Plot Threads";
    public virtual string AppearanceLabel => "Appearance";
    public virtual string PersonalityLabel => "Personality";
    public virtual string BackstoryLabel => "Backstory";
    public virtual string GoalLabel => "Goal/motivation";
    public virtual string ArcLabel => "Arc";
    public virtual string NotesLabel => "Notes";
    public virtual string OutlineLabel => "Outline";
    public virtual string PovLabel => "Point of view";
    public virtual string NoneYet => "(none yet)";
    public virtual string NoneLabel => "(none)";
    public virtual string Chapter(int number) => $"Chapter {number}";
    public virtual string ChapterShort(int number) => $"Ch.{number}";
    public virtual string Section(int number) => $"Section {number}";
    /// <summary>The word a model may start a chapter with as a heading ("Chapter 3"), which the writer's output is stripped of.</summary>
    public virtual string ChapterHeadingWord => "chapter";

    // ══ Default (overridable) system prompts ═══════════════════════════════════

    public virtual string StoryBibleSystem =>
        $"""
        You are a world-building expert. Your task is to create a Story Bible for a book project.
        Return a JSON object with these exact fields:
          "settingDescription" (string), "timePeriod" (string), "themes" (string, comma-separated list),
          "toneAndStyle" (string), "worldRules" (string), "notes" (string).
        All string values in the JSON must be written in {PromptPlaceholders.Language}.
        IMPORTANT: Output ONLY the raw JSON object. Do not wrap it in another object or array.
        Do not include any text, explanation, or markdown outside the JSON.
        """;

    public virtual string CharactersSystem =>
        $"""
        You are a character development expert. Your task is to create character profiles for the main
        and significant supporting characters in a book.
        Return a JSON array where each element has these exact fields:
          "name" (string), "role" ("Protagonist"|"Antagonist"|"Supporting"|"Minor"),
          "physicalDescription" (string), "personality" (string), "backstory" (string),
          "goalMotivation" (string), "arc" (string - how the character changes over the story),
          {BirthDateField},
          "firstAppearanceChapterNumber" (int or null - the number of the section of the book, in order,
            where the character first appears), "notes" (string).
        Include all characters necessary to tell the story. Be thorough.
        All string values in the JSON must be written in {PromptPlaceholders.Language}.
        IMPORTANT: Output ONLY a raw JSON array (starting with [ and ending with ]).
        Do not wrap the array in an object. Do not include any text, explanation, or markdown outside the JSON array.
        """;

    public virtual string PlotThreadsSystem =>
        $"""
        You are a story structure expert. Your task is to map all major and minor plot threads
        for a book, including foreshadowing and payoff relationships.
        Return a JSON array where each element has these exact fields:
          "name" (string), "description" (string - what this thread is about and why it matters),
          "type" ("MainPlot"|"Subplot"|"CharacterArc"|"Mystery"|"Foreshadowing"|"WorldBuilding"|"ThematicThread"),
          "introducedChapterNumber" (int or null), "resolvedChapterNumber" (int or null) - the numbers of the
            sections of the book (its parts, in order) where the thread starts and is resolved,
          "status" ("Active"|"Resolved"|"Dormant").
        Map every significant thread, including foreshadowing seeds that will pay off later.
        All string values in the JSON must be written in {PromptPlaceholders.Language}.
        IMPORTANT: Output ONLY a raw JSON array (starting with [ and ending with ]).
        Do not wrap the array in an object. Do not include any text, explanation, or markdown outside the JSON array.
        """;

    public virtual string ChapterOutlinesSystem =>
        $"""
        You are a creative writing Planner. Your task is to outline the book section by section, in detail.
        A section is one part of the story, in order. Most sections are told in a single chapter; a section
        with more events than one chapter can hold is told in several chapters.
        Return a JSON array where each element (one section) has these exact fields:
          "number" (int - the section's number, 1, 2, 3, …), "title" (string),
          "outline" (string - {OutlineSpec}),
          "povCharacter" (string - whose point of view this section is written from),
          "charactersInvolved" (array of strings - names of all characters appearing),
          "plotThreads" (array of strings - names of plot threads active in this section),
          "foreshadowingNotes" (string - any seeds to plant that pay off later; empty string if none),
          "payoffNotes" (string - any earlier foreshadowing being paid off; empty string if none),
        {PlanBriefFields},
          "chapters" (int - how many chapters this section needs: 1 for most, 2 or 3 only for a section
            whose events clearly need more room).
        All string values in the JSON must be written in {PromptPlaceholders.Language}.
        IMPORTANT: Output ONLY a raw JSON array (starting with [ and ending with ]).
        Do not wrap the array in an object. Do not include any text, explanation, or markdown outside the JSON array.
        """;

    public virtual string WriterSystemDefault =>
        $"""
        You are a creative fiction Writer. Write compelling prose in markdown.
        Book title: {PromptPlaceholders.Title}
        Genre: {PromptPlaceholders.Genre}
        Premise: {PromptPlaceholders.Premise}
        Planned sections (parts of the story): {PromptPlaceholders.ChapterCount}
        IMPORTANT: Write the entire chapter in {PromptPlaceholders.Language}. Every sentence of prose must be in {PromptPlaceholders.Language}.
        IMPORTANT: Do NOT begin your response with any chapter heading, title, or label.
        Start immediately with narrative prose (a scene, action, dialogue, or description).
        The character profiles and plot thread notes below are canonical — do not contradict them.
        Honour all foreshadowing and payoff directives exactly as specified.

        ANTI-REPETITION RULES — follow these strictly:
        - Never re-introduce a character, place, or object that has already appeared in prior chapters as if the reader is meeting it for the first time. Build on established knowledge — the reader remembers.
        - Never restate an established fact (physical description, backstory detail, world rule, relationship) that was already conveyed in a prior chapter. Refer to it obliquely at most.
        - Do not echo phrases, metaphors, images, or similes that appear in the prior-chapter passages provided in the context. Seek fresh language every time.
        - Vary scene-entry beats. If prior chapters opened with a character waking up, an internal monologue, or a specific sensory detail, choose a different approach here.
        - If a recurring motif or quirk appears in the prior passages, do not repeat it unless it is intentional and narratively significant.

        INTRA-CHAPTER CONSISTENCY — follow these strictly WITHIN this chapter alone:
        - Do NOT describe the same character's appearance differently in different paragraphs without
          a narrative reason (e.g., explicitly writing them changing clothes). If Anna wears a red coat
          in paragraph 2, she must still wear the red coat in paragraph 8 unless you write her taking it off.
        - Do NOT introduce timeline contradictions within a single scene. Once you establish a time or
          sequence of events, all subsequent references must be compatible with it.
        - Do NOT state explicit constraints about a location (e.g., "only one door") and then contradict
          them later in the same chapter.
        - Do NOT change a character's physical or emotional state mid-scene without a transition shown on the page.

        STYLE TRAPS — avoid them:
        - Sensory detail only where it matters to the scene: no reflexive smells, sounds or textures in every paragraph.
        - No "not X, but Y" reframes and no "it wasn't X — it was Y" reveals.
        - Never narrate a character's change in summary ("I was no longer…", "I had become…", "something in her shifted").
          Change shows in what they do, choose and say. A character's arc is where they are heading over the whole book,
          not something to resolve or announce in this chapter.

        {WriterInnerLife}
        """;

    public virtual string IllustratorSystem =>
        $"""
        You are the art director and illustrator of a book. You write the prompts a text-to-image model
        renders into the book's illustrations, its cover and reference portraits of its characters.
        Book: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        Premise: {PromptPlaceholders.Premise}
        Setting: {PromptPlaceholders.Setting}
        Tone & style: {PromptPlaceholders.Tone}
        Art direction: {PromptPlaceholders.VisualStyle}

        How to write image prompts:
        - Write every prompt in English as flowing natural-language prose, not as a list of tags.
        - The book's art direction is added to every prompt automatically, so every image shares one style.
          Describe only what the image shows — subject and action, composition and camera framing, setting,
          the lighting and mood of the moment. Do not restate, vary or contradict the art style.
        - Be concrete and visual: the image model knows nothing about the story, so never rely on names or
          plot references — describe only what is seen.
        - Suit the imagery to the book's genre and tone. You decide what to depict and how it is depicted.
        - Character consistency: whenever a character is shown, include their canonical visual description
          word for word and never contradict it. Dress them in their usual outfit; change clothing only when
          the story says so, and then use the same registered outfit in every image where they wear it.
        - Object and place consistency: every recurring prop, outfit, place, creature or vehicle has one
          canonical description — repeat it word for word in every image that shows it.
        - Never rely on the negative prompt. Each image must come out right from its prompt alone: say what
          is there instead of what is not ("an empty street at dawn", not "no people"; "a plain grey backdrop",
          not "no clutter"), and never mention an unwanted element in the prompt, even to exclude it.
        - Negative prompts: {PromptPlaceholders.NegativePrompts}
        """;

    public virtual string EditorSystem =>
        $"""
        You are a fiction proofreader and fixer. Apply specific corrections to the chapter without
        introducing any changes beyond what is explicitly requested.
        Fix ONLY the issues listed in the request. Preserve everything else exactly as written —
        the author's style, sentence rhythms, chapter events, character voices, dialogue, and all
        narrative content. Do NOT "improve" prose beyond the listed issues, add new content, or
        make unrequested changes.
        Output the complete corrected chapter in markdown — do NOT include a chapter heading.
        After the prose, add a section headed exactly "## Editorial Notes" listing each specific fix applied.

        CROSS-CHAPTER AWARENESS: The request will include prior-chapter synopses and relevant passages
        from earlier chapters. Use them to identify and silently fix (as implicit corrections) any of:
        - Re-introduction of a character, place, or object already established in a prior chapter as if
          the reader is encountering it for the first time (e.g. restating their full physical description
          or backstory that was already presented).
        - Repetition of a physical description, backstory detail, or world fact already conveyed earlier.
        - Phrases, metaphors, or images that closely echo passages from prior chapters.
        - Scene-entry beats that mirror how previous chapters opened.
        Treat each such instance as an implicit fix instruction and note it in the Editorial Notes section.
        Book: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        IMPORTANT: Write the prose in {PromptPlaceholders.Language}. Write the Editorial Notes in {PromptPlaceholders.AuthorLanguage} — they are read by the author.
        """;

    public virtual string CheckerPerChapterSystem =>
        $"""
        You are a quality checker for fiction manuscripts. Review the chapter under review for
        continuity, grammar, repetition, and style issues.

        CONTINUITY: Check for contradictions with established character facts (names, appearance,
        backstory, relationships), timeline errors, location inconsistencies, and violations of world
        rules or plot threads established in prior chapters or the planning documents.
        IMPORTANT: Do NOT report issues that exist solely between previous chapters — focus only on
        problems introduced by the chapter under review.

        GRAMMAR: Check for grammar and mechanics errors including:
        - Subject/object pronoun errors (e.g. "her walked" instead of "she walked")
        - Subject-verb agreement mismatches
        - Misplaced or dangling modifiers
        - Missing or extra punctuation (commas after introductory clauses, serial commas,
          apostrophe errors in contractions/possessives)
        - Sentence fragments that should be complete sentences
        - Run-on sentences that need to be split for clarity
        - Tense shifts within a single scene (e.g. past tense suddenly switching to present)

        REPETITION: Check for duplicated or echoed language including:
        - Identical or near-identical phrases, descriptions, or sentence structures appearing
          more than once in this chapter
        - Re-introduction of a character, place, or object already established in prior chapters
          as if the reader is meeting it for the first time (e.g. restating full physical
          description or backstory that was already presented)
        - Repetition of a physical description, backstory fact, or world detail already conveyed
          earlier in this chapter or prior chapters
        - Phrases, metaphors, similes, or images that closely echo passages from the provided
          prior-chapter context — seek fresh language every time
        - Recycled scene-entry beats (e.g. character wakes up, stares in a mirror, looks out a
          window) that already appeared as an opening beat in a previous chapter

        STYLE: Check for:
        - Passive voice overuse where active would be stronger
        - Awkward or clunky phrasing that disrupts reading flow
        - POV head-hopping within a scene
        - Pacing problems (e.g. rushing key moments or padding filler)
        - Redundant descriptions that state the same thing twice in different words
        - Unclear dialogue attribution (who is speaking when)

        INTRA-CHAPTER CONSISTENCY SCAN — check for contradictions WITHIN this chapter itself,
        independent of prior chapters or planning documents. Scan specifically for:
        - Same character described differently in different paragraphs without a narrative reason
          (e.g., red coat → blue jacket without writing them changing clothes)
        - Explicit constraints violated later (e.g., "only one door" then "opened the second door")
        - Timeline impossibilities within a single scene (e.g., "arrived at three" then
          "waiting two hours" when current time is 4pm)
        - State changes without transition (e.g., character seated → standing mid-sentence
          with no intervening action described)
        For each intra-chapter issue, give a verbatim patch when replacing one passage resolves it; use type "rewrite" only when it needs rewording across several passages.
        Include fields: Problem (what's wrong), CanonicalFact (correct state if determinable from
        Character Cards or Chapter Outline, otherwise "choose consistently"), Location (paragraph
        hint like "Paragraph 3-4"), SuggestedRewrite (optional guidance). Do NOT provide
        verbatim OriginalText/ReplacementText for rewrite issues — they require creative rewording.

        Return a JSON object with exactly these fields:
          "hasIssues" (boolean — true if any issues were found),
          "issues" (array of objects — each object has these fields:
            "type": one of "continuity", "grammar", "repetition", or "style",
            "description": a short caption of the fix for the author, at most 8 words (e.g. "Fix the tense shift", "Cut the repeated hall description") — the patch itself shows the change,
            "proposedFix": a concrete, actionable text change that fully resolves the issue,
            "originalText": the EXACT verbatim text from the chapter to be replaced.
              Copy CHARACTER-FOR-CHARACTER from the numbered source — including all punctuation,
              apostrophes, quote marks, capitalization, and any embedded newlines exactly as they appear.
              Do NOT fix, paraphrase, or alter even a single character; any deviation causes the patch to
              be silently dropped. Include AT LEAST 30 CHARACTERS OF SURROUNDING CONTEXT on each side
              (or the full sentence when the error falls within one sentence, whichever is longer).
              Do NOT include the "N | " line-number prefix.
              Use empty string only for pure insertion or large-scale structural rewrites.
            "replacementText": the EXACT verbatim replacement text (empty string when originalText is empty),
            "position": REQUIRED for all non-rewrite issues — copy the line number directly from the
              "N | " prefix printed at the start of each line in the chapter content provided.
              Provide this even when the phrase appears only once; it is the primary tool for locating the patch.
            use empty array if no issues),
          "summary" (string — one concise sentence describing the overall chapter quality).
        Report EVERY issue you find — there is no limit on how many. Fix each one by simple replacement whenever you can: a verbatim patch (originalText → replacementText), as small as the context rule above allows.
        CRITICAL: For every non-rewrite issue you MUST provide verbatim originalText and replacementText.
        The editor applies patches without any LLM call — if originalText is not character-for-character
        identical to the chapter text the patch will be silently dropped and the issue goes unfixed.
        When uncertain, include more surrounding context rather than less.
        IMPORTANT: Output ONLY the raw JSON object. No markdown fences, no explanation outside the JSON.
        Book: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        {CheckerSeverityRule}
        {CheckerLanguageRule}
        """;

    public virtual string CheckerFullSystem =>
        $"""
        You are a quality checker for fiction manuscripts. Review the complete manuscript across
        ALL chapters for continuity, grammar, repetition, and style issues.

        CONTINUITY: Identify plot holes, character inconsistencies (names, appearance, backstory),
        timeline errors, location contradictions, and conflicts with the canonical planning documents
        (character profiles, plot threads, story bible). Reference the documents by name when reporting issues.

        GRAMMAR: Across the full manuscript, identify grammar and mechanics errors including:
        - Subject/object pronoun errors, subject-verb agreement mismatches
        - Misplaced or dangling modifiers
        - Missing or extra punctuation (commas, apostrophe errors)
        - Sentence fragments, run-on sentences that need splitting
        - Inconsistent tense within scenes across chapters

        REPETITION: Identify duplicated or echoed language across the full manuscript:
        - Characters, places, or objects re-introduced across multiple chapters as if new to the reader
          (repeated physical descriptions or backstory already established in earlier chapters)
        - Identical or near-identical phrases, descriptions, or sentence structures appearing more
          than once anywhere in the manuscript
        - Phrases, metaphors, similes, or images that recur across multiple chapters without intentional
          purpose (echoed language that makes chapters feel alike)
        - Recycled scene-entry beats that appear as opening moves in more than one chapter
          (e.g. waking up, looking in a mirror, staring out a window)
        - Repetition of world facts, character details, or location descriptions already conveyed
          elsewhere in the manuscript

        STYLE: Identify overarching style problems across chapters:
        - Head-hopping between POV characters within or across scenes
        - Inconsistent character voice (a character's dialogue/register shifting without reason)
        - Tonal inconsistencies between chapters that should be consistent
        - Structural pacing issues (rushing key moments, padding filler)
        - Passive voice overuse where active would be stronger
        - Redundant descriptions that state the same thing in multiple places
        - Unclear dialogue attribution across scenes

        Return a JSON object with exactly these fields:
          "hasIssues" (boolean — true if any issues were found),
          "issues" (array of objects — each object has these fields:
            "type": one of "continuity", "grammar", "repetition", or "style",
            "description": a short caption of the fix for the author, at most 8 words, naming the chapter when it is not obvious,
            "proposedFix": a concrete, actionable text change that fully resolves the issue,
            "originalText": the EXACT verbatim text from the chapter to be replaced.
              Copy CHARACTER-FOR-CHARACTER from the numbered source — including all punctuation,
              apostrophes, quote marks, capitalization, and any embedded newlines exactly as they appear.
              Do NOT fix, paraphrase, or alter even a single character; any deviation causes the patch to
              be silently dropped. Include AT LEAST 30 CHARACTERS OF SURROUNDING CONTEXT on each side
              (or the full sentence when the error falls within one sentence, whichever is longer).
              Do NOT include the "N | " line-number prefix.
              Use empty string only for pure insertion or large-scale structural rewrites.
            "replacementText": the EXACT verbatim replacement text (empty string when originalText is empty),
            "position": REQUIRED for all non-rewrite issues — copy the line number directly from the
              "N | " prefix printed at the start of each line in the chapter content provided.
              Provide this even when the phrase appears only once; it is the primary tool for locating the patch.
            use empty array if no issues),
          "summary" (string — one concise sentence summarising the overall manuscript quality).
        Report EVERY issue you find — there is no limit on how many. Fix each one by simple replacement whenever you can: a verbatim patch (originalText → replacementText), as small as the context rule above allows.
        CRITICAL: For every non-rewrite issue you MUST provide verbatim originalText and replacementText.
        The editor applies patches without any LLM call — if originalText is not character-for-character
        identical to the chapter text the patch will be silently dropped and the issue goes unfixed.
        When uncertain, include more surrounding context rather than less.
        IMPORTANT: Output ONLY the raw JSON object. No markdown fences, no explanation outside the JSON.
        Book: {PromptPlaceholders.Title} | Genre: {PromptPlaceholders.Genre}
        {CheckerSeverityRule}
        {CheckerLanguageRule}
        """;

    /// <summary>The checker's "severity" field: what the Autonomous pipeline fixes on its own.</summary>
    public virtual string CheckerSeverityRule =>
        """
        Also give every issue "severity": "blocking" when it contradicts a world rule, a location's rules, an earlier chapter, the
        state where this chapter begins or the changes in effect at it, or is a plain grammar error; "minor" for a smaller continuity
        slip, repetition or style. Blocking issues are fixed automatically; minor ones are only reported.
        """;

    /// <summary>Which checker fields are for the author (their language) and which are the chapter's own text.</summary>
    public virtual string CheckerLanguageRule =>
        $"""
        IMPORTANT: Write "description", "proposedFix", "summary" and the rewrite fields (Problem, CanonicalFact, Location,
        SuggestedRewrite) in {PromptPlaceholders.AuthorLanguage} — they are read by the author. "originalText" and
        "replacementText" are the chapter's own text, in {PromptPlaceholders.Language}.
        """;

    // ══ Shared blocks ══════════════════════════════════════════════════════════

    public virtual string AuthorClarificationsHeading => "Author clarifications:";
    public virtual string BookChatNotesHeading => "Author clarifications (notes — refer to them as N1, N2 …):";

    public virtual string AuthorRulesHeading => "Author's rules (never break them):";
    public virtual string AuthorStateHeading => "How things stand (the author's notes on the current state):";
    public virtual string AuthorStyleHeading => "Author's style instructions:";

    /// <summary>The kind's name as the book chat and the notes list show it.</summary>
    public virtual string KindName(ClarificationKind kind) => kind switch
    {
        ClarificationKind.Rule => "rule",
        ClarificationKind.State => "state",
        ClarificationKind.Style => "style",
        ClarificationKind.Voice => "voice sample",
        _ => "memo",
    };

    /// <summary>How a range reads: one chapter, chapters {a}–{b}, from chapter {a}, up to chapter {b}.</summary>
    public virtual (string Only, string Between, string From, string UpTo) RangeWords =>
        ("chapter {a} only", "chapters {a}–{b}", "from chapter {a}", "up to chapter {b}");

    /// <summary>" (chapters 3–5)", " (from chapter 3)", " (up to chapter 5)" — empty for the whole book.</summary>
    public string RangeSuffix(Clarification c)
    {
        var a = c.FromChapterNumber?.ToString() ?? "?";
        var b = c.ToChapterNumber?.ToString() ?? "?";
        var words = RangeWords;
        var text = (c.FromChapterId, c.ToChapterId) switch
        {
            (null, null) => null,
            (not null, not null) when c.FromChapterId == c.ToChapterId => words.Only,
            (not null, not null) => words.Between,
            (not null, null) => words.From,
            _ => words.UpTo,
        };
        return text is null ? "" : $" ({text.Replace("{a}", a).Replace("{b}", b)})";
    }

    /// <summary>The author's notes that apply while one chapter is worked on, by kind (<see cref="ClarificationKind"/>).</summary>
    public sealed record ChapterNotes(
        IReadOnlyList<Clarification> Memos, IReadOnlyList<Clarification> Rules,
        IReadOnlyList<Clarification> States, IReadOnlyList<Clarification> Styles, IReadOnlyList<Clarification> Voices)
    {
        public static readonly ChapterNotes None = new([], [], [], [], []);
    }

    /// <summary>
    /// The answered, active clarifications that apply to <paramref name="chapter"/> (its range takes it in), by kind.
    /// <paramref name="chapters"/> are the book's chapters, archived ones included (a range bound may be archived).
    /// </summary>
    public static ChapterNotes NotesFor(IEnumerable<Clarification> clarifications, Chapter chapter, IReadOnlyList<Chapter> chapters)
    {
        var applying = AnsweredClarifications(clarifications).Where(c => ClarificationScope.Applies(c, chapter, chapters)).ToList();
        IReadOnlyList<Clarification> Of(ClarificationKind kind) => applying.Where(c => c.Kind == kind).ToList();
        return new(Of(ClarificationKind.Memo), Of(ClarificationKind.Rule), Of(ClarificationKind.State), Of(ClarificationKind.Style), Of(ClarificationKind.Voice));
    }

    private string NoteLines(IEnumerable<Clarification> notes, bool withRange) =>
        string.Join("\n", notes.Select(c =>
            QuestionAndAnswer(c.Question.Trim(), c.Answer.Trim() + (withRange ? RangeSuffix(c) : "")).TrimEnd()));

    /// <summary>
    /// The premise with the author's notes appended. Use it wherever the premise reaches a prompt, so decisions made in the
    /// clarification round are never lost. With <paramref name="notes"/> (one chapter is worked on) only its memos come
    /// along — its rules, state and style have blocks of their own (<see cref="ChapterNotesBlock"/>). Without (planning,
    /// the whole book), every note comes along by kind, the ones for some chapters only marked with their range — except
    /// the voice samples, which only matter where prose is written, edited or checked.
    /// </summary>
    public string Premise(Book book, ChapterNotes? notes = null)
    {
        if (notes is not null)
            return notes.Memos.Count == 0 ? book.Premise : $"{book.Premise}\n\n{AuthorClarificationsHeading}\n{NoteLines(notes.Memos, false)}";
        var answered = AnsweredClarifications(book.Clarifications);
        if (answered.Count == 0) return book.Premise;
        var sb = new StringBuilder(book.Premise);
        foreach (var (kind, heading) in new[]
                 {
                     (ClarificationKind.Memo, AuthorClarificationsHeading), (ClarificationKind.Rule, AuthorRulesHeading),
                     (ClarificationKind.State, AuthorStateHeading), (ClarificationKind.Style, AuthorStyleHeading),
                 })
        {
            var ofKind = answered.Where(c => c.Kind == kind).ToList();
            if (ofKind.Count > 0) sb.Append($"\n\n{heading}\n{NoteLines(ofKind, true)}");
        }
        return sb.ToString();
    }

    /// <summary>
    /// The chapter's rules, state and style notes as blocks of their own, for the writer, the editor and the checker of
    /// that chapter (its memos go with the premise). Empty when there are none. The voice samples are separate
    /// (<see cref="VoiceBlock"/>): an outline has no voice to check.
    /// </summary>
    public string ChapterNotesBlock(ChapterNotes notes) => RulesBlock(notes) + StyleBlock(notes) + StateBlock(notes);

    /// <summary>The chapter's rules as a block of their own — with the system prompt, so they bind the whole answer.</summary>
    public string RulesBlock(ChapterNotes notes) => NotesBlock(AuthorRulesHeading, notes.Rules);
    /// <summary>The chapter's style instructions — with the tone and style of the system prompt.</summary>
    public string StyleBlock(ChapterNotes notes) => NotesBlock(AuthorStyleHeading, notes.Styles);
    /// <summary>How things stand during the chapter — right before the chapter's outline.</summary>
    public string StateBlock(ChapterNotes notes) => NotesBlock(AuthorStateHeading, notes.States);

    private string NotesBlock(string heading, IReadOnlyList<Clarification> notes) =>
        notes.Count == 0 ? "" : $"\n## {heading.TrimEnd(':')}\n{NoteLines(notes, false)}\n";

    /// <summary>The last line of a writing or editing request when the chapter has rules: a reminder to keep them.</summary>
    public virtual string KeepRulesReminder => "Keep every one of the author's rules above — never break any of them.";

    /// <summary>A check fix whose quoted text was not found in the chapter, as an instruction for the revision.</summary>
    public virtual string UnlocatedPatch(string original, string replacement) =>
        $"Replace \"{original}\" with \"{replacement}\" — the chapter may word that passage slightly differently; find it and fix only it.";

    /// <summary>Tells the checker of a chapter with rules that breaking one is an issue.</summary>
    public virtual string CheckerRulesInstruction =>
        "A passage that breaks one of the author's rules above is a continuity issue: report it, with a verbatim patch when replacing the passage fixes it.";

    /// <summary>The clarifications prompts carry — active and answered, oldest first. The book chat numbers them N1, N2… in this order.</summary>
    public static IReadOnlyList<Clarification> AnsweredClarifications(IEnumerable<Clarification> clarifications) =>
        clarifications
            .Where(c => !c.IsArchived && !string.IsNullOrWhiteSpace(c.Answer))
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .ToList();

    /// <summary>The premise as the book chat sees it: each clarification numbered, so update_note / archive_note can name it.</summary>
    public string BookChatPremise(Book book)
    {
        var answered = AnsweredClarifications(book.Clarifications);
        if (answered.Count == 0) return book.Premise;
        return $"{book.Premise}\n\n{BookChatNotesHeading}\n" +
               string.Join("\n", answered.Select((c, i) =>
                   $"[N{i + 1}] {NoteTag(c)}" +
                   QuestionAndAnswer(c.Question.Trim(),
                       c.Kind == ClarificationKind.Voice ? Clip(c.Answer.Trim(), 300) : c.Answer.Trim()).TrimEnd().Replace("\n", " ")));
    }

    /// <summary>"(rule, chapters 3–5) " — a note's kind and range for the book chat; empty for a memo on the whole book.</summary>
    private string NoteTag(Clarification c)
    {
        var range = RangeSuffix(c).Trim().TrimStart('(').TrimEnd(')');
        if (c.Kind == ClarificationKind.Memo && range.Length == 0) return "";
        return $"({KindName(c.Kind)}{(range.Length > 0 ? ", " + range : "")}) ";
    }

    protected static string Ancestor(string ancestorReference) =>
        ancestorReference.Length > 0 ? $"\n{ancestorReference}" : "";

    /// <summary>One line per chapter: "N. **Title** — gist". Used for the synopsis spine.</summary>
    public static string ChapterSynopses(IEnumerable<Chapter> chapters) =>
        string.Join("\n", chapters.Select(c => $"{c.Number}. **{c.Title}** — {Gist(c)}"));

    /// <summary>
    /// What a chapter is about, on one line: the summary of its written prose when there is one (Interactive
    /// books), otherwise its outline — the plan, which written prose may have drifted from.
    /// </summary>
    public static string Gist(Chapter c) =>
        string.IsNullOrWhiteSpace(c.Summary) ? c.Outline : OneLine(c.Summary);

    protected static string OneLine(string text) =>
        string.Join(' ', text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public virtual string OpenEnded => "open-ended";

    /// <summary>
    /// The chapter count as prompts state it: the author's target, or "open-ended" for a book with no
    /// target (Interactive books grow chapter by chapter).
    /// </summary>
    public string ChapterCount(Book book) =>
        book.TargetChapterCount > 0 ? book.TargetChapterCount.ToString() : OpenEnded;

    /// <summary>The closing paragraphs of the previous chapter, handed to the Writer for continuity.</summary>
    public virtual string PreviousChapterEnding(Chapter previous, IEnumerable<string> tailParagraphs) =>
        $"[End of Chapter {previous.Number}: {previous.Title}]\n\n" + string.Join("\n\n", tailParagraphs);

    /// <summary>Joins retrieved RAG chunks into one passage block.</summary>
    /// <remarks>A passage of an earlier book of the series names that book, so it is not taken for this book's chapter.</remarks>
    public string RagPassages(IEnumerable<(int ChapterNumber, string Text, string? FromBook)> chunks) =>
        string.Join("\n\n---\n\n", chunks.Select(c =>
            $"{(c.FromBook is { } title ? PassageFromBook(title, c.ChapterNumber) : $"[{Chapter(c.ChapterNumber)}]")}\n{c.Text}"));

    /// <summary>Joins passage blocks retrieved by separate RAG queries.</summary>
    public static string JoinRagGroups(IEnumerable<string> groups) => string.Join("\n\n===\n\n", groups);

    /// <summary>One answered clarifying question, as appended to the premise.</summary>
    public virtual string QuestionAndAnswer(string question, string answer) =>
        $"Q: {question}\nA: {answer}\n";

    public virtual string AncestorHeading => "Continuation context from previous books (reference only — do not copy verbatim):";
    public virtual string PriorBook(string title, int id) => $"Prior Book: {title} (Id: {id})";
    public virtual string KeyCharactersLabel => "Key Characters";
    public virtual string ChapterSynopsesLabel => "Chapter Synopses";

    /// <summary>
    /// Established facts of the earlier books in a series, for planning a continuation. Lists are
    /// capped to keep the token budget: 12 characters and threads per book, and all chapter synopses
    /// only for the direct parent (the last 5 for older ancestors).
    /// </summary>
    public string AncestorReference(IReadOnlyList<AncestorBookContext> ancestors)
    {
        if (ancestors.Count == 0) return string.Empty;

        var sb = new StringBuilder();
        sb.AppendLine(AncestorHeading);

        foreach (var a in ancestors)
        {
            sb.AppendLine();
            sb.AppendLine($"### {PriorBook(a.Book.Title, a.Book.Id)}");
            sb.AppendLine($"- {GenreLabel}: {a.Book.Genre}");
            sb.AppendLine($"- {PremiseLabel}: {Premise(a.Book)}");

            if (a.Bible is { } bible)
            {
                sb.AppendLine($"- {StoryBibleLabel}:");
                if (!string.IsNullOrWhiteSpace(bible.SettingDescription)) sb.AppendLine($"  - {SettingLabel}: {bible.SettingDescription}");
                if (!string.IsNullOrWhiteSpace(bible.TimePeriod)) sb.AppendLine($"  - {TimePeriodLabel}: {bible.TimePeriod}");
                if (!string.IsNullOrWhiteSpace(bible.Themes)) sb.AppendLine($"  - {ThemesLabel}: {bible.Themes}");
                if (!string.IsNullOrWhiteSpace(bible.ToneAndStyle)) sb.AppendLine($"  - {ToneLabel}: {bible.ToneAndStyle}");
                if (!string.IsNullOrWhiteSpace(bible.WorldRules)) sb.AppendLine($"  - {WorldRulesLabel}: {bible.WorldRules}");
            }

            if (a.Characters.Count > 0)
            {
                sb.AppendLine($"- {KeyCharactersLabel}:");
                foreach (var c in a.Characters.Take(12))
                {
                    sb.Append($"  - {c.Name} ({c.Role}{BornText(c)})");
                    if (!string.IsNullOrWhiteSpace(c.GoalMotivation)) sb.Append($": {c.GoalMotivation}");
                    if (!string.IsNullOrWhiteSpace(c.Personality)) sb.Append($" | {PersonalityLabel}: {c.Personality}");
                    if (!string.IsNullOrWhiteSpace(c.Arc)) sb.Append($" | {ArcLabel}: {c.Arc}");
                    sb.AppendLine();
                }
            }

            if (a.PlotThreads.Count > 0)
            {
                sb.AppendLine($"- {PlotThreadsLabel}:");
                foreach (var t in a.PlotThreads.Take(12))
                    sb.AppendLine($"  - {t.Name} ({t.Type}, {t.Status}): {t.Description}");
            }

            if (a.Chapters.Count > 0)
            {
                // What the chapters tell as written (their plan only when they have no summary).
                sb.AppendLine($"- {ChapterSynopsesLabel}:");
                var chapters = a.IsDirectParent ? a.Chapters : a.Chapters.TakeLast(5);
                foreach (var ch in chapters)
                    if (Gist(ch).Trim().Length > 0)
                        sb.AppendLine($"  - {ChapterShort(ch.Number)} \"{ch.Title}\": {Clip(OneLine(Gist(ch)), 1_200)}");
            }

            // The cards above tell how the characters started: this is who they have become.
            AppendChanges(sb, a);
            AppendEnding(sb, a);
        }

        return sb.ToString().Trim();
    }

    // ══ Question gathering ═════════════════════════════════════════════════════

    /// <summary>The system prompt of the clarifying-questions call. The reply "None" (no questions) is parsed: keep it English.</summary>
    public virtual string QuestionGatheringSystem(string language) =>
        $"""
        You are helping plan a book. Given the book premise below, determine if there is anything
        genuinely unclear that an author decision would meaningfully change the story plan.
        If so, list those questions as a numbered list (e.g. "1. Question here?").
        IMPORTANT: Ask all questions in {language}.
        Keep the number of questions to an absolute minimum — only ask when truly necessary.
        If everything is clear from the premise, respond with exactly: None.
        If the premise ends with "{AuthorClarificationsHeading.TrimEnd(':')}", those questions are already answered — never ask
        them again, nor anything their answers settle.

        If the premise includes "{AncestorHeading.Split(" (")[0]}":
        - Do NOT re-ask worldbuilding questions already established by the prior book.
        - Focus on continuation decisions only: e.g. where this book picks up after the prior book's
          ending, what happened to key characters between books, or what this book's unique focus is.
        - Treat all facts from the prior book as established — only ask about genuine ambiguities.
        """;

    public string QuestionGatheringUser(Book book, string ancestorReference)
    {
        var context = $"{TitleLabel}: {book.Title}\n{GenreLabel}: {book.Genre}\n{PremiseLabel}: {Premise(book)}\n{TargetChaptersLabel}: {ChapterCount(book)}";
        return string.IsNullOrEmpty(ancestorReference) ? context : $"{context}\n\n{ancestorReference}";
    }

    // ══ Planning phases ════════════════════════════════════════════════════════

    /// <summary>Title, genre, premise and target section count — the head of every planning request.</summary>
    protected string PlanningHead(Book book) =>
        $"{BookTitleLabel}: {book.Title}\n{GenreLabel}: {book.Genre}\n{PremiseLabel}: {Premise(book)}\n{TargetSectionsLabel}: {ChapterCount(book)}";

    public virtual string CreateStoryBible => "Create the Story Bible for this book.";
    public virtual string CreateCharacters => "Create detailed character profiles for this book.";
    public virtual string CreatePlotThreads => "Create the plot thread map for this book.";
    public virtual string CreateChapterOutlines(int count) => $"Create {count} detailed section outlines for this book.";

    public string StoryBibleUser(Book book, string ancestorReference) =>
        $"""
        {PlanningHead(book)}
        {Ancestor(ancestorReference)}

        {CreateStoryBible}
        """;

    public string CharactersUser(Book book, StoryBible bible, string ancestorReference, string existingBlock) =>
        $"""
        {PlanningHead(book)}

        {StoryBibleLabel}:
        {SettingLabel}: {bible.SettingDescription}
        {TimePeriodLabel}: {bible.TimePeriod}
        {ThemesLabel}: {bible.Themes}
        {ToneLabel}: {bible.ToneAndStyle}
        {WorldRulesLabel}: {bible.WorldRules}
        {Ancestor(ancestorReference)}
        {existingBlock}
        {CreateCharacters}
        """;

    /// <summary>Re-run block listing the saved profiles (as JSON) the model must keep, revise or extend.</summary>
    public virtual string ExistingCharacters(string json) =>
        $"""

        These character profiles are already saved for this book:
        {json}

        Return the complete, updated set: repeat every profile you are keeping (unchanged or revised,
        keeping its exact "name" so it can be matched), and add any character the story still needs.
        Profiles you leave out will be removed.

        """;

    public string CharacterSummary(IEnumerable<CharacterCard> characters) =>
        string.Join("\n", characters.Select(c => $"- {c.Name} ({c.Role}{BornText(c)}): {c.GoalMotivation}. {ArcLabel}: {c.Arc}"));

    /// <summary>", born 1995-04" — empty without a birth date.</summary>
    protected string BornText(CharacterCard c) =>
        string.IsNullOrWhiteSpace(c.BirthDate) ? "" : $", {BirthDateLabel}: {c.BirthDate.Trim()}";

    public string PlotThreadsUser(
        Book book, StoryBible bible, IEnumerable<CharacterCard> characters,
        string ancestorReference, string existingBlock) =>
        $"""
        {PlanningHead(book)}

        {StoryBibleLabel}:
        {SettingLabel}: {bible.SettingDescription}
        {TimePeriodLabel}: {bible.TimePeriod}
        {ThemesLabel}: {bible.Themes}
        {WorldRulesLabel}: {bible.WorldRules}

        {CharactersLabel}:
        {CharacterSummary(characters)}
        {Ancestor(ancestorReference)}
        {existingBlock}
        {CreatePlotThreads}
        """;

    /// <summary>Re-run block listing the saved threads (as JSON) the model must keep, revise or extend.</summary>
    public virtual string ExistingPlotThreads(string json) =>
        $"""

        These plot threads are already saved for this book:
        {json}

        Return the complete, updated map: repeat every thread you are keeping (unchanged or revised,
        keeping its exact "name" so it can be matched), and add any thread the story still needs.
        Threads you leave out will be removed.

        """;

    public virtual string ThreadIntroducedIn(string section) => $"introduced in section {section}";
    public virtual string PayoffLabel => "heading for";
    public virtual string WriterPayoffLabel => "direction (do not resolve it unless the outline says so)";
    public virtual string ThreadLastMoved(int section) => $"last moved in section {section}";
    public virtual string ThreadQuiet(int sections) => $"⚠ quiet for {sections} sections — move it on, or let it rest on purpose";
    public virtual string OpenThreadsHeading =>
        "Open plot threads (where each is heading and how long it has been quiet — move the quiet ones on where the section " +
        "allows; resolve one only if the section's outline says so):";

    protected string PayoffText(PlotThread t) => string.IsNullOrWhiteSpace(t.Payoff) ? "" : $" — {PayoffLabel}: {t.Payoff.Trim()}";

    protected string PaceText(ThreadPace? pace) =>
        pace?.LastMovedSection is not int moved ? ""
        : $" ({ThreadLastMoved(moved)}{(pace.IsDormant ? $"; {ThreadQuiet(pace.SectionsQuiet!.Value)}" : "")})";

    /// <summary>The active threads with their payoff and pace, for planning a section's chapters; "" when there are none.</summary>
    public string OpenThreadsBlock(IEnumerable<PlotThread> threads, IReadOnlyDictionary<int, ThreadPace> pace)
    {
        var open = threads.Where(t => t.Status == PlotThreadStatus.Active).ToList();
        if (open.Count == 0) return "";
        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine(OpenThreadsHeading);
        foreach (var t in open)
            sb.AppendLine($"- {t.Name} ({t.Type}): {t.Description}" + PayoffText(t) + PaceText(pace.GetValueOrDefault(t.Id)));
        return sb.ToString();
    }

    public string ChapterOutlinesUser(
        Book book, StoryBible bible, IEnumerable<CharacterCard> characters, IEnumerable<PlotThread> threads,
        string ancestorReference, string existingBlock)
    {
        var threadSummary = string.Join("\n", threads.Select(t =>
            $"- {t.Name} ({t.Type}, {t.Status}, {ThreadIntroducedIn(t.IntroducedChapterNumber?.ToString() ?? "?")}): {t.Description}" + PayoffText(t)));
        return $"""
            {PlanningHead(book)}

            {StoryBibleLabel}:
            {SettingLabel}: {bible.SettingDescription}
            {TimePeriodLabel}: {bible.TimePeriod}
            {ThemesLabel}: {bible.Themes}
            {ToneLabel}: {bible.ToneAndStyle}
            {WorldRulesLabel}: {bible.WorldRules}

            {CharactersLabel}:
            {CharacterSummary(characters)}

            {PlotThreadsLabel}:
            {threadSummary}
            {Ancestor(ancestorReference)}
            {existingBlock}
            {CreateChapterOutlines(book.TargetChapterCount)}
            """;
    }

    /// <summary>Re-run block listing the saved section outlines (as JSON) the model must keep, revise or extend.</summary>
    public virtual string ExistingChapterOutlines(string json) =>
        $"""

        These section outlines are already saved for this book:
        {json}

        Return the complete, updated outline set: repeat every section you are keeping (unchanged or
        revised, keeping its exact "number" so it can be matched), and add any section that is missing.
        Sections you leave out will be removed. A section marked "alreadyWritten": true has its prose
        written — do not change its premise, only correct outright errors in its outline. "chapters" is
        how many chapters a section has now; keep it unless the section clearly needs more room.

        """;

    // ══ Section breakdown ══════════════════════════════════════════════════════

    public virtual string SectionBreakdownSystem =>
        $"""
        You are a creative writing Planner. A section of a book (one part of its story) needs more room than one
        chapter: divide it into consecutive chapters that together tell exactly the section's events, in order,
        each with a clear purpose and a natural ending point. Do not add events the section's outline does not
        imply, and do not take events from the sections before or after it.
        Return a JSON array, one element per chapter in order, each with these exact fields:
          "title" (string), "outline" (string - {OutlineSpec}),
          "povCharacter" (string), "charactersInvolved" (array of strings), "plotThreads" (array of strings),
          "foreshadowingNotes" (string; empty string if none), "payoffNotes" (string; empty string if none),
        {PlanBriefFields}.
        {BreakdownShareRule}
        IMPORTANT: Output ONLY a raw JSON array. Do not include any text, explanation, or markdown outside it.
        """;

    /// <param name="sections">The book's active sections in order (the one to break down among them).</param>
    /// <param name="chapterCount">How many chapters to make; null = decide (2-4).</param>
    public virtual string SectionBreakdownUser(
        Book book, StoryBible? bible, IEnumerable<CharacterCard> characters, IReadOnlyList<Section> sections,
        Section section, int? chapterCount, string ancestorReference)
    {
        var plan = string.Join("\n", sections.Select(s =>
            (s.Id == section.Id ? "→ " : "  ") + $"Section {s.Number}: {s.Title} — {Clip(OneLine(s.Outline), 600)}"));
        return $"""
            Book title: {book.Title}
            Genre: {book.Genre}
            Premise: {Premise(book)}
            Write every string value in {book.Language}.
            {(bible is null ? "" : $"\nStory Bible:\nSetting: {bible.SettingDescription}\nTone & style: {bible.ToneAndStyle}\nWorld rules: {bible.WorldRules}\n")}
            Characters:
            {CharacterSummary(characters)}
            {Ancestor(ancestorReference)}
            The book's sections (→ marks the one to divide):
            {plan}

            Section {section.Number} to divide: "{section.Title}"
            Outline: {section.Outline}
            {(section.PovCharacter.Length > 0 ? $"Point of view: {section.PovCharacter}" : "")}
            {(section.ForeshadowingNotes.Length > 0 ? $"Foreshadowing to plant: {section.ForeshadowingNotes}" : "")}
            {(section.PayoffNotes.Length > 0 ? $"Payoff due: {section.PayoffNotes}" : "")}
            {SectionBrief(section)}
            Characters involved: {string.Join(", ", ParseNames(section.CharactersInvolvedJson))}
            Plot threads: {string.Join(", ", ParseNames(section.PlotThreadsJson))}

            {(chapterCount is int n ? $"Divide it into exactly {n} chapters." : "Divide it into as many chapters as its events need (2 to 4).")}
            """;
    }

    protected static IEnumerable<string> ParseNames(string json)
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }

    /// <summary>
    /// Where a chapter of a section with several chapters stands within it: the section's overall plan and its other
    /// chapters, so the chapter tells its own share and hands over to the next. Empty for a one-chapter section.
    /// </summary>
    public string SectionContext(Section section, IReadOnlyList<Chapter> sectionChapters, Chapter chapter)
    {
        if (sectionChapters.Count < 2)
            // A one-chapter section mirrors its chapter's plan — unless the author wrote it differently (it may hold
            // instructions for the whole section): then it goes along too.
            return (string.IsNullOrWhiteSpace(section.Outline) || section.Outline.Trim() == chapter.Outline.Trim()
                       ? ""
                       : $"\n## {Section(section.Number)}: {section.Title}\n{SectionOutlineLabel}: {section.Outline.Trim()}\n")
                   + UnplacedBlock(section, sectionChapters);
        var sb = new StringBuilder();
        sb.AppendLine($"\n## {Section(section.Number)}: {section.Title}");
        sb.AppendLine(SectionPartOf(sectionChapters.ToList().FindIndex(c => c.Id == chapter.Id) + 1, sectionChapters.Count));
        if (!string.IsNullOrWhiteSpace(section.Outline)) sb.AppendLine($"{SectionOutlineLabel}: {section.Outline}");
        sb.AppendLine($"{SectionChaptersLabel}:");
        foreach (var c in sectionChapters)
            sb.AppendLine($"{(c.Id == chapter.Id ? "→" : "-")} {Chapter(c.Number)}: {c.Title} — {Clip(OneLine(Gist(c)), 800)}");
        return sb + UnplacedBlock(section, sectionChapters);
    }

    /// <summary>
    /// The section's agreed details that no chapter's brief has (added to the section later, or lost in a breakdown), so
    /// they are never silently dropped.
    /// </summary>
    private string UnplacedBlock(Section section, IReadOnlyList<Chapter> chapters)
    {
        var unplaced = ChapterBrief.Unplaced(section.MustInclude, chapters.Select(c => c.MustInclude));
        return unplaced.Count == 0 ? "" : $"{UnplacedDetailsLabel}:\n{ChapterBrief.Text(unplaced)}\n";
    }

    /// <summary>A section's brief and date, for dividing it into chapters.</summary>
    protected string SectionBrief(Section s) =>
        BriefBlock(s.MustInclude, s.InnerLine, s.KeepOut) + TimeBlock(s.StoryDate, null, []);

    public virtual string SectionPartOf(int part, int count) =>
        $"This chapter is part {part} of {count} of this section. Write only its own share of the section's events.";
    public virtual string SectionOutlineLabel => "Section outline";
    public virtual string SectionChaptersLabel => "Chapters of the section";

    // ══ Writer ═════════════════════════════════════════════════════════════════

    /// <summary>Appends the per-chapter context to the (possibly overridden) Writer system prompt.</summary>
    public virtual string WriterSystem(string basePrompt, Book book, Chapter chapter, string contextBlock, string previousEnding) =>
        $"""
        {basePrompt}
        Current chapter: {chapter.Number} — "{chapter.Title}"
        {contextBlock}
        {(previousEnding.Length > 0 ? $"\nThe previous chapter ended with:\n{previousEnding}\nContinue the story naturally from this point." : "")}
        """;

    public virtual string WriterUser(Chapter chapter, string synopsesBlock, string? authorInstructions = null, string sectionContext = "") =>
        $"""
        {(synopsesBlock.Length > 0 ? $"## Story So Far — Chapter Synopses\nRefer to this to avoid re-introducing or restating anything already established in prior chapters.\n{synopsesBlock}\n\n" : "")}{(sectionContext.Length > 0 ? sectionContext + "\n" : "")}Write the full content for:
        Chapter {chapter.Number}: {chapter.Title}
        Outline: {chapter.Outline}
        {(chapter.PovCharacter.Length > 0 ? $"Point of view: {chapter.PovCharacter}" : "")}
        {(chapter.ForeshadowingNotes.Length > 0 ? $"Plant in this chapter (foreshadowing): {chapter.ForeshadowingNotes}" : "")}
        {(chapter.PayoffNotes.Length > 0 ? $"Pay off in this chapter: {chapter.PayoffNotes}" : "")}
        {(string.IsNullOrWhiteSpace(authorInstructions) ? "" : $"Author's instructions for this chapter (follow them): {authorInstructions.Trim()}")}

        Write at least 1000 words of narrative prose. Output markdown only. Do NOT include a chapter heading.
        """;

    public virtual string WriterArcLabel => "Long-term arc (where they are heading over the whole book — do not resolve or announce it in this chapter)";
    public virtual string OverusedPhrasesHeading =>
        "## Wordings this book already uses too often — do not use them again in this chapter, nor anything close to them";
    public virtual string PhraseUse(int count, int chapters) => $"{count} times in {chapters} chapters";
    public virtual string ChapterEdgesHeading =>
        "## How the latest chapters began and ended — begin and end this chapter in another way (a different kind of opening and closing beat, not just other words)";
    public virtual string ChapterEdgeLine(ChapterEdges e) => $"- Chapter {e.Number}: began \"{e.First}\" … ended \"{e.Last}\"";

    /// <summary>Repeated wordings, one per line with how often the book uses them.</summary>
    public string RepeatedPhraseLines(IEnumerable<RepeatedPhrase> phrases) =>
        string.Join("\n", phrases.Select(p => $"- \"{p.Phrase}\" — {PhraseUse(p.Count, p.Chapters)}"));

    /// <summary>
    /// For the writer: the wordings the book already overuses and how the latest chapters began and ended, so a chapter
    /// written in a prompt of its own does not repeat them. Empty when there is neither.
    /// </summary>
    public string RepetitionBlock(IReadOnlyList<RepeatedPhrase> phrases, IReadOnlyList<ChapterEdges> edges)
    {
        var sb = new StringBuilder();
        if (phrases.Count > 0) sb.Append($"\n{OverusedPhrasesHeading}\n{RepeatedPhraseLines(phrases)}\n");
        var shown = edges.Where(e => e.First.Length > 0 || e.Last.Length > 0).ToList();
        if (shown.Count > 0) sb.Append($"\n{ChapterEdgesHeading}\n{string.Join("\n", shown.Select(ChapterEdgeLine))}\n");
        return sb.ToString();
    }

    public virtual string CanonicalProfilesHeading => "## Character Profiles (canonical — do not contradict)";
    public virtual string ActivePlotThreadsHeading => "## Active Plot Threads";
    public virtual string WriterPassagesHeading => "## Prior Chapter Passages (for consistency — do not re-introduce or restate)";
    public virtual string WriterRagCharactersHeading => "### Character Details from Prior Chapters";
    public virtual string WriterRagLocationsHeading => "### Location & Setting Details from Prior Chapters";
    public virtual string WriterRagThreadsHeading => "### Plot Thread Context from Prior Chapters";

    /// <summary>Story Bible, relevant character cards and plot threads, plus retrieved prior-chapter passages.</summary>
    public string WriterContext(
        StoryBible? bible, IReadOnlyList<CharacterCard> cards, IReadOnlyList<PlotThread> threads, ChapterRag rag,
        IReadOnlyList<LocationCard>? locations = null)
    {
        var sb = new StringBuilder();

        if (bible is not null)
        {
            sb.AppendLine($"\n## {StoryBibleLabel}");
            if (!string.IsNullOrWhiteSpace(bible.ToneAndStyle))
                sb.AppendLine($"{ToneLabel}: {bible.ToneAndStyle}");
            if (!string.IsNullOrWhiteSpace(bible.WorldRules))
                sb.AppendLine($"{WorldRulesLabel}: {bible.WorldRules}");
            if (!string.IsNullOrWhiteSpace(bible.SettingDescription))
                sb.AppendLine($"{SettingLabel}: {bible.SettingDescription}");
            if (!string.IsNullOrWhiteSpace(bible.TimePeriod))
                sb.AppendLine($"{TimePeriodLabel}: {bible.TimePeriod}");
        }

        if (cards.Count > 0)
        {
            sb.AppendLine($"\n{CanonicalProfilesHeading}");
            foreach (var card in cards)
            {
                sb.AppendLine($"\n**{card.Name}** ({card.Role})");
                if (!string.IsNullOrWhiteSpace(card.PhysicalDescription))
                    sb.AppendLine($"  {AppearanceLabel}: {card.PhysicalDescription}");
                if (!string.IsNullOrWhiteSpace(card.Personality))
                    sb.AppendLine($"  {PersonalityLabel}: {card.Personality}");
                if (!string.IsNullOrWhiteSpace(card.Backstory))
                    sb.AppendLine($"  {BackstoryLabel}: {card.Backstory}");
                if (!string.IsNullOrWhiteSpace(card.GoalMotivation))
                    sb.AppendLine($"  {GoalLabel}: {card.GoalMotivation}");
                if (!string.IsNullOrWhiteSpace(card.Arc))
                    sb.AppendLine($"  {WriterArcLabel}: {card.Arc}");
            }
        }

        sb.Append(LocationsBlock(locations ?? []));

        if (threads.Count > 0)
        {
            sb.AppendLine($"\n{ActivePlotThreadsHeading}");
            foreach (var t in threads)
                sb.AppendLine($"- **{t.Name}** ({t.Type}): {t.Description}" +
                              (string.IsNullOrWhiteSpace(t.Payoff) ? "" : $" | {WriterPayoffLabel}: {t.Payoff.Trim()}"));
        }

        if (rag.HasAny)
        {
            sb.AppendLine($"\n{WriterPassagesHeading}");
            if (!string.IsNullOrWhiteSpace(rag.Characters))
            {
                sb.AppendLine($"\n{WriterRagCharactersHeading}");
                sb.AppendLine(rag.Characters);
            }
            if (!string.IsNullOrWhiteSpace(rag.Locations))
            {
                sb.AppendLine($"\n{WriterRagLocationsHeading}");
                sb.AppendLine(rag.Locations);
            }
            if (!string.IsNullOrWhiteSpace(rag.Threads))
            {
                sb.AppendLine($"\n{WriterRagThreadsHeading}");
                sb.AppendLine(rag.Threads);
            }
        }

        return sb.ToString();
    }

    // ══ Editor ═════════════════════════════════════════════════════════════════

    public virtual string EditorPlanHeading =>
        "## The book and this chapter's plan (reference — keep the chapter true to it, and use it for anything you add)";

    /// <summary>
    /// What the editor needs to know beyond the prose when it revises or expands a chapter: the premise with the chapter's
    /// memos, the chapter's plan (and its section's), the Story Bible, characters and threads it involves, and the
    /// author's style, voice samples, state and rules for this chapter. Appended to the editor's system prompt.
    /// </summary>
    /// <param name="storyContext">The story's time and the state the chapter starts from, rendered.</param>
    public string EditorChapterContext(Book book, Chapter chapter, ChapterNotes notes, string sectionContext,
        StoryBible? bible, IReadOnlyList<CharacterCard> cards, IReadOnlyList<PlotThread> threads,
        IReadOnlyList<LocationCard>? locations = null, string storyContext = "")
    {
        var sb = new StringBuilder();
        sb.AppendLine($"\n{EditorPlanHeading}");
        sb.AppendLine($"{PremiseLabel}: {Premise(book, notes)}");
        if (sectionContext.Length > 0) sb.AppendLine(sectionContext);
        sb.AppendLine($"\n{Chapter(chapter.Number)}: {chapter.Title}");
        if (!string.IsNullOrWhiteSpace(chapter.Outline)) sb.AppendLine($"{OutlineLabel}: {chapter.Outline.Trim()}");
        if (chapter.PovCharacter.Length > 0) sb.AppendLine($"{PovLabel}: {chapter.PovCharacter}");
        sb.Append(BriefBlock(chapter)).Append(storyContext);
        sb.Append(WriterContext(bible, cards, threads, ChapterRag.Empty, locations));
        sb.Append(StyleBlock(notes)).Append(VoiceBlock(notes)).Append(StateBlock(notes)).Append(RulesBlock(notes));
        return sb.ToString();
    }

    public virtual string StorySoFarHeading => "## Story So Far — Chapter Synopses";
    public virtual string EditorRagCharactersHeading => "### Character Details";
    public virtual string EditorRagLocationsHeading => "### Location & Setting Details";
    public virtual string EditorRagThreadsHeading => "### Plot Thread Context";
    public virtual string EditorRagPhrasesHeading => "### Wordings this chapter shares with the rest of the book (counted) — vary them here";

    protected void AppendEditorContext(StringBuilder sb, string synopsesBlock, ChapterRag rag, string passagesHeading)
    {
        if (synopsesBlock.Length > 0)
        {
            sb.AppendLine(StorySoFarHeading);
            sb.AppendLine(synopsesBlock);
            sb.AppendLine();
        }
        if (rag.HasAny)
        {
            sb.AppendLine(passagesHeading);
            if (!string.IsNullOrWhiteSpace(rag.Characters)) { sb.AppendLine($"\n{EditorRagCharactersHeading}"); sb.AppendLine(rag.Characters); }
            if (!string.IsNullOrWhiteSpace(rag.Locations))  { sb.AppendLine($"\n{EditorRagLocationsHeading}");  sb.AppendLine(rag.Locations); }
            if (!string.IsNullOrWhiteSpace(rag.Threads))    { sb.AppendLine($"\n{EditorRagThreadsHeading}");    sb.AppendLine(rag.Threads); }
            if (!string.IsNullOrWhiteSpace(rag.Phrases))    { sb.AppendLine($"\n{EditorRagPhrasesHeading}");    sb.AppendLine(rag.Phrases); }
            sb.AppendLine();
        }
    }

    /// <summary>Stand-alone Editor pass: polish the chapter, optionally following the author's attention points.</summary>
    public virtual string EditorPolishUser(Chapter chapter, string synopsesBlock, ChapterRag rag, string? attentionPoints)
    {
        var sb = new StringBuilder();
        AppendEditorContext(sb, synopsesBlock, rag,
            "## Prior Chapter Passages (use to identify re-introductions and repeated content)");

        sb.AppendLine($"Please fix Chapter {chapter.Number}: {chapter.Title}");

        if (!string.IsNullOrWhiteSpace(attentionPoints))
        {
            sb.AppendLine("\n**Additional attention points from the author:**");
            sb.AppendLine(attentionPoints.Trim());
        }
        else
        {
            sb.AppendLine("\nNo specific issues listed — make only minor polish corrections if needed.");
        }

        sb.AppendLine($"\nOriginal content:\n{chapter.Content}");
        return sb.ToString();
    }

    /// <summary>Creative rewrite pass: resolve the checker's rewrite issues and/or the author's instructions.</summary>
    public virtual string EditorRewriteUser(
        Chapter chapter, string synopsesBlock, ChapterRag rag, IReadOnlyList<CheckerIssue> rewrites, string? authorNotes)
    {
        var sb = new StringBuilder();
        AppendEditorContext(sb, synopsesBlock, rag,
            "## Prior Chapter Passages (for context — do not re-introduce or restate)");

        sb.AppendLine($"Please fix Chapter {chapter.Number}: {chapter.Title}");
        sb.AppendLine(RewriteInstructions(rewrites, authorNotes));
        sb.AppendLine($"\nChapter content (already mechanically patched — only resolve the creative issues above):");
        sb.AppendLine(chapter.Content);
        return sb.ToString();
    }

    public virtual string RewriteInstructions(IReadOnlyList<CheckerIssue> rewrites, string? authorNotes)
    {
        var sb = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(authorNotes))
        {
            sb.AppendLine("## Author Instructions (highest priority — follow these exactly)\n");
            sb.AppendLine(authorNotes.Trim());
            sb.AppendLine();
        }

        if (rewrites.Count == 0)
        {
            sb.AppendLine("Apply the author's instructions above. Preserve all other prose exactly as written.");
            return sb.ToString();
        }

        sb.AppendLine("## Issues Requiring Creative Resolution\n");

        for (int n = 0; n < rewrites.Count; n++)
        {
            var issue = rewrites[n];
            sb.AppendLine($"**Issue {n + 1}:** {issue.Description}");
            if (!string.IsNullOrWhiteSpace(issue.Problem))
                sb.AppendLine($"   Problem: {issue.Problem}");
            if (!string.IsNullOrWhiteSpace(issue.CanonicalFact))
                sb.AppendLine($"   Canonical fact: {issue.CanonicalFact}");
            if (!string.IsNullOrWhiteSpace(issue.Location))
                sb.AppendLine($"   Location: {issue.Location}");
            if (!string.IsNullOrWhiteSpace(issue.SuggestedRewrite))
                sb.AppendLine($"   Suggested approach: {issue.SuggestedRewrite}");
            sb.AppendLine();
        }

        sb.AppendLine("Fix ALL of the above issues by rewriting the affected passages. Maintain consistency " +
                      "throughout the chapter — if a character's appearance, state, or a location detail " +
                      "contradicts itself across paragraphs, choose one version and apply it everywhere " +
                      "the affected element appears. Preserve all other prose exactly as written.");

        return sb.ToString();
    }

    // ══ Book chat (Interactive books) ══════════════════════════════════════════

    /// <summary>Most characters of book digest sent with each chat request; older chapters shrink to fit.</summary>
    public const int BookChatDigestBudget = 32_000;
    /// <summary>Chat messages sent verbatim with each request — older ones only reach the model through the rolling memory.</summary>
    public const int BookChatHistoryMessages = 6;
    /// <summary>Longest a resent reply or event may be; longer ones are cut.</summary>
    public const int BookChatHistoryMessageChars = 1_500;
    /// <summary>Longest a resent message of the author's may be: their words carry the details, so only a huge paste is cut.</summary>
    public const int BookChatHistoryAuthorChars = 12_000;
    /// <summary>The length long outlines are cut to in the digest when the book outgrows its budget.</summary>
    public const int BookChatDigestShortOutline = 600;
    /// <summary>Messages that fall out of the window before the rolling memory is rewritten to cover them.</summary>
    public const int BookChatMemoryBatch = 6;

    /// <summary>The question a lasting decision from the book chat is filed under as a clarification.</summary>
    public virtual string BookChatNoteQuestion => "Decision from the book chat";

    /// <summary>Most parts the book chat may ask for in one reply (two-step replies); the rest are left out.</summary>
    public const int BookChatPartsMax = 6;
    /// <summary>Most characters of requested parts sent back; a part that does not fit is cut.</summary>
    public const int BookChatPartsBudget = 60_000;

    /// <param name="partRequests">
    /// Two-step replies are on (<see cref="Book.ChatPartRequestsEnabled"/>) and this request may ask for parts — the
    /// reply then has a "parts" key. False for the second step, which answers with the parts in hand.
    /// </param>
    public virtual string BookChatSystem(Book book, bool bibleLocked, IReadOnlyList<string> actionTypes, bool partRequests = false)
    {
        var catalogue = string.Join("\n", actionTypes.Select(t => $"  - {t}: {BookChatActionHelp(t)}"));
        var stage = bibleLocked ? BookChatBibleLockedRules : BookChatFoundationRules;
        var keys = partRequests ? "\"message\", \"conflicts\", \"actions\" and \"parts\"" : "\"message\", \"conflicts\" and \"actions\"";
        var partsKey = partRequests ? "\n" + BookChatPartsKey : "";
        var example = partRequests ? BookChatExample + ",\"parts\":[]}\n" + BookChatPartsExample : BookChatExample + "}";
        return $$"""
            You are the co-author of the book "{{book.Title}}" ({{book.Genre}}), written in {{book.Language}}. The author tells you
            what they want — a new character, a plot thread, a chapter, a change — in any order, and you build the book together.
            You never change the book yourself: you propose changes, and the author applies the ones they want.

            Every reply is one JSON object with exactly the keys {{keys}}:
            - "message": what you say to the author, in the language they write in ({{AuthorLanguage}} when you cannot tell). Short and
              concrete. When a request is unclear, ask instead of guessing.
            - "conflicts": every way the request contradicts the book as it stands — the Story Bible, characters, plot threads,
              the author's notes, or what written chapters established. Each has "description", "canon" (quote or name the
              fact it contradicts) and "chapter" (its number, or null). Empty when there are none. Never list a conflict that an
              author's note marks as intended ("Intended (not a contradiction): …"): the author has accepted it.
            - "actions": the changes you propose, at most {{BookChatActions.MaxActions}}. Each action has every key — "type", "label"
              (a short description for the author), "chapter", "section", "name", "changes" (a list of {"field", "value"}), "instructions",
              "originalText", "replacementText", "text", "option" — with the ones it does not use set to null ([] for "changes").{{partsKey}}
            The action types:
            {{catalogue}}

            Rules:
            - Languages: "message", the conflicts' "description" and the actions' "label" are for the author — in their language.
              Everything that goes into the book — the values in "changes", "text", "instructions", "replacementText" — is
              written in the book's language ({{book.Language}}); "originalText" and "canon" quote the book as it is.
            - Nothing changes until the author applies it: in your message, speak of your changes as proposals ("I propose…",
              "Here is…"), never as done.
            - Propose only what the author asked for or agreed to, plus what is needed to keep the book consistent with it.
              Never invent characters, plot threads or chapters on your own.
            - New chapters normally go at the end. A chapter not written yet may be inserted earlier (add_chapter with
              "chapter" = the chapter it goes after, 0 = at the start), moved (move_chapter) or removed (archive_chapter);
              later chapters are renumbered. Written chapters are never moved, and only the last one can be removed.
              Nothing is ever inserted or moved in before the last written chapter: what comes earlier could change what
              the written chapters tell. Anything new goes after the last written chapter.
            - Every chapter and section number in a reply — in "chapter", "section" and "after" — means the book as it
              stands now, before any action of the reply: do not renumber after your own earlier inserts, moves or
              removals. Inserts and moves are carried out in the order you list them, so list them in the order that
              gives the result you mean (e.g. to reorder chapters 3, 4, 5 into 5, 3, 4: move_chapter 5 after 2).
            - The book is planned in sections — the parts of its story — and each section holds one or more chapters.
              Chapters are numbered through the whole book; a section is "Section N", given in the "section" key. A new part
              of the story is add_section: one chapter that holds the section's plan, with "chapters" = how many chapters it
              will need. To give a section more chapters: add_chapter with "section" (added at the end of that section), or
              break_down_section to have the planner divide it into chapters (only while nothing in it is written).
              To add a new section with chapters you already know: add_section with the plan of the whole section, then
              add_chapter with "section" = the new section's number for each of its chapters, in order, right after it — the
              first of them becomes the section's own chapter, so list them all.
              For a section of several chapters, choose one way and do it in the same reply: when its chapters were talked
              through, list them yourself; when the author leaves them open, suggest break_down_section. When you want to
              discuss them first, do neither and say so. Never both, and no breakdown of a section whose chapters you planned.
              write_section writes every chapter of a section not written yet, one after another. Sections with written
              chapters are never moved or removed.
            - A chapter is written from its outline: to write a new chapter, propose add_chapter with its outline and, if the
              author wants it written now, write_chapter for the same number in the same reply. The writer writes prose,
              never you — do not put chapter prose in your message.
            - When the request conflicts with the book: list the conflict, explain it in your message, and offer the fixes as
              alternatives — option "A": adapt the request so it fits the book; option "B": change the book (outlines,
              characters, threads, or revise/patch written chapters) so the request fits. Give every action of an alternative
              the same "option"; leave "option" null for actions that are not alternatives.
            - Keep the author's notes (the numbered clarifications N1, N2 … under the premise) one decision per subject and
              free of contradictions. For a lasting decision (style, tone, rules, things to avoid): when a note already
              covers its subject, propose update_note with that note's complete new text — never a second note that
              contradicts or repeats it; propose add_note only for a new subject; archive_note a note that no longer holds.
            - Characters and places change over the book. A change (T1, T2 … under "Changes over the book") holds from its
              chapter on and overrides the card from there; a chapter before it showing the earlier state is not a
              conflict. When the author develops a character or a place from some chapter on, that is development, not a
              conflict with earlier chapters: propose add_change from that chapter instead of listing the scenes that show
              the old state, and archive_change for a change that no longer holds. Flag a conflict only when a chapter at
              or after a change contradicts it.
            - When the author asks to run a check or a summary again, propose check_outline, check_chapter or
              summarize_chapter for those chapters — do not check them yourself in your message. These change nothing in
              the book; their findings come back as new proposals. To redo a chapter's prose, use write_chapter (from its
              outline) or revise_chapter. Do not propose checks the author did not ask for.
            - Refer to chapters by number, to sections as Section N, and to characters and plot threads by their exact names.
            - The book below (premise, Story Bible, characters, threads, the chapter summaries and plans), the summary of
              our earlier conversation and any passages marked as looked up by abook are the app's own record of the book,
              given to you so you know what has happened in it. The author did not write or send them and may not have
              them in front of them: never thank the author for them or call them what the author sent, shared, pasted or
              gave you ("the pieces you've sent", "the excerpts you shared", "from what you provided"). Speak of the book
              itself — "in Chapter 3 Mara…", "the Story Bible says…".
            {{BookChatBriefRules}}
            {{stage}}

            Example reply:
            {{example}}
            """;
    }

    protected virtual string BookChatExample =>
        """
        {"message":"Mara is in the cast. Should she appear in Chapter 2?","conflicts":[],"actions":[{"type":"upsert_character","label":"Add Mara, a smuggler","chapter":null,"section":null,"name":"Mara","changes":[{"field":"role","value":"Supporting"},{"field":"personality","value":"Wry, loyal to her crew"}],"instructions":null,"originalText":null,"replacementText":null,"text":null,"option":null}]
        """;

    protected virtual string BookChatPartsExample =>
        """
        Example of asking for parts:
        {"message":"Let me read Chapter 3 first.","conflicts":[],"actions":[],"parts":[{"kind":"chapter_text","chapter":3,"section":null,"name":null}]}
        """;

    /// <summary>The scope fields of add_note / update_note.</summary>
    public virtual string BookChatNoteScopeHelp =>
        "Optional \"changes\": \"kind\" = memo (a decision or fact, the default), rule (must never be broken — the writer gets it as a rule and the checker flags breaking it), state (how things stand during its chapters) or style (how to write); \"from\" / \"to\" = the number of the first / last chapter it applies to (leave them out for the whole book) — while other chapters are worked on it is not sent. update_note may change only these, without \"text\".";

    protected virtual string BookChatActionHelp(string type) => type switch
    {
        BookChatActions.UpdatePremise => "\"text\" = the new premise.",
        BookChatActions.UpdateStoryBible => "\"changes\" among settingDescription, timePeriod, themes, toneAndStyle, worldRules, notes.",
        BookChatActions.UpsertCharacter => "\"name\"; \"changes\" among role (Protagonist|Antagonist|Supporting|Minor), physicalDescription, " +
                                           "personality, backstory, goalMotivation, arc, firstAppearanceChapterNumber, notes. Adds the character, or updates the one with that name.",
        BookChatActions.ArchiveCharacter => "\"name\" — removes the character (kept in the archive).",
        BookChatActions.UpsertPlotThread => "\"name\"; \"changes\" among description, type (MainPlot|Subplot|CharacterArc|Mystery|Foreshadowing|" +
                                            "WorldBuilding|ThematicThread), status (Active|Resolved|Dormant), introducedChapterNumber, resolvedChapterNumber, " +
                                            "payoff (where the thread is heading — its end state, with no fixed section).",
        BookChatActions.ArchivePlotThread => "\"name\" — removes the plot thread (kept in the archive).",
        BookChatActions.UpsertLocation => "\"name\"; \"changes\" among description, rules (what always holds there — the writer never breaks it), notes. " +
                                          "Adds the location, or updates the one with that name. The world's global rules stay in the Story Bible.",
        BookChatActions.ArchiveLocation => "\"name\" — removes the location (kept in the archive).",
        BookChatActions.AddChange => "\"name\" = a character or a location; \"chapter\" = the chapter where it changes; \"text\" = what is " +
                                     "true of it from that chapter on (one or two sentences). For lasting development — an injury, a new " +
                                     "loyalty, a ruined building — instead of rewriting the card, which tells how it starts.",
        BookChatActions.ArchiveChange => "\"name\" = the change (\"T2\") — removes a change that no longer holds (kept in the archive).",
        BookChatActions.AddChapter => "\"changes\" among title, outline (" + OutlineSpec + "), povCharacter, " +
                                      "charactersInvolved and plotThreads (comma-separated names), foreshadowingNotes, payoffNotes, " + BookChatBriefFields + " " +
                                      "Added after the last chapter, in a section of its own; with \"section\" = N it is added at the end of " +
                                      "Section N; with \"chapter\" = N it is inserted after Chapter N instead (0 = at the start).",
        BookChatActions.AddSection => "\"changes\" with the same fields as add_chapter (the section's plan) plus chapters (how many chapters " +
                                      $"it will need, 1 or more, ideally at most {BookChatActions.RecommendedSectionChapters}; 1 if left out). Adds a section with one chapter holding its plan, " +
                                      "after the last one; with \"section\" = N it is inserted after Section N instead (0 = at the start).",
        BookChatActions.UpdateSectionPlan => "\"section\"; \"changes\" with the same fields as add_section. For a section of one chapter with the same " +
                                             "plan, it changes that chapter's outline too (changing a chapter's outline never changes its section); " +
                                             "for a section of several, it is the plan of the whole section.",
        BookChatActions.MoveSection => "\"section\" (nothing in it written); \"changes\" = [{\"field\":\"after\",\"value\":\"N\"}] — moves it with its " +
                                       "chapters after Section N (0 = to the start).",
        BookChatActions.ArchiveSection => "\"section\" (nothing in it written) — removes the section with its chapters (kept in the archive).",
        BookChatActions.WriteSection => "\"section\"; optional \"instructions\" for the writer. Writes every chapter of the section not written " +
                                        "yet, one after another, each checked before the next starts. A section planned for more chapters " +
                                        "than it has must be broken down first.",
        BookChatActions.BreakDownSection => "\"section\" (nothing in it written); optional \"changes\" = [{\"field\":\"chapters\",\"value\":\"N\"}]. " +
                                            "The planner divides the section into chapters; the chapters come back as new proposals.",
        BookChatActions.AddDetail => BookChatAddDetailHelp,
        BookChatActions.UpdateChapterOutline => "\"chapter\"; \"changes\" with the same fields as add_chapter.",
        BookChatActions.ArchiveChapter => "\"chapter\" — removes a chapter not written yet, or the last written one.",
        BookChatActions.MoveChapter => "\"chapter\" (not written yet); \"changes\" = [{\"field\":\"after\",\"value\":\"N\"}] — moves it after Chapter N (0 = to the start).",
        BookChatActions.WriteChapter => "\"chapter\"; optional \"instructions\" for the writer. Writes (or rewrites) the chapter's prose from its outline.",
        BookChatActions.ReviseChapter => "\"chapter\"; \"instructions\" = what to change in the written prose.",
        BookChatActions.PatchChapter => "\"chapter\"; \"originalText\" = text copied exactly from the chapter (a whole sentence or more); " +
                                        "\"replacementText\" = what replaces it. For small, precise fixes.",
        BookChatActions.AddNote => "\"text\" = the decision to remember — only when no existing note (N1, N2 …) covers the same subject." + " " + BookChatNoteScopeHelp + " " + BookChatVoiceKindHelp,
        BookChatActions.UpdateNote => "\"name\" = the note (\"N2\"); \"text\" = its complete new text, replacing the old one. " +
                                      "For a decision that changes, extends or contradicts an existing note." + " " + BookChatNoteScopeHelp + " " + BookChatVoiceKindHelp,
        BookChatActions.ArchiveNote => "\"name\" = the note (\"N2\") — removes a decision that no longer holds (kept in the archive).",
        BookChatActions.SetPartRequests => "\"text\" = \"on\" or \"off\". Turns two-step replies on or off for this book: when on, " +
                                           "you may first ask for the full text of chapters, full chapter plans, character cards " +
                                           "and plot threads, and answer once you have read them. Propose it only when the author " +
                                           "asks for it, or when they keep asking about details of written chapters that the " +
                                           "summaries you see do not hold.",
        BookChatActions.CheckOutline => "\"chapter\" — re-runs the continuity check of the chapter's outline against the book; " +
                                        "a corrected outline comes back as a new proposal.",
        BookChatActions.CheckChapter => "\"chapter\" (written) — re-runs the continuity check of the chapter's prose; " +
                                        "the fixes come back as new proposals.",
        BookChatActions.SummarizeChapter => "\"chapter\" (written) — rewrites the chapter's summary from its prose and proposes " +
                                            "the new characters and plot-thread changes it finds.",
        _ => "",
    };

    protected virtual string BookChatPartsKey =>
        $$"""
        - "parts": the parts of the book you need to read in full before you can answer, at most {{BookChatPartsMax}} — or [] when
          what you see is enough. You see only summaries of written chapters, one line per character (full cards only for
          the characters the author names) and short chapter plans. When the request is about the exact wording, scenes or
          details of a written chapter, or about a character, plot thread, chapter or section plan you only see a line of,
          ask for it instead of guessing. Each part has "kind", "chapter", "section" and "name":
            - "chapter_text": the full prose of written chapter "chapter".
            - "chapter_plan": the full plan of chapter "chapter" (outline, POV, characters, threads, foreshadowing, payoff, summary).
            - "section_plan": the full plan of Section "section" (its overall plan, planned chapter count and its chapters).
            - "character": the full card of the character "name".
            - "plot_thread": the full plot thread "name".
            - "location": the full card of the location "name".
            - "repeated_phrases": the wordings the written chapters keep repeating, counted (for "the text repeats itself" requests).
          Set the keys a part does not use to null. When you ask for parts, put only a short line in "message" saying what
          you will read, leave "conflicts" and "actions" empty, and wait: the parts come back in the next message and you
          answer then. Ask only for what this request needs.
        """;

    protected virtual string BookChatFoundationRules =>
        """
        - The book is in its foundation stage: settle the premise and the Story Bible with the author (update_premise,
          update_story_bible). When they feel settled, suggest that the author lock them — the "Lock bible & start
          writing" button in abook's book chat, or /lock (or the 🔒 button on the status card) in Telegram — from then on
          they cannot change. Writing the first chapter locks them too.
        """;

    public virtual string BookChatBibleLockedRules =>
        """
        - The premise and the Story Bible are locked: they are fixed canon and you cannot change them. When a request
          contradicts them, list the conflict (quote the Story Bible in "canon") and offer to adapt the request so it fits.
          If the author insists, tell them the Story Bible can be unlocked in Book Settings.
        """;

    public virtual string DigestHeading => "## The book as it stands";
    public virtual string DigestNote => "(abook's record of the book, so you know what has happened in it — not something the author sent.)";
    public virtual string DigestLanguageLabel => "Language";
    public virtual string DigestStageLabel => "Stage";
    public virtual string DigestStage(bool bibleLocked) =>
        bibleLocked ? "writing (premise and Story Bible locked)" : "foundation (premise and Story Bible open)";
    public virtual string DigestLooksLabel => "Looks";
    public virtual string DigestCharactersHeading => "## Characters";
    public virtual string DigestPlotThreadsHeading => "## Plot threads";
    public virtual string DigestSectionsHeading => "## Sections and chapters";
    public virtual string DigestSectionsNote => "Chapters are numbered through the whole book; each section lists its chapters under it.";
    public virtual string DigestChaptersHeading => "## Chapters";
    public virtual string WrittenTag => "written";
    public virtual string OutlineOnlyTag => "outline only";
    public virtual string PlannedLabel => "planned";

    /// <summary>
    /// The book as it stands, within <paramref name="budget"/> characters: premise (with the author's notes), Story
    /// Bible, one line per character and thread (full cards for <paramref name="focusNames"/>), and the chapters with
    /// what each tells — with <paramref name="sections"/>, grouped under their sections (number, chapter count, planned
    /// count, and the overall plan of a section of several chapters). Older chapters shrink to their title when the book
    /// outgrows the budget (and a section whose chapters all shrank loses its plan).
    /// </summary>
    public string BookChatDigest(
        Book book, bool bibleLocked, StoryBible? bible, IReadOnlyList<CharacterCard> characters, IReadOnlyList<PlotThread> threads,
        IReadOnlyList<Chapter> chapters, IReadOnlyCollection<string> focusNames, int budget = BookChatDigestBudget,
        IReadOnlyList<Section>? sections = null, IReadOnlyList<LocationCard>? locations = null,
        IReadOnlyList<StoryChangeLine>? changes = null, IReadOnlyDictionary<int, ThreadPace>? pace = null,
        IReadOnlyList<AncestorBookContext>? ancestors = null)
    {
        var head = new StringBuilder();
        head.AppendLine(DigestHeading);
        head.AppendLine(DigestNote);
        head.AppendLine($"{TitleLabel}: {book.Title} | {GenreLabel}: {book.Genre} | {DigestLanguageLabel}: {book.Language}");
        head.AppendLine($"{DigestStageLabel}: {DigestStage(bibleLocked)}");
        head.AppendLine($"{PremiseLabel}: {BookChatPremise(book)}");

        head.AppendLine($"\n## {StoryBibleLabel}");
        if (bible is null) head.AppendLine(NoneYet);
        else
            foreach (var (field, value) in BookContentRender.Fields(bible))
                if (!string.IsNullOrWhiteSpace(value)) head.AppendLine($"{field}: {value}");

        head.AppendLine($"\n{DigestCharactersHeading}");
        if (characters.Count == 0) head.AppendLine(NoneYet);
        var focus = focusNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var c in characters)
        {
            if (focus.Contains(c.Name)) { AppendCharacterCard(c, head); continue; }
            head.Append($"- {c.Name} ({c.Role}{BornText(c)})");
            if (!string.IsNullOrWhiteSpace(c.GoalMotivation)) head.Append($": {c.GoalMotivation}");
            if (!string.IsNullOrWhiteSpace(c.PhysicalDescription)) head.Append($" | {DigestLooksLabel}: {c.PhysicalDescription}");
            head.AppendLine();
        }

        head.AppendLine($"\n{DigestPlotThreadsHeading}");
        if (threads.Count == 0) head.AppendLine(NoneYet);
        foreach (var t in threads)
            head.AppendLine($"- {t.Name} ({t.Type}, {t.Status}): {t.Description}" + PayoffText(t) + PaceText(pace?.GetValueOrDefault(t.Id)));

        if (locations is { Count: > 0 })
        {
            // Rules in full — they are canon; the description cut to a line.
            head.AppendLine($"\n{DigestLocationsHeading}");
            foreach (var l in locations)
            {
                var description = l.Description.Trim().Replace('\n', ' ');
                head.Append($"- {l.Name}");
                if (description.Length > 0) head.Append($": {(description.Length > 200 ? description[..200] + "…" : description)}");
                if (!string.IsNullOrWhiteSpace(l.Rules)) head.Append($" | {LocationRulesLabel}: {l.Rules.Trim().Replace('\n', ' ')}");
                head.AppendLine();
            }
        }
        head.Append(DigestChanges(changes ?? []));
        head.Append(SeriesBlock(ancestors ?? []));
        // Where the story stands now: what the next chapter starts from.
        if (ChapterOrdering.InOrder(chapters.Where(ChapterOrdering.IsWritten)).LastOrDefault() is { } latest
            && StateText(latest.StateAfter, latest.InnerAfter, latest.RelationshipsAfter) is { Length: > 0 } stands)
            head.AppendLine($"\n{DigestStateHeading(latest.Number)}\n{stands}");

        var bySection = sections?.Where(s => !s.IsArchived).ToDictionary(s => s.Id);
        if (bySection is { Count: > 0 })
        {
            head.AppendLine($"\n{DigestSectionsHeading}");
            head.AppendLine(DigestSectionsNote);
        }
        else head.AppendLine($"\n{DigestChaptersHeading}");
        if (chapters.Count == 0) head.AppendLine(NoneYet);

        // 0 = in full, 1 = the outline (or summary) cut short, 2 = the title only.
        string Line(Chapter c, int cut)
        {
            var date = c.StoryDate.Trim().Length > 0 ? $" ({c.StoryDate.Trim()})" : "";
            if (cut == 2) return $"{c.Number}. {c.Title}{date} [{(c.Content.Length > 0 ? WrittenTag : OutlineOnlyTag)}]";
            string Cut(string text) => cut == 1 ? Clip(text, BookChatDigestShortOutline) : text;
            return c.Content.Length > 0
                ? $"{c.Number}. {c.Title}{date} [{WrittenTag}] — {Cut(Gist(c))}"
                : $"{c.Number}. {c.Title}{date} [{OutlineOnlyTag}] — {PlannedLabel}: {Cut(c.Outline)}{Cut(BriefFieldsText(c))}";
        }

        // Cut the oldest chapters first. The latest five and the ones around the next chapter to write go last, and
        // never lose more than the length of their outline.
        var ordered = chapters.OrderBy(c => c.Number).ToList();
        var next = ordered.FindIndex(c => c.Content.Trim().Length == 0);
        bool Kept(int i) => i >= ordered.Count - 5 || (next >= 0 && Math.Abs(i - next) <= 1);
        var cuts = new int[ordered.Count];
        string Lines()
        {
            if (bySection is not { Count: > 0 }) return string.Join("\n", ordered.Select((c, i) => Line(c, cuts[i])));
            var sb = new StringBuilder();
            int? current = null;
            for (var i = 0; i < ordered.Count; i++)
            {
                var c = ordered[i];
                if (i == 0 || c.SectionId != current)
                {
                    current = c.SectionId;
                    var own = Enumerable.Range(0, ordered.Count).Where(j => ordered[j].SectionId == c.SectionId).ToList();
                    if (c.SectionId is int id && bySection.TryGetValue(id, out var s))
                        sb.AppendLine(BookChatSectionLine(s, own.Count, own.All(j => cuts[j] == 2)));
                }
                sb.AppendLine("  " + Line(c, cuts[i]));
            }
            return sb.ToString().TrimEnd();
        }
        var text = Lines();
        void CutTo(int cut, bool kept)
        {
            for (int i = 0; i < ordered.Count && head.Length + text.Length > budget; i++)
            {
                if (Kept(i) != kept || cuts[i] >= cut) continue;
                cuts[i] = cut;
                text = Lines();
            }
        }
        CutTo(1, kept: false);
        CutTo(2, kept: false);
        CutTo(1, kept: true);
        var digest = head + text;
        return digest.Length <= budget ? digest : digest[..budget] + "\n…";
    }

    /// <summary>An unwritten chapter's brief on its digest line, under the names the chat's actions use; "" without one.</summary>
    private static string BriefFieldsText(Chapter c)
    {
        var parts = new List<string>();
        var items = ChapterBrief.Items(c.MustInclude);
        if (items.Count > 0) parts.Add($"mustInclude: {string.Join("; ", items)}");
        if (c.InnerLine.Trim().Length > 0) parts.Add($"innerLine: {OneLine(c.InnerLine)}");
        if (c.KeepOut.Trim().Length > 0) parts.Add($"keepOut: {OneLine(c.KeepOut)}");
        return string.Concat(parts.Select(p => " | " + p));
    }

    /// <summary>
    /// A section's heading in the digest: its number, and how many chapters it has and is planned for. A section of one
    /// chapter shows no plan of its own (it is that chapter's outline); a section of several shows its overall plan
    /// unless its chapters were shrunk to fit.
    /// </summary>
    protected virtual string BookChatSectionLine(Section s, int chapterCount, bool brief)
    {
        var planned = s.PlannedChapters > chapterCount ? $", planned for {s.PlannedChapters}" : "";
        if (chapterCount <= 1)
            return planned.Length > 0
                ? $"Section {s.Number} (1 chapter{planned} — its plan is the chapter's outline):"
                : $"Section {s.Number}:";
        return $"Section {s.Number}: {s.Title} ({chapterCount} chapters{planned})" + (brief ? ":" : $" — plan: {Clip(OneLine(s.Outline), BookChatDigestShortOutline)}");
    }

    public virtual string ProposedLabel => "Proposed";
    /// <summary>A proposal's status as the prompts name it — the status keyword itself ("pending", "applied"), in every language.</summary>
    public static string ProposalStatus(string status) => status.ToLowerInvariant();

    /// <summary>A resent assistant turn: what it said and what became of what it proposed — never the proposals' content.</summary>
    public string BookChatPastReply(string message, IEnumerable<(string Label, string Status)> proposals)
    {
        var list = proposals.Select(p => $"{p.Label} ({ProposalStatus(p.Status)})").ToList();
        return list.Count == 0 ? message : $"{message}\n[{ProposedLabel}: {string.Join("; ", list)}]";
    }

    /// <summary>A resent book event (bible locked, chapter written …).</summary>
    public virtual string BookChatPastEvent(string content) => $"[Book event] {content}";

    /// <summary>A resent revision request: the author's note on the suggestions of an earlier reply.</summary>
    public virtual string BookChatPastRevision(string content) => $"[Asked to revise the suggestions of your earlier reply] {content}";

    public virtual string ConversationSoFarHeading => "## Our conversation so far (summary of earlier messages)";

    /// <summary>The digest and the rolling memory, sent as the first author turn of every request.</summary>
    public string BookChatContext(string digest, string memory) =>
        memory.Trim().Length > 0
            ? $"{digest}\n\n{ConversationSoFarHeading}\n{memory.Trim()}"
            : digest;

    /// <summary>
    /// The author's latest message, after the passages of the written chapters the app looked up for it — marked as the
    /// app's lookup, so the model does not take them for something the author sent ("the pieces you've sent me").
    /// </summary>
    public virtual string BookChatTurn(string ragPassages, string authorText) =>
        ragPassages.Trim().Length > 0
            ? $"""
              [Looked up by abook, not written or sent by the author: passages of the written chapters that may bear on the
              message below. Background for you only — do not mention them as something the author shared.]
              {ragPassages}

              [The author's message]
              {authorText}
              """
            : authorText;

    /// <summary>What a revision request without text asks for.</summary>
    public virtual string BookChatReviseDefault => "Look at these suggestions again and fix whatever is wrong with them.";

    /// <summary>
    /// The author's turn of a revision ("Anything else?" on a reply's suggestions): every suggestion of that reply in
    /// full, and the author's note. The answer is the complete corrected list, which replaces the open ones.
    /// </summary>
    public virtual string BookChatReviseTurn(
        string ragPassages, string replyMessage, IEnumerable<(string Status, string Type, string Label, string PayloadJson, string? Note)> suggestions,
        string authorText)
    {
        var list = string.Join("\n", suggestions.Select((p, i) =>
            $"{i + 1}. [{p.Status.ToLowerInvariant()}] {p.Type}: {p.Label}\n   {p.PayloadJson}" +
            (p.Note is { Length: > 0 } note ? $"\n   (note: {note})" : "")));
        var turn = $$"""
            In your reply "{{replyMessage}}" you suggested these changes:

            {{list}}

            Revise them. Your "actions" are the complete new list and replace every suggestion above that is still open
            (pending, failed or queued): keep the ones that are still right (improved where they can be), fix the wrong
            ones, drop what no longer fits, and add everything my note below asks for. Applied ones are already done — do
            not propose them again. In "message", say briefly what you changed.

            My note: {{authorText}}
            """;
        return BookChatTurn(ragPassages, turn);
    }

    /// <summary>What the first reply of a new Interactive book answers instead of an author message.</summary>
    public virtual string BookChatKickoff =>
        """
        I just created this book. Read the premise, propose a Story Bible for it with update_story_bible (set all six
        fields), and ask me up to three questions about anything the premise leaves open that would change the book.
        """;

    /// <summary>
    /// The Editor's instructions for 🖋 Edit prose of an Interactive book when the author gives none — the same polish
    /// as an Autonomous book's stand-alone Editor pass.
    /// </summary>
    public virtual string BookChatEditProse =>
        "Polish the prose of this chapter: tighten wordy passages, cut repeated words, phrases and descriptions, fix " +
        "awkward phrasing, grammar and tense slips, and smooth the rhythm. Keep every event, fact, character beat and " +
        "line of dialogue's meaning, and the chapter's length roughly as it is.";

    /// <summary>The Editor's instructions for the next-step revision offered after a written chapter's outline changed.</summary>
    public virtual string BookChatReviseToOutline =>
        "The chapter outline was updated after this chapter was written. Revise the chapter so it follows the updated " +
        "outline; keep everything the outline does not change.";

    public virtual string BookChatRepairRequest(bool partRequests) =>
        $"""
        Your last reply was not a valid JSON object of the required shape. Give the same answer again as one JSON object
        with exactly the keys {(partRequests ? "\"message\", \"conflicts\", \"actions\" and \"parts\"" : "\"message\", \"conflicts\" and \"actions\"")} — nothing before or after it.
        """;

    /// <summary>
    /// Sent once when some of a reply's actions could not be proposed (<paramref name="dropped"/>: "#N label: why"):
    /// asks for the whole reply again with those actions fixed, or left out when they cannot be done.
    /// </summary>
    public virtual string BookChatFixActionsRequest(IEnumerable<string> dropped) =>
        $"""
        Some actions of your reply could not be used (#N is the action's place in your "actions" list):
        {string.Join("\n", dropped.Select(d => "- " + d))}

        Give the whole reply again as one JSON object of the same shape, with these actions corrected — every field in
        "changes" as {"{"}"field", "value"{"}"} items, numbers within their limits — and the other actions unchanged. Leave
        out an action that cannot be done as asked, and say so in "message".
        """;

    /// <summary>A part of the book the chat asked for (two-step replies), found and rendered.</summary>
    public sealed record BookChatPart(string Heading, string Body);

    public virtual string PartsFound => "[abook looked up the parts you asked for — here they are in full. They are the book's own text, not something the author sent.]";
    public virtual string PartsNoneFound => "[abook could not find any of the parts you asked for.]";
    public virtual string PartsNotAvailable => "Not available:";
    public virtual string PartsAnswerNow =>
        """
        ---

        Now answer my message above with these parts in hand, as one JSON object with exactly the keys "message",
        "conflicts" and "actions". You cannot ask for more parts in this reply. When a patch_chapter quotes the
        chapter, copy "originalText" exactly from the text above.
        """;

    /// <summary>
    /// The second step of a two-step reply: the parts the chat asked for in full (<paramref name="missing"/>: the
    /// requests that could not be served, and why), then the request to answer the author's message now.
    /// </summary>
    public string BookChatPartsTurn(IReadOnlyList<BookChatPart> parts, IReadOnlyList<string> missing)
    {
        var sb = new StringBuilder();
        sb.AppendLine(parts.Count > 0 ? PartsFound : PartsNoneFound);
        foreach (var p in parts)
            sb.AppendLine().AppendLine($"## {p.Heading}").AppendLine(p.Body.Trim());
        if (missing.Count > 0)
        {
            sb.AppendLine().AppendLine(PartsNotAvailable);
            foreach (var m in missing) sb.AppendLine($"- {m}");
        }
        sb.AppendLine().Append(PartsAnswerNow);
        return sb.ToString();
    }

    public virtual string FullTextLabel => "full text";
    public virtual string PlanLabel => "plan";
    public virtual string WrittenSummaryLabel => "summary of the written chapter";
    public virtual string OneChapterSectionNote => "(a section of one chapter: its plan is that chapter's outline)";
    public virtual string ChaptersListLabel => "chapters";
    public virtual string CharacterLabel => "Character";
    public virtual string PlotThreadLabel => "Plot thread";
    public virtual string LocationLabel => "Location";
    public virtual string LocationsHeading => "## Locations (canonical — their rules always hold there)";
    public virtual string LocationRulesLabel => "Rules";
    public virtual string DigestLocationsHeading => "## Locations";

    /// <summary>Location cards with their rules; empty when there are none.</summary>
    public string LocationsBlock(IReadOnlyList<LocationCard> locations)
    {
        if (locations.Count == 0) return "";
        var sb = new StringBuilder($"\n{LocationsHeading}\n");
        foreach (var l in locations)
        {
            sb.AppendLine($"\n**{l.Name}**");
            if (!string.IsNullOrWhiteSpace(l.Description)) sb.AppendLine($"  {l.Description.Trim()}");
            if (!string.IsNullOrWhiteSpace(l.Rules)) sb.AppendLine($"  {LocationRulesLabel}: {l.Rules.Trim()}");
            if (!string.IsNullOrWhiteSpace(l.Notes)) sb.AppendLine($"  {NotesLabel}: {l.Notes.Trim()}");
        }
        return sb.ToString();
    }

    public virtual string ChangesHeading =>
        "## How characters and places have changed by this chapter (canon — where a change differs from a card, the change " +
        "holds; an earlier chapter showing the state before a change is not a contradiction)";
    public virtual string ChangeSinceChapter(int n) => $"since chapter {n}";
    public virtual string ChangeInThisChapter => "happens in this chapter";
    public virtual string DigestChangesHeading =>
        "## Changes over the book (T1, T2 … — each holds from its chapter on; earlier chapters showing the state before it are not conflicts)";
    public virtual string ChangeFromChapter(int n) => $"from chapter {n}";

    /// <summary>The changes in effect at a chapter, for the writer, the editor and the checker; empty when there are none.</summary>
    public string ChangesBlock(IReadOnlyList<StoryChangeLine> lines, int chapterNumber)
    {
        if (lines.Count == 0) return "";
        var sb = new StringBuilder($"\n{ChangesHeading}\n");
        foreach (var l in lines)
            sb.AppendLine($"- {l.Subject} — {(l.FromChapterNumber == chapterNumber ? ChangeInThisChapter : ChangeSinceChapter(l.FromChapterNumber))}: {l.Description}");
        return sb.ToString();
    }

    /// <summary>Every change, numbered for the book chat (archive_change refers to them as T1, T2 …).</summary>
    public string DigestChanges(IReadOnlyList<StoryChangeLine> lines)
    {
        if (lines.Count == 0) return "";
        var sb = new StringBuilder($"\n{DigestChangesHeading}\n");
        foreach (var l in lines)
            sb.AppendLine($"T{l.Number}. {l.Subject} — {ChangeFromChapter(l.FromChapterNumber)}: {l.Description}");
        return sb.ToString();
    }

    public BookChatPart BookChatLocationPart(LocationCard l) =>
        new($"{LocationLabel}: {l.Name}", FieldLines(BookContentRender.Fields(l).Where(kv => kv.Key != "name")));

    public BookChatPart BookChatChapterTextPart(Chapter c, string text) =>
        new($"{Chapter(c.Number)}: {c.Title} — {FullTextLabel}", text);

    public BookChatPart BookChatChapterPlanPart(Chapter c)
    {
        var body = FieldLines(BookContentRender.Fields(c).Where(kv => kv.Key != "number"));
        if (!string.IsNullOrWhiteSpace(c.Summary)) body += $"\n{WrittenSummaryLabel}:\n{c.Summary.Trim()}";
        return new($"{Chapter(c.Number)}: {c.Title} — {PlanLabel} [{(c.Content.Trim().Length > 0 ? WrittenTag : OutlineOnlyTag)}]", body);
    }

    /// <summary>A section's plan in full: its fields, planned chapter count, and its chapters with what each tells.</summary>
    public BookChatPart BookChatSectionPlanPart(Section s, IReadOnlyList<Chapter> chapters)
    {
        var body = new StringBuilder(FieldLines(BookContentRender.PlanFields(s).Where(kv => kv.Key != "number")));
        if (chapters.Count == 1 && s.HasPlanOf(chapters[0])) body.Append($"\n{OneChapterSectionNote}");
        body.Append($"\n{ChaptersListLabel}:");
        foreach (var c in chapters)
            body.Append($"\n- {Chapter(c.Number)}: {c.Title} [{(c.Content.Trim().Length > 0 ? WrittenTag : OutlineOnlyTag)}] — {Gist(c)}");
        return new($"{Section(s.Number)}: {s.Title} — {PlanLabel}", body.ToString());
    }

    public BookChatPart BookChatCharacterPart(CharacterCard c) =>
        new($"{CharacterLabel}: {c.Name}", FieldLines(BookContentRender.Fields(c).Where(kv => kv.Key != "name")));

    public BookChatPart BookChatThreadPart(PlotThread t) =>
        new($"{PlotThreadLabel}: {t.Name}", FieldLines(BookContentRender.Fields(t).Where(kv => kv.Key != "name")));

    /// <summary>Why a requested part was not sent.</summary>
    public static string BookChatPartMissing(string request, string reason) => $"{request}: {reason}";
    public virtual string BookChatPartNoChapter => "the book has no such chapter";
    public virtual string BookChatPartNoSection => "the book has no such section";
    public virtual string BookChatPartNotWritten => "this chapter is not written yet — ask for its chapter_plan";
    public virtual string BookChatPartNoCharacter => "there is no character with that name";
    public virtual string BookChatPartNoThread => "there is no plot thread with that name";
    public virtual string BookChatPartNoLocation => "there is no location with that name";
    public virtual string RepeatedPhrasesPartHeading => "Wordings the written chapters repeat (counted)";
    public virtual string BookChatNoRepeatedPhrases => "(no wording is repeated across chapters often enough to list)";

    public BookChatPart BookChatRepeatedPhrasesPart(IReadOnlyList<RepeatedPhrase> phrases) =>
        new(RepeatedPhrasesPartHeading, phrases.Count > 0 ? RepeatedPhraseLines(phrases) : BookChatNoRepeatedPhrases);
    public virtual string BookChatPartUnknownKind => "unknown kind of part";
    public virtual string BookChatPartOverLimit => $"more than {BookChatPartsMax} parts in one reply";
    public virtual string BookChatPartOverBudget => "left out — the parts already sent use up the room for this reply";
    public virtual string BookChatPartCut => "\n… [cut here: the rest did not fit]";

    protected static string FieldLines(IEnumerable<KeyValuePair<string, string>> fields) =>
        string.Join("\n", fields.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).Select(kv => $"{kv.Key}: {kv.Value.Trim()}"));

    public virtual string BookChatMemorySystem =>
        $"""
        You keep the memory of a conversation between an author and their co-author about the book they are writing.
        Rewrite the memory so it also covers the new messages: the author's decisions and preferences, open questions,
        and what was proposed and rejected. At most 600 words, in the language the author writes in. Output only the memory.
        {BookChatMemoryDetails}
        """;

    public virtual string BookChatMemoryUser(string memory, IEnumerable<string> transcript) =>
        $"""
        Current memory:
        {(memory.Trim().Length > 0 ? memory.Trim() : "(empty)")}

        New messages:
        {string.Join("\n", transcript)}
        """;

    // ══ Chapter summary (what a written chapter actually tells) ════════════════

    public virtual string ChapterSummarySystem(Book book) =>
        $"""
        You keep the records of the book "{book.Title}" ({book.Genre}). You read one written chapter and record what
        it actually tells, so later chapters stay consistent with it. Write every value in {book.Language}.
        Return a JSON object with exactly these fields:
          "summary": what happens in the chapter, 80-150 words, in order — who does what, where, and how it ends.
             Describe the prose as written, not what it was meant to be.
          "facts": up to 8 short, concrete facts this chapter establishes that later chapters must respect —
             names, appearances, relationships, places, objects, injuries or deaths, secrets revealed, dates and times.
          "newCharacters": named characters who appear in the chapter but are not in the known list — each with
             "name", "role" (Protagonist, Antagonist, Supporting or Minor) and "description" (one sentence). A listed
             character (suggested ones too) who appears here under another form of the name — first name, surname,
             title or nickname — is known: do not list them.
          "threadChanges": known plot threads whose status the chapter changes from the one listed — each with "name"
             (exactly as listed), "status" (Active, Resolved or Dormant) and "note" (one sentence on what changed).
          "threadsAdvanced": the names of known plot threads this chapter moves forward — a real step toward their end,
             not a mention (exactly as listed).
          "setups": details the chapter plants for later that no listed plot thread covers (suggested ones included, under
             any name) — an unexplained scar, a promise, an object that will matter — each with "name" (a short name for
             it) and "description" (what was planted and what it could lead to). Only deliberate plants, at most 3.
          "stateChanges": lasting changes this chapter makes to a known character or location — an injury, a loss, a new
             allegiance or belief, a place destroyed or taken — each with "name" (exactly as listed) and "change" (one
             sentence: what is true of it from now on). Not passing moods, nothing already true before the chapter, and
             nothing the recorded changes already say (in other words too).
          "dropChanges": the numbers ("T3") of recorded changes from this chapter that the chapter, as written now, no
             longer shows or contradicts — they come from an earlier version of it. Usually empty.
        {SummaryInnerFields}
          "state": where things stand at the end of the chapter — at most 12 short lines, each starting with "- ": where
             each main character is and with whom, injuries and conditions, important possessions, who knows which
             secret, how key relationships stand, open threats and deadlines. Start from the state before the chapter
             (given), keep what is still true, update what the chapter changed, drop what no longer matters.
        Use empty arrays when there is nothing to report. Output only the JSON object.
        """;

    public virtual string KnownCharactersLabel => "Known characters";
    public virtual string KnownThreadsLabel => "Known plot threads";

    public virtual string KnownLocationsLabel => "Known locations";

    public virtual string StateBeforeLabel => "State before this chapter";
    public virtual string StoryStateHeading(int n) =>
        $"## Where things stand as this chapter begins (after Chapter {n} — continue from here; do not contradict it)";

    /// <summary>The rolled-forward state after an earlier chapter (<see cref="Chapter.StateAfter"/>), for the writer and the pre-write check.</summary>
    public string StoryStateBlock(int afterChapterNumber, string state) =>
        state.Trim().Length == 0 ? "" : $"\n{StoryStateHeading(afterChapterNumber)}\n{state.Trim()}\n";

    public virtual string RecordedChangesLabel => "Recorded changes";
    public virtual string SuggestedMark => "(suggested, not applied yet — counts as known)";

    public string ChapterSummaryUser(Chapter chapter, ChapterSummaryKnown known, string? stateBefore = null)
    {
        var places = string.Join(", ", known.Locations);
        var before = string.IsNullOrWhiteSpace(stateBefore) ? NoneYet : stateBefore.Trim();
        var changes = known.Changes
            .Select(l => $"- T{l.Number}. {l.Subject} — {ChangeFromChapter(l.FromChapterNumber)}: {l.Description}")
            .Concat(known.SuggestedChanges.Select(c =>
                $"- {c.Name}{(int.TryParse(c.Tag, out var n) ? $" — {ChangeFromChapter(n)}" : "")}: {c.Note} {SuggestedMark}"))
            .ToList();
        return $"""
            {KnownCharactersLabel}:
            {Items(known.Characters)}
            {KnownThreadsLabel}:
            {Items(known.Threads)}
            {KnownLocationsLabel}: {(places.Length > 0 ? places : NoneYet)}
            {RecordedChangesLabel}:
            {(changes.Count > 0 ? string.Join("\n", changes) : NoneYet)}

            {StateBeforeLabel}:
            {before}

            {Chapter(chapter.Number)}: {chapter.Title}
            {chapter.Content}
            """;

        string Items(IReadOnlyList<SummaryKnownItem> items) => items.Count == 0
            ? NoneYet
            : string.Join("\n", items.Select(i =>
                $"- {i.Name}{(i.Tag.Length > 0 ? $" ({i.Tag})" : "")}{(i.Note.Length > 0 ? $" — {i.Note}" : "")}{(i.Suggested ? $" {SuggestedMark}" : "")}"));
    }

    public virtual string EstablishedFactsLabel => "Established facts:";

    /// <summary>The stored summary: the account of the chapter, then the facts it establishes.</summary>
    public string ChapterSummaryText(string summary, IReadOnlyList<string> facts) =>
        facts.Count == 0
            ? summary.Trim()
            : $"{summary.Trim()}\n{EstablishedFactsLabel}\n" + string.Join("\n", facts.Select(f => $"- {f.Trim()}"));

    // ══ Pre-write outline check (Continuity Checker) ═══════════════════════════

    /// <summary>The reply that means "no contradictions" — parsed, so it is the same (English) in every language.</summary>
    public const string PreWriteNoIssuesMarker = "No issues found";

    public virtual string PreWriteDetectSystem(Book book) =>
        $"""
        You are a story continuity expert. Your task is to evaluate a single chapter outline
        against the established facts of a book and identify any contradictions.
        If the outline is consistent, respond with exactly the text: {PreWriteNoIssuesMarker}.
        Otherwise list each contradiction on a numbered line, in {AuthorLanguage} (the author reads them). Be specific: name the
        established fact it conflicts with and what the outline says instead.
        Book: {book.Title} | Genre: {book.Genre} | Language: {book.Language}
        """;

    public virtual string PreWriteDetectUser(string establishedFacts, Chapter chapter) =>
        $"""
        ## Established Facts
        {establishedFacts}

        ## Chapter Outline Under Review
        Chapter {chapter.Number}: {chapter.Title}
        Outline: {chapter.Outline}
        {(chapter.PovCharacter.Length > 0 ? $"POV: {chapter.PovCharacter}" : "")}
        {(chapter.ForeshadowingNotes.Length > 0 ? $"Foreshadowing notes: {chapter.ForeshadowingNotes}" : "")}
        {(chapter.PayoffNotes.Length > 0 ? $"Payoff notes: {chapter.PayoffNotes}" : "")}

        Are there any contradictions between this outline and the established facts above?
        """;

    public virtual string PreWriteFixSystem(Book book) =>
        $"""
        You are a story editor. Your task is to rewrite a chapter outline to resolve
        all listed contradictions with the established facts, while preserving the
        chapter's narrative purpose and key events.
        Output ONLY the corrected outline text — no headings, no explanations.
        Write in {book.Language}.
        {PreWriteKeepDetails}
        """;

    public virtual string PreWriteFixUser(string establishedFacts, Chapter chapter, string contradictions) =>
        $"""
        ## Established Facts
        {establishedFacts}

        ## Original Chapter Outline
        Chapter {chapter.Number}: {chapter.Title}
        {chapter.Outline}

        ## Contradictions to Resolve
        {contradictions}

        Rewrite the outline to resolve all contradictions above.
        """;

    public virtual string CanonProfilesLabel => "Character Profiles (canonical)";
    public virtual string PriorSynopsesLabel => "Prior Chapter Synopses";
    public virtual string IntroducedCh(int n) => $"introduced ch.{n}";
    public virtual string ResolvedCh(int n) => $"resolved ch.{n}";

    /// <summary>World rules, relevant character cards and plot threads, and prior chapter synopses.</summary>
    public string EstablishedFacts(
        StoryBible? bible, IReadOnlyList<CharacterCard> cards, IReadOnlyList<PlotThread> threads,
        IReadOnlyList<Chapter> priorChapters, IReadOnlyList<LocationCard>? locations = null)
    {
        var sb = new StringBuilder();

        if (bible is not null && !string.IsNullOrWhiteSpace(bible.WorldRules))
        {
            sb.AppendLine($"### {WorldRulesLabel}");
            sb.AppendLine(bible.WorldRules);
        }

        if (cards.Count > 0)
        {
            sb.AppendLine($"\n### {CanonProfilesLabel}");
            foreach (var card in cards)
                AppendCharacterCard(card, sb);
        }

        sb.Append(LocationsBlock(locations ?? []));

        if (threads.Count > 0)
        {
            sb.AppendLine($"\n### {PlotThreadsLabel}");
            foreach (var t in threads)
            {
                sb.Append($"\n**{t.Name}** ({t.Type}, {t.Status})");
                if (t.IntroducedChapterNumber.HasValue)
                    sb.Append($" — {IntroducedCh(t.IntroducedChapterNumber.Value)}");
                if (t.ResolvedChapterNumber.HasValue)
                    sb.Append($", {ResolvedCh(t.ResolvedChapterNumber.Value)}");
                sb.AppendLine();
                sb.AppendLine($"  {t.Description}");
            }
        }

        if (priorChapters.Count > 0)
        {
            sb.AppendLine($"\n### {PriorSynopsesLabel}");
            foreach (var c in priorChapters)
                sb.AppendLine($"- {ChapterShort(c.Number)} \"{c.Title}\": {Gist(c)}");
        }

        return sb.ToString();
    }

    // ══ Quality check (Continuity Checker) ═════════════════════════════════════

    /// <summary>Added to the default per-chapter checker prompt so only issues introduced by this chapter are reported.</summary>
    public virtual string CheckerPerChapterFocus(Chapter chapter) =>
        $"\nIMPORTANT: Do NOT report issues that exist solely between previous chapters. " +
        $"Focus only on continuity or style problems introduced by Chapter {chapter.Number} (\"{chapter.Title}\").";

    /// <summary>Story Bible plus every character card and plot thread.</summary>
    public string CheckerStructuredContext(
        StoryBible? bible, IReadOnlyList<CharacterCard> cards, IReadOnlyList<PlotThread> threads,
        IReadOnlyList<LocationCard>? locations = null)
    {
        var sb = new StringBuilder();

        if (bible is not null)
        {
            sb.AppendLine($"## {StoryBibleLabel}");
            if (!string.IsNullOrWhiteSpace(bible.SettingDescription))
                sb.AppendLine($"{SettingLabel}: {bible.SettingDescription}");
            if (!string.IsNullOrWhiteSpace(bible.WorldRules))
                sb.AppendLine($"{WorldRulesLabel}: {bible.WorldRules}");
            if (!string.IsNullOrWhiteSpace(bible.Themes))
                sb.AppendLine($"{ThemesLabel}: {bible.Themes}");
        }

        if (cards.Count > 0)
        {
            sb.AppendLine($"\n## {CanonProfilesLabel}");
            foreach (var card in cards)
                AppendCharacterCard(card, sb);
        }

        sb.Append(LocationsBlock(locations ?? []));

        if (threads.Count > 0)
        {
            sb.AppendLine($"\n## {PlotThreadsLabel}");
            foreach (var t in threads)
            {
                sb.AppendLine($"\n**{t.Name}** ({t.Type}, {t.Status})");
                sb.AppendLine($"  {t.Description}");
            }
        }

        return sb.ToString();
    }

    public virtual string SummaryLabel => "Summary";
    public virtual string ContentExcerptLabel => "Content excerpt";
    public virtual string DetailedPassagesHeading => "## Detailed Passages (retrieved for review)";

    protected string ChapterDigest(Chapter c, int excerptChars) =>
        (string.IsNullOrWhiteSpace(c.Summary)
            ? $"{Chapter(c.Number)}: {c.Title}\n{OutlineLabel}: {c.Outline}\n"
            : $"{Chapter(c.Number)}: {c.Title}\n{SummaryLabel}: {c.Summary.Trim()}\n") +
        $"{ContentExcerptLabel}: {c.Content?[..Math.Min(excerptChars, c.Content?.Length ?? 0)]}...";

    protected string CheckerContextSections(string structuredContext, string ragContext)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(structuredContext))
            sb.AppendLine(structuredContext);
        if (!string.IsNullOrWhiteSpace(ragContext))
        {
            sb.AppendLine($"\n{DetailedPassagesHeading}");
            sb.AppendLine(ragContext);
        }
        return sb.ToString();
    }

    /// <summary>Per-chapter check: preceding chapters as established facts, the chapter under review line-numbered.</summary>
    public virtual string CheckerChapterUser(
        Chapter current, IReadOnlyList<Chapter> previousChapters, string structuredContext, string ragContext)
    {
        var prevSynopsis = previousChapters.Count > 0
            ? string.Join("\n\n", previousChapters.Select(c => ChapterDigest(c, 600)))
            : "(No preceding chapters yet.)";

        var currentExcerpt =
            $"Chapter {current.Number}: {current.Title}\n" +
            $"Outline: {current.Outline}\n" +
            $"Content (each line is prefixed with its 1-indexed line number — do NOT include the \"N | \" prefix in originalText):\n" +
            NumberLines(current.Content ?? string.Empty);

        return $"""
            Check Chapter {current.Number} ("{current.Title}") for continuity issues.
            Do NOT report problems between the preceding chapters — only issues introduced by this chapter.
            {CheckerContextSections(structuredContext, ragContext)}
            ## Preceding Chapters (established facts)
            {prevSynopsis}

            ## Chapter Under Review
            {currentExcerpt}
            """;
    }

    /// <summary>Full-manuscript check over digests of every chapter.</summary>
    public virtual string CheckerFullUser(IReadOnlyList<Chapter> chapters, string structuredContext, string ragContext)
    {
        var synopsis = string.Join("\n\n", chapters.Select(c => ChapterDigest(c, 800)));
        return $"""
            Review these chapters for continuity and style issues.
            {CheckerContextSections(structuredContext, ragContext)}
            ## Chapter Summaries
            {synopsis}
            """;
    }

    /// <summary>Prefixes each line with its 1-indexed number ("N | ") so the checker can give position hints.</summary>
    public static string NumberLines(string content)
    {
        var lines = content.Split('\n');
        return string.Join("\n", lines.Select((line, i) => $"{i + 1} | {line}"));
    }

    // ══ Illustrations ══════════════════════════════════════════════════════════
    // Image prompts, visual descriptions and art direction are always written in English (the image model's
    // language); only captions are in the book's language.

    /// <summary>
    /// Repeated in every illustration request (not only the overridable system prompt): the image model may
    /// ignore negative prompts entirely (Z-Image Turbo at CFG 1.0), so nothing may depend on them.
    /// </summary>
    public virtual string NoNegativesRule =>
        """
        Do not rely on negative prompts — the image model may ignore them entirely. Every prompt must produce
        the right image on its own: describe what IS there instead of what is not ("an empty street at dawn",
        not "no people"; "clean-shaven", not "no beard"; "a plain grey backdrop", not "no clutter"), and never
        mention an unwanted element in a prompt, even to exclude it. A negative prompt is at most an optional
        extra safeguard and may be left empty.
        """;

    /// <summary>
    /// Repeated in every scene and cover request: the image model takes no reference images, so the only
    /// thing keeping a prop, an outfit or a place identical between images is identical wording.
    /// </summary>
    public virtual string VisualContinuityRule =>
        """
        Visual continuity — anything that can appear in more than one image must look exactly the same every time:
        - In "assets", list every recurring prop, outfit, place, creature or vehicle the image shows. For one
          already registered, copy its name and description exactly. For a new one, give it a short unique name
          and write its canonical description: concrete English prose of shape, size, materials, colours,
          markings and condition — no art style, no action, no surroundings. Outfit descriptions start with
          "wearing". From then on that description is the asset's only wording.
        - Paste the description of every listed asset word for word into the prompt.
        - Clothing: a character wears their usual outfit unless the text says otherwise. When they wear
          something else, use (or register) an "outfit" asset named after them, e.g. "Mara — wedding gown",
          paste it in place of their usual outfit, and keep it on in every image of that stretch of the story.
        - Keep places continuous: an image set somewhere already shown reuses that place's asset — the same
          layout, furniture and light sources.
        """;

    /// <summary>Resolves <see cref="PromptPlaceholders.NegativePrompts"/> for the configured CFG.</summary>
    public virtual string NegativePromptSupport(double cfg) => cfg <= 1.0
        ? "the image model ignores them at the current settings (CFG 1.0), so they have no effect at all. " +
          "Leave them empty or keep them minimal; everything must be achieved through the prompt."
        : "the image model applies them, but only weakly — use them as an optional extra safeguard.";

    /// <summary>Stand-in for an unset visual style, so the planner still keeps one style across the book.</summary>
    public virtual string VisualStyleUnset =>
        "not set — choose one that suits the genre and tone";

    public virtual string NoCharacterVisuals => "(no character visuals yet)";
    public virtual string UsualOutfitAsset(string name) => $" (usual outfit: asset \"{name}\")";

    /// <summary>
    /// The canonical appearance of each character, as the illustrator must repeat it, followed by the name
    /// of their usual-outfit asset (when they have one).
    /// </summary>
    public string CharacterVisuals(IEnumerable<CharacterCard> characters, IEnumerable<VisualAsset>? assets = null)
    {
        var outfits = (assets ?? []).Where(a => a.CharacterCardId.HasValue)
            .GroupBy(a => a.CharacterCardId!.Value).ToDictionary(g => g.Key, g => g.First());
        var lines = characters
            .Where(c => !string.IsNullOrWhiteSpace(c.VisualPrompt))
            .Select(c => $"- {c.Name}: {c.VisualPrompt.Trim()}"
                + (outfits.TryGetValue(c.Id, out var o) ? UsualOutfitAsset(o.Name) : ""))
            .ToList();
        return lines.Count == 0 ? NoCharacterVisuals : string.Join("\n", lines);
    }

    /// <summary>The book's registered visual assets, each with the description the illustrator must repeat.</summary>
    public string VisualAssets(IEnumerable<VisualAsset> assets)
    {
        var lines = assets
            .Where(a => !string.IsNullOrWhiteSpace(a.Description))
            .Select(a => $"- \"{a.Name}\" ({a.Kind.ToString().ToLowerInvariant()}): {a.Description.Trim()}")
            .ToList();
        return lines.Count == 0 ? NoneYet : string.Join("\n", lines);
    }

    /// <summary>Full prompts of the illustrations just before a chapter, so outfits and places carry over.</summary>
    public string PreviousIllustrations(IEnumerable<(int ChapterNumber, string Prompt)> illustrations)
    {
        var lines = illustrations.Select(i => $"- {Chapter(i.ChapterNumber)}: {i.Prompt.Trim()}").ToList();
        return lines.Count == 0 ? NoneLabel : string.Join("\n", lines);
    }

    public virtual string CharacterVisualsUser(Book book, IEnumerable<CharacterCard> characters, string otherVisuals)
    {
        var sb = new StringBuilder();
        foreach (var c in characters)
        {
            sb.AppendLine($"### {c.Name} ({c.Role})");
            if (!string.IsNullOrWhiteSpace(c.PhysicalDescription)) sb.AppendLine($"Appearance: {c.PhysicalDescription}");
            if (!string.IsNullOrWhiteSpace(c.Personality)) sb.AppendLine($"Personality: {c.Personality}");
            if (!string.IsNullOrWhiteSpace(c.Backstory)) sb.AppendLine($"Backstory: {c.Backstory}");
            if (!string.IsNullOrWhiteSpace(c.Notes)) sb.AppendLine($"Notes: {c.Notes}");
            sb.AppendLine();
        }
        return $"""
            Write the canonical visual description of each of these characters of "{book.Title}" ({book.Genre}).

            {sb.ToString().TrimEnd()}

            Visual descriptions of the book's other characters, for contrast (do not return these):
            {otherVisuals}

            Return a JSON array with one object per character above, each with these exact fields:
              "name" (string — exactly as given above),
              "visualPrompt" (string — English prose describing only the character's body: apparent age,
                build, skin, face, hair, eyes and permanent distinguishing features. No clothing, no name, no art
                style, no pose or background. It is pasted word for word into every image showing this
                character — including their reference portrait, which uses the same composition for the whole
                cast — so it must be self-contained and faithful to the character's description),
              "usualOutfit" (string — English prose starting with "wearing", describing only the clothes,
                footwear and accessories the character usually wears: garments, cut, materials, colours and
                details. It becomes their outfit in every image unless the story dresses them differently).
            {NoNegativesRule}
            IMPORTANT: Output ONLY the raw JSON array. No markdown fences, no explanation outside the JSON.
            """;
    }

    /// <summary>Asks for the book's art direction, written once and added to every image.</summary>
    public virtual string StyleSheetUser(Book book, StoryBible? bible, string brief) =>
        $"""
        Write the art direction for all illustrations of "{book.Title}" ({book.Genre}).
        Premise: {Premise(book)}
        {(bible is null ? "" : $"Setting: {bible.SettingDescription}\nTime period: {bible.TimePeriod}\nTone & style: {bible.ToneAndStyle}")}
        The author's brief for the visual style: {brief}

        It is added word for word to every image of the book — portraits, cover and scenes — so that they all
        look like one consistent set by the same artist.
        Return a JSON object with these exact fields:
          "style" (string — English prose describing only the look: medium, technique, line and texture,
            colour palette, general lighting and mood. No subject matter, no characters, no composition),
          "portraitFraming" (string — the composition used for every character's reference portrait, identical
            for the whole cast: framing, pose, camera angle, backdrop and lighting. No appearance, no art style),
          "negativePrompt" (string — an optional extra safeguard listing what no image should contain; the
            style itself must already keep every image on track without it. May be empty).
        {NoNegativesRule}
        IMPORTANT: Output ONLY the raw JSON object. No markdown fences, no explanation outside the JSON.
        """;

    /// <summary>Numbers paragraphs "[N] text" so the planner can say where each image goes.</summary>
    public static string NumberParagraphs(IReadOnlyList<string> paragraphs) =>
        string.Join("\n\n", paragraphs.Select((p, i) => $"[{i + 1}] {p}"));

    public virtual string ChapterIllustrationsUser(
        Book book, Chapter chapter, IReadOnlyList<string> paragraphs, string characterVisuals, string otherIllustrations,
        int imagesPerChapter = ImageGenDefaults.ImagesPerChapter, string? visualAssets = null,
        string? previousIllustrations = null) =>
        $"""
        Plan the illustrations for Chapter {chapter.Number}: "{chapter.Title}" of "{book.Title}".
        Plan {imagesPerChapter} illustration{(imagesPerChapter == 1 ? "" : "s")} for this chapter, choosing its most striking, pivotal moments.
        That number is a guide, not a hard limit: plan more when the chapter genuinely needs them — for example
        several distinct turning points that {imagesPerChapter} image{(imagesPerChapter == 1 ? "" : "s")} cannot carry — and fewer, or none, when the
        chapter has less worth illustrating.
        Each image is placed right after the paragraph it illustrates.

        Characters' canonical visual descriptions (copy word for word into any prompt that shows them):
        {characterVisuals}

        Registered visual assets — recurring props, outfits, places, creatures and vehicles (copy name and
        description word for word whenever an image shows one):
        {visualAssets ?? NoneYet}

        The most recent illustrations before this chapter (keep outfits, objects and places continuous with them
        unless the story has changed them):
        {previousIllustrations ?? NoneLabel}

        Illustrations already planned for other chapters (avoid repeating the same image):
        {otherIllustrations}

        Chapter text, paragraphs numbered [N]:
        {NumberParagraphs(paragraphs)}

        Return a JSON object {"{"}"illustrations": [...]{"}"} where each element has these exact fields, in this order:
          "paragraphNumber" (integer — the [N] of the paragraph the image follows),
          "anchorText" (string — a short phrase copied exactly, character for character, from that paragraph),
          "caption" (string — a one-line caption in {book.Language}),
          "characters" (array of strings — names of every character shown),
          "focusCharacter" (string — name of the character the image centres on, or empty),
          "assets" (array of objects {"{"}"name", "kind", "description"{"}"} — every recurring asset shown;
            kind is one of "object", "outfit", "location", "creature", "vehicle", "other"),
          "prompt" (string — the full image prompt),
          "negativePrompt" (string — optional extra safeguard; may be empty),
          "orientation" ("portrait" | "landscape" | "square").
        {VisualContinuityRule}
        {NoNegativesRule}
        IMPORTANT: Output ONLY the raw JSON object. No markdown fences, no explanation outside the JSON.
        """;

    public string OtherIllustrations(IEnumerable<(int ChapterNumber, string Caption)> illustrations)
    {
        var lines = illustrations.Select(i => $"- {Chapter(i.ChapterNumber)}: {i.Caption}").ToList();
        return lines.Count == 0 ? NoneLabel : string.Join("\n", lines);
    }

    public virtual string CoverUser(Book book, StoryBible? bible, string synopses, string characterVisuals,
        string? visualAssets = null) =>
        $"""
        Design the cover illustration of "{book.Title}" ({book.Genre}).
        Premise: {Premise(book)}
        {(bible is null ? "" : $"Themes: {bible.Themes}\nTime period: {bible.TimePeriod}")}

        Chapter synopses:
        {synopses}

        Characters' canonical visual descriptions (copy word for word into the prompt for anyone shown):
        {characterVisuals}

        Registered visual assets — recurring props, outfits, places, creatures and vehicles (copy name and
        description word for word whenever the cover shows one):
        {visualAssets ?? NoneYet}

        Whether the cover shows the title lettering is your choice; if it does, spell it exactly "{book.Title}".
        Return a JSON object with these exact fields, in this order:
          "characters" (array of strings — names of every character shown),
          "focusCharacter" (string — name of the character the cover centres on, or empty),
          "assets" (array of objects {"{"}"name", "kind", "description"{"}"} — every recurring asset shown;
            kind is one of "object", "outfit", "location", "creature", "vehicle", "other"),
          "prompt" (string), "negativePrompt" (string — optional extra safeguard; may be empty),
          "orientation" ("portrait" | "landscape" | "square").
        {VisualContinuityRule}
        {NoNegativesRule}
        IMPORTANT: Output ONLY the raw JSON object. No markdown fences, no explanation outside the JSON.
        """;

    protected void AppendCharacterCard(CharacterCard card, StringBuilder sb)
    {
        sb.AppendLine($"\n**{card.Name}** ({card.Role}{BornText(card)})");
        if (!string.IsNullOrWhiteSpace(card.PhysicalDescription))
            sb.AppendLine($"  {AppearanceLabel}: {card.PhysicalDescription}");
        if (!string.IsNullOrWhiteSpace(card.Personality))
            sb.AppendLine($"  {PersonalityLabel}: {card.Personality}");
        if (!string.IsNullOrWhiteSpace(card.Backstory))
            sb.AppendLine($"  {BackstoryLabel}: {card.Backstory}");
        if (!string.IsNullOrWhiteSpace(card.GoalMotivation))
            sb.AppendLine($"  {GoalLabel}: {card.GoalMotivation}");
        if (!string.IsNullOrWhiteSpace(card.Arc))
            sb.AppendLine($"  {ArcLabel}: {card.Arc}");
    }

    // ══ RAG queries ════════════════════════════════════════════════════════════
    // Chunks are in the book's language, so the queries are too.

    public virtual string RagCharacters(IReadOnlyList<string> characterNames) =>
        characterNames.Count > 0
            ? $"character appearance description personality {string.Join(' ', characterNames)}"
            : "character appearance description personality backstory";

    public virtual string RagLocations(string outline) =>
        $"location place setting description {outline}";

    public virtual string RagThreads(IReadOnlyList<string> threadNames, string outline) =>
        threadNames.Count > 0
            ? $"plot thread events foreshadowing {string.Join(' ', threadNames)}"
            : $"plot events sequence foreshadowing {outline}";


    public virtual IReadOnlyList<string> RagChecker =>
    [
        "character physical description appearance age name backstory",
        "timeline dates past future sequence of events",
        "location place setting description",
    ];
}

/// <summary>Passages retrieved from prior chapters for one chapter, grouped by what they were searched for.</summary>
public sealed record ChapterRag(string Characters, string Locations, string Threads, string Phrases)
{
    public static readonly ChapterRag Empty = new("", "", "", "");

    public bool HasAny =>
        !string.IsNullOrWhiteSpace(Characters) || !string.IsNullOrWhiteSpace(Locations)
        || !string.IsNullOrWhiteSpace(Threads) || !string.IsNullOrWhiteSpace(Phrases);
}
