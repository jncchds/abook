using System.Text;
using ABook.Core.Models;

namespace ABook.Agents;

/// <summary>
/// The texts about a chapter's brief, the story's time, the characters' inner state, voice samples and the earlier
/// books of a series. Like the rest of <see cref="PromptTemplates"/>: every virtual member has an override per language
/// (<c>Prompts/{Language}Prompts.Story.cs</c>).
/// </summary>
public partial class PromptTemplates
{
    // ══ Planning: outlines as long as needed, and the brief ════════════════════

    /// <summary>What an outline holds — inserted wherever a plan is asked for.</summary>
    public virtual string OutlineSpec =>
        "what happens, scene by scene, in as much detail as it needs; there is no length limit. The writer sees only the plan, so leave out nothing that matters: the events and decisions, what is said at the turning points, what the characters feel and why they act";

    /// <summary>The brief's and the date's JSON fields, for the planners.</summary>
    public virtual string PlanBriefFields =>
        """
          "mustInclude" (array of strings - the concrete moments, lines, gestures and facts that must be on the page, one per
            item; every detail the author gave for this part, in the author's own words),
          "innerLine" (string - inside the point-of-view character: what they want, what they fear, how they explain it to
            themselves, what they choose and what it costs them),
          "keepOut" (string - what must not appear or be known here yet; empty string if nothing),
          "storyDate" (string - when it starts in the story, as "YYYY", "YYYY-MM" or "YYYY-MM-DD"; fill it in only when the premise, the Story Bible, the author's notes or the existing plan
            give a real date or year to count from; otherwise leave it an empty string and never invent one). Dates must fit the characters' ages and leave believable time between the parts
        """;

    public virtual string ContinueOutlines(int from) =>
        $"""
        Your answer was cut off. Continue with section {from}: return a JSON array with the remaining sections only, in the
        same form and the same detail. Do not repeat the sections you already gave. Return [] if none are left.
        """;

    public virtual string BreakdownShareRule =>
        """
        If the section has a "must include" list, give every item to the one chapter where it belongs, copied word for word
        into that chapter's "mustInclude". Leave none out. Keep every detail of the section's outline.
        """;

    /// <summary>For the outline fix before writing: the details that do not contradict anything stay.</summary>
    public virtual string PreWriteKeepDetails =>
        """
        Change only what contradicts the facts. Keep every other detail, line and feeling of the outline: do not shorten or
        summarize it. The chapter's brief is the author's: never drop or soften one of its points in the outline.
        """;

    // ══ The brief, the date and the ages ═══════════════════════════════════════

    public virtual string BriefHeading => "## Chapter brief (agreed with the author — binding)";
    public virtual string MustIncludeLabel => "Must be on the page, every one of them, as a scene, a line or an action";
    public virtual string InnerLineLabel => "Inner line";
    public virtual string KeepOutLabel => "Must not appear";
    public virtual string UnplacedDetailsLabel =>
        "Agreed for this section and not yet in any chapter's brief (tell the ones that belong in this chapter)";
    public virtual string StoryTimeHeading => "## Story time";
    public virtual string StoryDateText(string date) => $"This chapter starts: {date}";
    public virtual string PreviousDateText(string date) => $"The chapter before it started: {date}";
    public virtual string AgesLabel => "Ages now (calculated, correct)";
    public virtual string BirthDateLabel => "Born";
    /// <summary>The characters planner's birth date field.</summary>
    public virtual string BirthDateField =>
        "\"birthDate\" (string - the date of birth as \"YYYY\", \"YYYY-MM\" or \"YYYY-MM-DD\", matching the age the story gives them; only when the premise, the Story Bible or the author's notes give a date or year to count from; otherwise an empty string, never an invented one)";

    /// <summary>The chapter's brief for whoever writes, edits or checks it; "" when it has none.</summary>
    public string BriefBlock(string mustInclude, string innerLine, string keepOut)
    {
        var items = ChapterBrief.Items(mustInclude);
        if (items.Count == 0 && string.IsNullOrWhiteSpace(innerLine) && string.IsNullOrWhiteSpace(keepOut)) return "";
        var sb = new StringBuilder($"\n{BriefHeading}\n");
        if (items.Count > 0) sb.AppendLine($"{MustIncludeLabel}:\n{ChapterBrief.Text(items)}");
        if (!string.IsNullOrWhiteSpace(innerLine)) sb.AppendLine($"{InnerLineLabel}: {innerLine.Trim()}");
        if (!string.IsNullOrWhiteSpace(keepOut)) sb.AppendLine($"{KeepOutLabel}: {keepOut.Trim()}");
        return sb.ToString();
    }

    public string BriefBlock(Chapter c) => BriefBlock(c.MustInclude, c.InnerLine, c.KeepOut);

    /// <summary>When the chapter happens, when the one before it did, and how old the characters are; "" without a date.</summary>
    public string TimeBlock(string storyDate, string? previousDate, IReadOnlyList<(string Name, string Age)> ages)
    {
        if (string.IsNullOrWhiteSpace(storyDate)) return "";
        var sb = new StringBuilder($"\n{StoryTimeHeading}\n{StoryDateText(storyDate.Trim())}\n");
        if (!string.IsNullOrWhiteSpace(previousDate)) sb.AppendLine(PreviousDateText(previousDate.Trim()));
        if (ages.Count > 0) sb.AppendLine($"{AgesLabel}: {string.Join(", ", ages.Select(a => $"{a.Name} {a.Age}"))}");
        return sb.ToString();
    }

    // ══ Writing from the inside ════════════════════════════════════════════════

    /// <summary>Part of the default writer prompt.</summary>
    public virtual string WriterInnerLife =>
        """
        INNER LIFE:
        - Stay close inside the point-of-view character: what they want in this scene, what they are afraid of, how they talk
          themselves into or out of it. The reader should understand why they act, even when the character does not.
        - Every important action follows from what they feel and believe now. When they act against their own interest, let the
          reader feel the pull. Let feelings be mixed, slow to change and sometimes misread by the character.
        - Let them think, remember and judge the way someone of their age and experience does.
        - What hurt or delighted them earlier comes back in small ways. Nothing important is forgotten by the next chapter.
        - When the plan has a chapter brief, put every "must be on the page" point into the chapter as a living moment.
        """;

    public virtual string VoiceHeading =>
        "## Voice samples (how the narration should sound in these chapters: match the rhythm, vocabulary and way of thinking; never copy the sentences or events)";

    /// <summary>The author's voice samples for the chapter; "" when there are none.</summary>
    public string VoiceBlock(ChapterNotes notes) =>
        notes.Voices.Count == 0 ? "" : $"\n{VoiceHeading}\n{string.Join("\n\n", notes.Voices.Select(v => v.Answer.Trim()))}\n";

    // ══ Recorded after a chapter: the inner state and the relationships ════════

    /// <summary>The summarizer's extra JSON fields.</summary>
    public virtual string SummaryInnerFields =>
        """
          "inner": what each main character present carries inside as the chapter ends — at most 10 short lines, each starting
             with "- Name: ": what they feel and about whom, what they want, what they fear, what they now believe about
             themselves or love or others, what stays unsaid or unresolved. Only what the prose shows or clearly implies.
             Start from the inner state before the chapter, keep what still holds, change what changed.
          "relationships": how the important relationships stand as the chapter ends — at most 10 lines, each
             "- Name → Name: …" from the first one's side: closeness, trust, what they hide or owe, what has just shifted.
             Start from the ones before the chapter and keep those that still hold.
        """;

    public virtual string InnerStateLabel => "What the characters carry inside";
    public virtual string RelationshipsLabel => "How the relationships stand";
    public virtual string StoryStateFromBookHeading(string title) =>
        $"## Where things stood at the end of the previous book, \"{title}\" (time may have passed since; do not contradict it)";

    // ══ Checking ═══════════════════════════════════════════════════════════════

    /// <summary>Asks the checker for one line per detail of the brief.</summary>
    public virtual string CheckerBriefRule =>
        """
        Also check the chapter against its brief. In "brief", return one object per "must be on the page" point, in order:
        "item" (the point, copied), "status" ("present" when the chapter really tells it, "weak" when it is only mentioned or
        half there, "missing" when it is not there) and "evidence" (a short exact quote from the chapter that shows it; empty
        when missing). Do not report these points under "issues" as well. Something the brief says must not appear, and does,
        is a blocking continuity issue.
        """;

    /// <summary>What a chapter was just revised for, for the check that follows.</summary>
    public virtual string CheckerAlsoCheck(string goals) =>
        $$"""
        The chapter was just revised for the points below. Also check each of them in the text as it is now: report one that is still
        not done, or done so that it breaks something else, as an issue of its own; say nothing about the ones that are done.
        {{goals}}
        """;

    /// <summary>The review of the whole plan before writing (its answer: <c>PlanReviewSchema</c>).</summary>
    public virtual string PlanReviewSystem(Book book) =>
        $"""
        You are a story editor. The book below is fully planned and not written yet. Read all its chapter outlines together, as one
        story, and find what goes wrong between them:
        - a feeling, decision or relationship that changes with nothing shown before it that leads there;
        - scenes or turns that repeat each other without adding anything;
        - a thread, promise or secret that is opened and never comes back, or is resolved without having been prepared;
        - a character who knows, has or is something before the story gives it to them, or who vanishes without a reason;
        - dates, ages and time spans that do not fit, only where the plan gives any.
        Report only real problems a reader would notice, at most 12, the most important first; a plan that holds together has none.
        Answer with JSON: an "issues" list of objects with "chapter" (the number of the chapter to change, null for a problem of the
        whole plan), "problem" (one or two sentences in {AuthorLanguage}, for the author), "originalText" and "replacementText".
        To fix an outline, copy one exact passage of it into "originalText" and write the passage that takes its place, in
        {book.Language}, into "replacementText"; to add something, leave "originalText" empty and "replacementText" is added at the end
        of the outline. Change as little as needed and keep every event and detail. The points under a chapter's brief are the
        author's: never contradict them. When only the author can decide, or a date is wrong, leave both texts empty.
        Book: {book.Title} | Genre: {book.Genre} | Language: {book.Language}
        """;

    public virtual string PlanReviewHeading => "## The plan, chapter by chapter";

    /// <summary>Every outline with its brief and date, after the canon they are planned from.</summary>
    public string PlanReviewUser(IReadOnlyList<Chapter> chapters, string context)
    {
        var sb = new StringBuilder(context.TrimEnd()).Append("\n\n").AppendLine(PlanReviewHeading);
        foreach (var c in chapters)
        {
            sb.AppendLine($"\n### {Chapter(c.Number)}: {c.Title}");
            if (c.StoryDate.Trim().Length > 0) sb.AppendLine(StoryDateText(c.StoryDate.Trim()));
            sb.AppendLine(c.Outline.Trim());
            if (BriefBlock(c).Trim() is { Length: > 0 } brief) sb.AppendLine(brief);
        }
        return sb.ToString();
    }

    /// <summary>What else the checker looks at when the book records who the characters are by now.</summary>
    public virtual string CheckerCharacterRule =>
        """
        Also report, as continuity issues: an important action or change of heart that nothing in the character's state, wants or
        history explains; a strong feeling or open conflict from before that vanishes without a word; knowing what they cannot
        know yet; an age, date or time span that does not fit the story time given above. Report a narration that clearly does
        not match the voice samples, or a character who thinks far older or younger than their age, as a minor style issue.
        """;

    public virtual string BriefMissing(string item) => $"The chapter's brief asks for this and the chapter does not have it: {item}";
    public virtual string BriefWeak(string item) => $"The chapter's brief asks for this and the chapter only touches on it: {item}";
    public virtual string BriefFixHint =>
        "Add it where it fits best, as a lived moment in the chapter's voice, and adjust the passages around it. Do not just mention it.";

    // ══ Book chat ══════════════════════════════════════════════════════════════

    /// <summary>The brief's fields of add_chapter, update_chapter_outline, add_section and update_section_plan.</summary>
    public virtual string BookChatBriefFields =>
        "mustInclude (the agreed details, one per line), innerLine (what the point-of-view character wants, fears, tells themselves, chooses, pays), keepOut (what must not appear here), storyDate (when it starts: YYYY, YYYY-MM or YYYY-MM-DD; only when the book or the author gives dates, never invented).";

    public virtual string BookChatAddDetailHelp =>
        "\"chapter\" (or \"section\" when it is not clear which chapter); \"text\" = one or more details for its brief, one per line, in the author's own words. They are added to the list, nothing is replaced.";

    public virtual string BookChatBriefRules =>
        """
        - The writer never sees this conversation, only the plan: what is not in a chapter's outline or brief is lost. So every
          concrete detail the author gives or agrees to for a chapter — a moment, a line of dialogue, a gesture, a feeling, a
          reason — goes into the plan in the same reply: in "mustInclude" when you add the chapter, with add_detail when it
          already exists. Keep the author's wording. To change or remove a detail use update_chapter_outline with the complete
          new "mustInclude". Put rejected ideas and things not known yet in "keepOut".
        - Outlines have no length limit: write down everything that was discussed, not a summary of it. Use "instructions" of
          write_chapter only for how to write this once; what the chapter must tell belongs in its plan.
        """;

    /// <summary>Where the story stands after the last written chapter, in the chat's digest.</summary>
    public virtual string DigestStateHeading(int n) => $"## Where the story stands after Chapter {n}";

    /// <summary>For the chat's rolling memory: the details are what a summary loses first.</summary>
    public virtual string BookChatMemoryDetails =>
        "Keep every concrete detail the author gave for a scene, a character or a feeling (word for word where they chose the words) until the conversation shows it was put into a plan or dropped. Shorten everything else first.";

    public virtual string BookChatVoiceKindHelp =>
        "\"kind\" = voice: \"text\" is a sample passage whose voice the prose of its chapters should match (one per stage of a character's life, with \"from\" / \"to\").";

    // ══ The earlier books of a series ══════════════════════════════════════════

    public virtual string LaterChangesLabel => "Changed during the book";
    public virtual string BookEndedLabel => "How the book ended";
    public virtual string PassageFromBook(string title, int chapter) => $"[\"{title}\", Chapter {chapter}]";
    public virtual string PreviousBookEnding(string title) => $"(This is how the previous book, \"{title}\", ended. This chapter opens a new book: begin where its own plan says, time may have passed.)";

    /// <summary>Most characters of earlier-books record sent to the writer, the checker and the chat.</summary>
    public const int SeriesBudget = 9_000;

    /// <summary>The recorded state at the end of a chapter: facts, then the inner state, then the relationships.</summary>
    public string StateText(string state, string inner, string relationships)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(state)) sb.AppendLine(state.Trim());
        if (!string.IsNullOrWhiteSpace(inner)) sb.AppendLine($"{InnerStateLabel}:\n{inner.Trim()}");
        if (!string.IsNullOrWhiteSpace(relationships)) sb.AppendLine($"{RelationshipsLabel}:\n{relationships.Trim()}");
        return sb.ToString().Trim();
    }

    /// <summary>
    /// The earlier books in short, for the writer, the checker and the book chat of a sequel: how the characters changed, how
    /// each book ended and what its chapters told (of the nearest books first, within <see cref="SeriesBudget"/>).
    /// </summary>
    public string SeriesBlock(IReadOnlyList<AncestorBookContext> ancestors)
    {
        if (ancestors.Count == 0) return "";
        var sb = new StringBuilder($"\n## {AncestorHeading}\n");
        foreach (var a in ancestors)
        {
            if (sb.Length >= SeriesBudget) break;
            sb.AppendLine($"\n### {PriorBook(a.Book.Title, a.Book.Id)}");
            AppendChanges(sb, a);
            AppendEnding(sb, a);
            sb.AppendLine($"{ChapterSynopsesLabel}:");
            // The latest chapters matter most: as many of them as fit, shown in order.
            var lines = new List<string>();
            var room = SeriesBudget - sb.Length;
            foreach (var c in Enumerable.Reverse(a.Chapters))
            {
                var line = $"- {ChapterShort(c.Number)} \"{c.Title}\": {Clip(Gist(c), 400)}";
                if ((room -= line.Length + 1) < 0) break;
                lines.Insert(0, line);
            }
            sb.AppendLine(string.Join("\n", lines));
        }
        return sb.ToString().TrimEnd() + "\n";
    }

    private void AppendChanges(StringBuilder sb, AncestorBookContext a)
    {
        if (a.Changes.Count == 0) return;
        sb.AppendLine($"{LaterChangesLabel}:");
        foreach (var l in a.Changes) sb.AppendLine($"- {l.Subject}: {l.Description}");
    }

    private void AppendEnding(StringBuilder sb, AncestorBookContext a)
    {
        if (a.LastState is not { } last) return;
        sb.AppendLine($"{BookEndedLabel}{(last.StoryDate.Trim().Length > 0 ? $" ({last.StoryDate.Trim()})" : "")}:");
        sb.AppendLine(StateText(last.StateAfter, last.InnerAfter, last.RelationshipsAfter));
    }

    protected static string Clip(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd() + " …";
}
