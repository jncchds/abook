using System.Text.Json;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>What one change did: a note for the author, and the target rendered before and after it.</summary>
public sealed record ContentChange(string Note, string Before, string After, int? ChapterId = null, int? ClarificationId = null, int? SectionId = null,
    int? StoryChangeId = null);

/// <summary>One exact find-and-replace in a chapter's prose; an edit with either text missing is refused.</summary>
public sealed record ChapterTextPatch(string? Old, string? Replacement);
/// <param name="VersionId">The version to embed; null when nothing changed or the prose was cleared.</param>
public sealed record PatchChapterResult(Chapter Chapter, int Applied, int? VersionId);

/// <summary>Thrown when an Interactive book's locked premise or Story Bible would be changed.</summary>
public class StoryBibleLockedException() : InvalidOperationException(Texts.T("content.locked"));

/// <summary>
/// The changes the book chat can make to a book, one piece of content at a time. Each returns the target
/// rendered (<see cref="BookContentRender"/>) before and after, so the change can be shown as a diff and
/// undone; undo goes through the same methods. Every change keeps the book's usual history (snapshots,
/// character and thread versions, chapter versions), and characters and threads are archived, never deleted.
/// </summary>
public class BookContentService : AgentBase
{
    public BookContentService(
        IBookRepository repo,
        ILlmProviderFactory llmFactory,
        IVectorStoreService vectorStore,
        IBookNotifier notifier,
        AgentRunStateService stateService,
        ILoggerFactory loggerFactory)
        : base(repo, llmFactory, vectorStore, notifier, stateService, loggerFactory) { }

    /// <summary>True when the book's premise and Story Bible are fixed canon (an Interactive book that started writing).</summary>
    public static bool IsBibleLocked(Book book) => book.Mode == BookMode.Interactive && book.StoryBibleLockedAt is not null;

    // ── Targets ─────────────────────────────────────────────────────────────────

    public const string PremiseTarget = "premise";
    public const string BibleTarget = "bible";
    public const string NoteTarget = "note";
    /// <summary>Details for a brief (add_detail): they add to the plan, so they never replace each other.</summary>
    public const string DetailTarget = "detail";
    /// <summary>The book's two-step replies setting (<see cref="Book.ChatPartRequestsEnabled"/>), rendered "on" / "off".</summary>
    public const string PartRequestsTarget = "setting:partRequests";
    public static string CharacterTarget(string name) => $"character:{name}";
    public static string ThreadTarget(string name) => $"thread:{name}";
    public static string LocationTarget(string name) => $"location:{name}";
    public static string ChapterTarget(int chapterId) => $"chapter:{chapterId}";
    public static string ProseTarget(int chapterId) => $"prose:{chapterId}";
    public static string NoteIdTarget(int clarificationId) => $"{NoteTarget}:{clarificationId}";
    /// <summary>A character's or location's change (<see cref="StoryChange"/>); "change" alone until add_change is applied.</summary>
    public const string ChangeTarget = "change";
    public static string ChangeIdTarget(int changeId) => $"{ChangeTarget}:{changeId}";
    /// <summary>A section's plan and planned chapter count (<see cref="BookContentRender.RenderPlan"/>).</summary>
    public static string SectionTarget(int sectionId) => $"section:{sectionId}";

    /// <summary>The target as it reads now — what a proposal's preview and an undo are compared against.</summary>
    public async Task<string> RenderAsync(int bookId, string? target)
    {
        if (target is null) return "";
        var (kind, key) = target.IndexOf(':') is var i and >= 0 ? (target[..i], target[(i + 1)..]) : (target, "");
        switch (kind)
        {
            case PremiseTarget:
                return (await Repo.GetByIdAsync(bookId))?.Premise ?? "";
            case BibleTarget:
                return BookContentRender.Render(await Repo.GetStoryBibleAsync(bookId));
            case ChangeTarget when int.TryParse(key, out var id):
                return (await Repo.GetStoryChangesAsync(bookId)).FirstOrDefault(c => c.Id == id)?.Description ?? "";
            case NoteTarget when int.TryParse(key, out var id):
                return await Repo.GetClarificationAsync(bookId, id) is { IsArchived: false } note ? note.Answer : "";
            case "setting" when target == PartRequestsTarget:
                return (await Repo.GetByIdAsync(bookId))?.ChatPartRequestsEnabled == true ? "on" : "off";
            case "character":
                return BookContentRender.Render(await FindCharacterAsync(bookId, key));
            case "thread":
                return BookContentRender.Render(await FindThreadAsync(bookId, key));
            case "location":
                return BookContentRender.Render(await FindLocationAsync(bookId, key));
            case "chapter" when int.TryParse(key, out var id):
                var outlined = await Repo.GetChapterAsync(bookId, id);
                return outlined is { IsArchived: false } ? BookContentRender.Render(outlined) : "";
            case "prose" when int.TryParse(key, out var id):
                var written = await Repo.GetChapterAsync(bookId, id);
                return written is { IsArchived: false } ? written.Content : "";
            case "section" when int.TryParse(key, out var id):
                var section = await Repo.GetSectionAsync(bookId, id);
                return section is { IsArchived: false } ? BookContentRender.RenderPlan(section) : "";
            default:
                return "";
        }
    }

    public async Task<CharacterCard?> FindCharacterAsync(int bookId, string name) =>
        (await Repo.GetCharacterCardsAsync(bookId)).FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public async Task<PlotThread?> FindThreadAsync(int bookId, string name) =>
        (await Repo.GetPlotThreadsAsync(bookId)).FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public async Task<LocationCard?> FindLocationAsync(int bookId, string name) =>
        (await Repo.GetLocationsAsync(bookId)).FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // ── Premise and Story Bible ─────────────────────────────────────────────────

    public async Task<ContentChange> UpdatePremiseAsync(int bookId, string premise, bool ignoreLock = false)
    {
        var book = await LoadBookAsync(bookId);
        if (IsBibleLocked(book) && !ignoreLock) throw new StoryBibleLockedException();
        if (string.IsNullOrWhiteSpace(premise)) throw new InvalidOperationException(Texts.T("content.premiseEmpty"));

        var before = book.Premise;
        await Repo.AddBookSnapshotAsync(new BookSnapshot
        {
            BookId = bookId, Title = book.Title, Premise = book.Premise, Genre = book.Genre,
            TargetChapterCount = book.TargetChapterCount, Language = book.Language, Mode = book.Mode, Reason = "chat",
        });
        book.Premise = premise.Trim();
        await Repo.UpdateAsync(book);
        return new ContentChange(Texts.T("content.premiseUpdated"), before, book.Premise);
    }

    /// <summary>Turns the book chat's two-step replies on or off (also the undo of the chat's own suggestion).</summary>
    public async Task<ContentChange> SetPartRequestsAsync(int bookId, bool enabled)
    {
        var book = await LoadBookAsync(bookId);
        var before = book.ChatPartRequestsEnabled ? "on" : "off";
        book.ChatPartRequestsEnabled = enabled;
        await Repo.UpdateAsync(book);
        return new ContentChange(
            enabled ? Texts.T("content.partRequestsOn") : Texts.T("content.partRequestsOff"),
            before, enabled ? "on" : "off");
    }

    /// <summary>The book's info (title, premise…) as a snapshot.</summary>
    public static BookSnapshot SnapshotOf(Book b, string reason) => new()
    {
        BookId = b.Id, Title = b.Title, Premise = b.Premise, Genre = b.Genre,
        TargetChapterCount = b.TargetChapterCount, Language = b.Language, Mode = b.Mode, Reason = reason,
    };

    private static bool SameBookInfo(BookSnapshot a, BookSnapshot b) =>
        a.Title == b.Title && a.Premise == b.Premise && a.Genre == b.Genre
        && a.TargetChapterCount == b.TargetChapterCount && a.Language == b.Language && a.Mode == b.Mode;

    /// <summary>
    /// Records a manual edit of the book's info (web UI, Telegram card) after it was saved: the state it replaced is kept
    /// unless the newest snapshot already holds it, and the new state is a snapshot of its own — or, on top of a manual
    /// snapshot of the replaced state, amends that one (<see cref="EditSources"/>).
    /// </summary>
    public async Task RecordBookEditAsync(BookSnapshot before, Book after, string source)
    {
        if (SameBookInfo(before, SnapshotOf(after, source))) return;
        var latest = (await Repo.GetBookSnapshotsAsync(after.Id)).FirstOrDefault();
        if (latest is not null && EditSources.IsManual(latest.Reason) && SameBookInfo(latest, before))
        {
            await Repo.AmendBookSnapshotAsync(latest.Id, SnapshotOf(after, source));
            return;
        }
        if (latest is null || !SameBookInfo(latest, before))
            await Repo.AddBookSnapshotAsync(new BookSnapshot
            {
                BookId = after.Id, Title = before.Title, Premise = before.Premise, Genre = before.Genre,
                TargetChapterCount = before.TargetChapterCount, Language = before.Language, Mode = before.Mode, Reason = "before-edit",
            });
        await Repo.AddBookSnapshotAsync(SnapshotOf(after, source));
    }

    /// <summary>
    /// Sets the given Story Bible fields, creating the bible when the book has none. <paramref name="source"/> is who
    /// made the change: null for the book chat, or a manual source (<see cref="EditSources"/>: the web UI, a Telegram
    /// card). History: the state it replaces is kept unless the newest snapshot already holds it, and the new state is
    /// a snapshot of its own — a manual edit on top of a manual snapshot amends that snapshot instead.
    /// </summary>
    public async Task<ContentChange> UpdateStoryBibleAsync(
        int bookId, IReadOnlyDictionary<string, string> changes, bool ignoreLock = false, string? source = null)
    {
        var book = await LoadBookAsync(bookId);
        if (IsBibleLocked(book) && !ignoreLock) throw new StoryBibleLockedException();

        var existing = await Repo.GetStoryBibleAsync(bookId);
        var before = BookContentRender.Render(existing);
        var latest = (await Repo.GetStoryBibleSnapshotsAsync(bookId)).FirstOrDefault();
        // Amend only a manual snapshot that holds the current state (older "user-update" snapshots hold the state
        // before an edit and stay as they are).
        var amend = latest is not null && existing is not null && EditSources.IsManual(source)
                    && EditSources.IsManual(latest.Reason) && SameBible(latest, existing);
        if (existing is not null && !amend && (latest is null || !SameBible(latest, existing)))
            await Repo.AddStoryBibleSnapshotAsync(BibleSnapshot(bookId, existing, source is null ? "chat-overwrite" : "before-edit"));

        var bible = existing ?? new StoryBible { BookId = bookId };
        var fields = BookContentRender.Merge(BookContentRender.Fields(bible), changes);
        bible.SettingDescription = fields["settingDescription"];
        bible.TimePeriod = fields["timePeriod"];
        bible.Themes = fields["themes"];
        bible.ToneAndStyle = fields["toneAndStyle"];
        bible.WorldRules = fields["worldRules"];
        bible.Notes = fields["notes"];
        var saved = await Repo.UpsertStoryBibleAsync(bible);
        if (amend) await Repo.AmendStoryBibleSnapshotAsync(latest!.Id, BibleSnapshot(bookId, saved, source!));
        else await Repo.AddStoryBibleSnapshotAsync(BibleSnapshot(bookId, saved, source ?? "chat-revised"));

        book = await LoadBookAsync(bookId);
        book.StoryBibleStatus = PlanningPhaseStatus.Complete;
        await Repo.UpdateAsync(book);
        return new ContentChange(existing is null ? Texts.T("content.bibleCreated") : Texts.T("content.bibleUpdated"),
            before, BookContentRender.Render(saved));
    }

    /// <summary>Puts the Story Bible back to <paramref name="rendered"/>; "" removes the bible the chat created.</summary>
    public async Task<ContentChange> RestoreStoryBibleAsync(int bookId, string rendered)
    {
        if (rendered.Length > 0)
            return await UpdateStoryBibleAsync(bookId, BookContentRender.Parse(rendered));

        var book = await LoadBookAsync(bookId);
        if (IsBibleLocked(book)) throw new StoryBibleLockedException();
        var existing = await Repo.GetStoryBibleAsync(bookId);
        if (existing is not null)
            await Repo.AddStoryBibleSnapshotAsync(BibleSnapshot(bookId, existing, "chat-overwrite"));
        await Repo.DeleteStoryBibleAsync(bookId);
        book.StoryBibleStatus = PlanningPhaseStatus.NotStarted;
        await Repo.UpdateAsync(book);
        return new ContentChange(Texts.T("content.bibleRemoved"), BookContentRender.Render(existing), "");
    }

    private static bool SameBible(StoryBibleSnapshot s, StoryBible b) =>
        s.SettingDescription == b.SettingDescription && s.TimePeriod == b.TimePeriod && s.Themes == b.Themes
        && s.ToneAndStyle == b.ToneAndStyle && s.WorldRules == b.WorldRules && s.Notes == b.Notes;

    private static StoryBibleSnapshot BibleSnapshot(int bookId, StoryBible b, string reason) => new()
    {
        BookId = bookId,
        SettingDescription = b.SettingDescription,
        TimePeriod = b.TimePeriod,
        Themes = b.Themes,
        ToneAndStyle = b.ToneAndStyle,
        WorldRules = b.WorldRules,
        Notes = b.Notes,
        Reason = reason,
    };

    /// <summary>
    /// Locks the premise and Story Bible: the book moves to its writing stage. Pending proposals that would
    /// change them are superseded. Returns false when they were already locked.
    /// </summary>
    public async Task<bool> LockStoryBibleAsync(int bookId)
    {
        var book = await LoadBookAsync(bookId);
        if (book.StoryBibleLockedAt is not null) return false;
        book.StoryBibleLockedAt = DateTime.UtcNow;
        if (await Repo.GetStoryBibleAsync(bookId) is { } bible)
        {
            await Repo.AddStoryBibleSnapshotAsync(BibleSnapshot(bookId, bible, "locked"));
            book.StoryBibleStatus = PlanningPhaseStatus.Complete;
        }
        await Repo.UpdateAsync(book);

        foreach (var p in await Repo.GetProposalsByStatusAsync(bookId, ChatProposalStatus.Pending))
            if (p.Type is BookChatActions.UpdateStoryBible or BookChatActions.UpdatePremise)
            {
                p.Status = ChatProposalStatus.Superseded;
                p.ResultNote = Texts.T("content.lockedNote");
                await Repo.UpdateProposalAsync(p);
            }
        return true;
    }

    /// <summary>Unlocks the premise and Story Bible (author only). Returns false when they were not locked.</summary>
    public async Task<bool> UnlockStoryBibleAsync(int bookId)
    {
        var book = await LoadBookAsync(bookId);
        if (book.StoryBibleLockedAt is null) return false;
        book.StoryBibleLockedAt = null;
        await Repo.UpdateAsync(book);
        return true;
    }

    // ── Characters ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Sets the given fields on the character called <paramref name="name"/>, creating it — or bringing back its
    /// archived card, portrait included — when there is no active one.
    /// </summary>
    public async Task<ContentChange> UpsertCharacterAsync(int bookId, string name, IReadOnlyDictionary<string, string> changes, string createdBy = AgentCreatedBy.BookChat)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException(Texts.T("content.characterNeedsName"));
        var all = (await Repo.GetAllCharacterCardsAsync(bookId)).ToList();
        var card = all.FirstOrDefault(c => !c.IsArchived && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var before = BookContentRender.Render(card);
        string verb = "Updated";
        if (card is null)
        {
            card = all.Where(c => c.IsArchived && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                      .MaxBy(c => c.Id);
            if (card is not null) { card.IsArchived = false; verb = "BroughtBack"; }
            else { card = new CharacterCard { BookId = bookId, Name = name }; verb = "Added"; }
        }

        var fields = BookContentRender.Merge(BookContentRender.Fields(card), changes);
        if (Enum.TryParse<CharacterRole>(fields["role"], true, out var role)) card.Role = role;
        card.BirthDate = fields["birthDate"].Trim();
        card.PhysicalDescription = fields["physicalDescription"];
        card.Personality = fields["personality"];
        card.Backstory = fields["backstory"];
        card.GoalMotivation = fields["goalMotivation"];
        card.Arc = fields["arc"];
        card.FirstAppearanceChapterNumber = BookContentRender.Number(fields["firstAppearanceChapterNumber"]);
        card.Notes = fields["notes"];

        if (card.Id == 0) card = await Repo.AddCharacterCardAsync(card);
        else await Repo.UpdateCharacterCardAsync(card);
        // One at a time: the single-version save numbers it after the card's earlier versions.
        await Repo.AddCharacterVersionAsync(CharactersAgent.VersionsOf(bookId, [card], createdBy).Single());
        await MarkPhaseCompleteAsync(bookId, b => b.CharactersStatus = PlanningPhaseStatus.Complete);
        return new ContentChange(Texts.T($"content.character.{verb}", new { name = card.Name }), before, BookContentRender.Render(card));
    }

    public async Task<ContentChange> ArchiveCharacterAsync(int bookId, string name)
    {
        var card = await FindCharacterAsync(bookId, name)
            ?? throw new InvalidOperationException(Texts.T("content.noCharacter", new { name }));
        var before = BookContentRender.Render(card);
        await Repo.ArchiveCharacterCardAsync(bookId, card.Id);
        return new ContentChange(Texts.T("content.characterArchived", new { name = card.Name }), before, "");
    }

    /// <summary>Puts a character back to <paramref name="rendered"/>; "" archives the one the chat added.</summary>
    public Task<ContentChange> RestoreCharacterAsync(int bookId, string name, string rendered) =>
        rendered.Length == 0
            ? ArchiveCharacterAsync(bookId, name)
            : UpsertCharacterAsync(bookId, name, BookContentRender.Parse(rendered));

    // ── Plot threads ────────────────────────────────────────────────────────────

    /// <summary>Same rules as <see cref="UpsertCharacterAsync"/>.</summary>
    public async Task<ContentChange> UpsertPlotThreadAsync(int bookId, string name, IReadOnlyDictionary<string, string> changes, string createdBy = AgentCreatedBy.BookChat)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException(Texts.T("content.threadNeedsName"));
        var all = (await Repo.GetAllPlotThreadsAsync(bookId)).ToList();
        var thread = all.FirstOrDefault(t => !t.IsArchived && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var before = BookContentRender.Render(thread);
        string verb = "Updated";
        if (thread is null)
        {
            thread = all.Where(t => t.IsArchived && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        .MaxBy(t => t.Id);
            if (thread is not null) { thread.IsArchived = false; verb = "BroughtBack"; }
            else { thread = new PlotThread { BookId = bookId, Name = name, Type = PlotThreadType.Subplot }; verb = "Added"; }
        }

        var fields = BookContentRender.Merge(BookContentRender.Fields(thread), changes);
        thread.Description = fields["description"];
        if (Enum.TryParse<PlotThreadType>(fields["type"], true, out var type)) thread.Type = type;
        if (Enum.TryParse<PlotThreadStatus>(fields["status"], true, out var status)) thread.Status = status;
        thread.IntroducedChapterNumber = BookContentRender.Number(fields["introducedChapterNumber"]);
        thread.ResolvedChapterNumber = BookContentRender.Number(fields["resolvedChapterNumber"]);
        thread.Payoff = fields.GetValueOrDefault("payoff", "");

        if (thread.Id == 0) thread = await Repo.AddPlotThreadAsync(thread);
        else await Repo.UpdatePlotThreadAsync(thread);
        await Repo.AddPlotThreadVersionAsync(PlotThreadsAgent.VersionsOf(bookId, [thread], createdBy).Single());
        await MarkPhaseCompleteAsync(bookId, b => b.PlotThreadsStatus = PlanningPhaseStatus.Complete);
        return new ContentChange(Texts.T($"content.thread.{verb}", new { name = thread.Name }), before, BookContentRender.Render(thread));
    }

    public async Task<ContentChange> ArchivePlotThreadAsync(int bookId, string name)
    {
        var thread = await FindThreadAsync(bookId, name)
            ?? throw new InvalidOperationException(Texts.T("content.noThread", new { name }));
        var before = BookContentRender.Render(thread);
        await Repo.ArchivePlotThreadAsync(bookId, thread.Id);
        return new ContentChange(Texts.T("content.threadArchived", new { name = thread.Name }), before, "");
    }

    public Task<ContentChange> RestorePlotThreadAsync(int bookId, string name, string rendered) =>
        rendered.Length == 0
            ? ArchivePlotThreadAsync(bookId, name)
            : UpsertPlotThreadAsync(bookId, name, BookContentRender.Parse(rendered));

    // ── Locations ───────────────────────────────────────────────────────────────

    /// <summary>Adds the location, updates the active one with that name, or brings back an archived one (same rules as characters).</summary>
    public async Task<ContentChange> UpsertLocationAsync(int bookId, string name, IReadOnlyDictionary<string, string> changes)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException(Texts.T("content.locationNeedsName"));
        var all = await Repo.GetLocationsAsync(bookId, includeArchived: true);
        var location = all.FirstOrDefault(l => !l.IsArchived && l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var before = BookContentRender.Render(location);
        string verb = "Updated";
        if (location is null)
        {
            location = all.Where(l => l.IsArchived && l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).MaxBy(l => l.Id);
            if (location is not null) { location.IsArchived = false; verb = "BroughtBack"; }
            else { location = new LocationCard { BookId = bookId, Name = name }; verb = "Added"; }
        }

        var fields = BookContentRender.Merge(BookContentRender.Fields(location), changes);
        location.Description = fields["description"];
        location.Rules = fields["rules"];
        location.Notes = fields["notes"];
        if (location.Id == 0) location = await Repo.AddLocationAsync(location);
        else await Repo.UpdateLocationAsync(location);
        return new ContentChange(Texts.T($"content.location.{verb}", new { name = location.Name }), before, BookContentRender.Render(location));
    }

    public async Task<ContentChange> ArchiveLocationAsync(int bookId, string name)
    {
        var location = await FindLocationAsync(bookId, name)
            ?? throw new InvalidOperationException(Texts.T("content.noLocation", new { name }));
        var before = BookContentRender.Render(location);
        location.IsArchived = true;
        await Repo.UpdateLocationAsync(location);
        return new ContentChange(Texts.T("content.locationArchived", new { name = location.Name }), before, "");
    }

    /// <summary>Puts a location back to <paramref name="rendered"/>; "" archives the one the chat added.</summary>
    public Task<ContentChange> RestoreLocationAsync(int bookId, string name, string rendered) =>
        rendered.Length == 0
            ? ArchiveLocationAsync(bookId, name)
            : UpsertLocationAsync(bookId, name, BookContentRender.Parse(rendered));

    // ── Chapters (append-only: a new chapter always goes at the end) ────────────

    /// <summary>
    /// Adds an outline-only chapter: at the end of <paramref name="sectionId"/>, or after the last one as a section of
    /// its own.
    /// </summary>
    public async Task<ContentChange> AddChapterAsync(int bookId, IReadOnlyDictionary<string, string> fields, int? sectionId = null)
    {
        if (sectionId is int sid) await LoadActiveSectionAsync(bookId, sid);
        var chapters = (await Repo.GetChaptersAsync(bookId)).ToList();
        var chapter = new Chapter { BookId = bookId, SectionId = sectionId, Number = (chapters.Count == 0 ? 0 : chapters.Max(c => c.Number)) + 1 };
        ApplyOutline(chapter, fields);
        if (chapter.Title.Length == 0) chapter.Title = $"Chapter {chapter.Number}";
        chapter = await Repo.AddChapterAsync(chapter);
        await MarkPhaseCompleteAsync(bookId, b => b.ChaptersStatus = PlanningPhaseStatus.Complete);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapter.Id);
        return new ContentChange(Texts.T("content.chapterAdded", new { n = chapter.Number, title = chapter.Title }), "", BookContentRender.Render(chapter), chapter.Id);
    }

    /// <summary>
    /// Sets outline fields of a chapter; its number, prose and status stay as they are. Its section's plan is not
    /// changed, even when the chapter is the section's only one.
    /// </summary>
    public async Task<ContentChange> UpdateChapterOutlineAsync(
        int bookId, int chapterId, IReadOnlyDictionary<string, string> changes, string createdBy = AgentCreatedBy.BookChat)
    {
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        var before = BookContentRender.Render(chapter);
        ApplyOutline(chapter, BookContentRender.Merge(BookContentRender.Fields(chapter), changes));
        // Saved as a chapter version (the version list shows it; a manual edit amends a manual version).
        await Repo.AddChapterVersionAsync(new ChapterVersion
        {
            ChapterId = chapterId, BookId = bookId, Title = chapter.Title, Outline = chapter.Outline,
            Content = chapter.Content, Status = chapter.Status, PovCharacter = chapter.PovCharacter,
            CharactersInvolvedJson = chapter.CharactersInvolvedJson, PlotThreadsJson = chapter.PlotThreadsJson,
            ForeshadowingNotes = chapter.ForeshadowingNotes, PayoffNotes = chapter.PayoffNotes,
            MustInclude = chapter.MustInclude, InnerLine = chapter.InnerLine, KeepOut = chapter.KeepOut, StoryDate = chapter.StoryDate,
            CreatedBy = createdBy,   // the prose is unchanged: the repository moves its embeddings over
        });
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId);
        return new ContentChange(Texts.T("content.outlineUpdated", new { n = chapter.Number }), before, BookContentRender.Render(chapter), chapterId);
    }

    private static void ApplyOutline(Chapter chapter, IReadOnlyDictionary<string, string> fields)
    {
        string Get(string k) => fields.TryGetValue(k, out var v) ? v.Trim() : "";
        if (Get("title").Length > 0) chapter.Title = Get("title");
        chapter.Outline = Get("outline");
        chapter.PovCharacter = Get("povCharacter");
        chapter.CharactersInvolvedJson = BookContentRender.NameListJson(Get("charactersInvolved"));
        chapter.PlotThreadsJson = BookContentRender.NameListJson(Get("plotThreads"));
        chapter.ForeshadowingNotes = Get("foreshadowingNotes");
        chapter.PayoffNotes = Get("payoffNotes");
        chapter.MustInclude = ChapterBrief.Clean(Get(BookContentRender.MustIncludeField));
        chapter.InnerLine = Get("innerLine");
        chapter.KeepOut = Get("keepOut");
        chapter.StoryDate = Get("storyDate");
    }

    // ── Continuing a book ───────────────────────────────────────────────────────

    /// <summary>
    /// Starts a continuation with the people and places of <paramref name="from"/> as they stand at its end: each card and
    /// location keeps what it was and gets what changed during that book added; plot threads that are still open come along.
    /// Section numbers belong to the old book and are left empty.
    /// </summary>
    public async Task CarryOverAsync(Book from, int toBookId)
    {
        var cards = (await Repo.GetCharacterCardsAsync(from.Id)).ToList();
        var locations = (await Repo.GetLocationsAsync(from.Id)).ToList();
        var changes = StoryChanges.Lines(await Repo.GetStoryChangesAsync(from.Id), await Repo.GetChaptersAsync(from.Id), cards, locations)
            .ToLookup(c => (c.IsLocation, c.Subject), c => c.Description.Trim());
        using var _ = Texts.Use(SupportedLanguages.Find(from.Language));
        string With(string text, bool isLocation, string name) =>
            changes[(isLocation, name)].ToList() is not { Count: > 0 } list ? text
                : (text.Trim() + "\n\n" + Texts.T("content.changedInBook", new { title = from.Title }) + "\n" +
                   string.Join("\n", list.Select(c => $"- {c}"))).Trim();

        foreach (var c in cards)
        {
            var card = await Repo.AddCharacterCardAsync(new CharacterCard
            {
                BookId = toBookId, Name = c.Name, Role = c.Role, PhysicalDescription = c.PhysicalDescription, Personality = c.Personality,
                Backstory = With(c.Backstory, false, c.Name), BirthDate = c.BirthDate, GoalMotivation = c.GoalMotivation, Arc = c.Arc, Notes = c.Notes,
            });
            await Repo.AddCharacterVersionAsync(new CharacterCardVersion
            {
                CharacterCardId = card.Id, BookId = toBookId, Name = card.Name, Role = card.Role, PhysicalDescription = card.PhysicalDescription,
                Personality = card.Personality, Backstory = card.Backstory, BirthDate = card.BirthDate, GoalMotivation = card.GoalMotivation,
                Arc = card.Arc, Notes = card.Notes, CreatedBy = EditSources.User,
            });
        }
        foreach (var l in locations)
            await Repo.AddLocationAsync(new LocationCard
                { BookId = toBookId, Name = l.Name, Description = With(l.Description, true, l.Name), Rules = l.Rules, Notes = l.Notes });
        foreach (var t in (await Repo.GetPlotThreadsAsync(from.Id)).Where(t => t.Status != PlotThreadStatus.Resolved))
        {
            var thread = await Repo.AddPlotThreadAsync(new PlotThread
                { BookId = toBookId, Name = t.Name, Description = t.Description, Type = t.Type, Status = t.Status, Payoff = t.Payoff });
            await Repo.AddPlotThreadVersionAsync(new PlotThreadVersion
            {
                PlotThreadId = thread.Id, BookId = toBookId, Name = thread.Name, Description = thread.Description,
                Type = thread.Type, Status = thread.Status, CreatedBy = EditSources.User,
            });
        }
    }

    // ── Details of the brief ────────────────────────────────────────────────────

    /// <summary>
    /// Adds details to the chapter's brief, leaving the rest of its plan as it is. <see cref="ContentChange.After"/> holds
    /// the ones that were not there yet, for the undo (<see cref="RemoveDetailAsync"/>).
    /// </summary>
    public async Task<ContentChange> AddDetailAsync(int bookId, int chapterId, string details)
    {
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        var added = NewDetails(chapter.MustInclude, details);
        var brief = ChapterBrief.Append(chapter.MustInclude, details);
        if (brief != ChapterBrief.Clean(chapter.MustInclude))
            await UpdateChapterOutlineAsync(bookId, chapterId, MustInclude(brief));
        return new ContentChange(
            Texts.T(added.Length > 0 ? "content.detailAdded" : "content.detailKnown", new { n = chapter.Number }), "", added, chapterId);
    }

    public async Task<ContentChange> RemoveDetailAsync(int bookId, int chapterId, string details)
    {
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        await UpdateChapterOutlineAsync(bookId, chapterId, MustInclude(ChapterBrief.Without(chapter.MustInclude, details)));
        return new ContentChange(Texts.T("content.detailRemoved", new { n = chapter.Number }), details, "", chapterId);
    }

    /// <summary>Adds details to a section's brief (and its only chapter's, when they share one plan).</summary>
    public async Task<ContentChange> AddSectionDetailAsync(int bookId, int sectionId, string details)
    {
        var section = await LoadActiveSectionAsync(bookId, sectionId);
        var added = NewDetails(section.MustInclude, details);
        var brief = ChapterBrief.Append(section.MustInclude, details);
        if (brief != ChapterBrief.Clean(section.MustInclude))
            await UpdateSectionPlanAsync(bookId, sectionId, MustInclude(brief));
        return new ContentChange(
            Texts.T(added.Length > 0 ? "content.sectionDetailAdded" : "content.sectionDetailKnown", new { n = section.Number }), "", added, SectionId: sectionId);
    }

    public async Task<ContentChange> RemoveSectionDetailAsync(int bookId, int sectionId, string details)
    {
        var section = await LoadActiveSectionAsync(bookId, sectionId);
        await UpdateSectionPlanAsync(bookId, sectionId, MustInclude(ChapterBrief.Without(section.MustInclude, details)));
        return new ContentChange(Texts.T("content.sectionDetailRemoved", new { n = section.Number }), details, "", SectionId: sectionId);
    }

    private static Dictionary<string, string> MustInclude(string text) => new() { [BookContentRender.MustIncludeField] = text };

    private static string NewDetails(string current, string details) =>
        ChapterBrief.Without(details, current);

    /// <summary>
    /// Archives a chapter (it keeps its place; the chapters after it are renumbered): any chapter not written yet, and
    /// of the written ones only the last — the story told so far is not cut out of the middle.
    /// </summary>
    public async Task<ContentChange> ArchiveLastChapterAsync(int bookId, int chapterId)
    {
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        var last = (await Repo.GetChaptersAsync(bookId)).MaxBy(c => c.Number);
        if (last?.Id != chapterId && chapter.Content.Trim().Length > 0)
            throw new InvalidOperationException(Texts.T("content.onlyLastWritten", new { n = chapter.Number }));
        var before = BookContentRender.Render(chapter);
        await Repo.ArchiveChapterAsync(bookId, chapterId);
        try { await VectorStore.DeleteChapterChunksAsync(bookId, chapterId); }
        catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Removing archived chapter chunks failed.", bookId); }
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId);
        return new ContentChange(Texts.T("content.chapterRemoved", new { n = chapter.Number, title = chapter.Title }), before, "", chapterId);
    }

    /// <summary>Brings an archived chapter back in its place (the chapters after it are renumbered).</summary>
    public async Task<ContentChange> RestoreLastChapterAsync(int bookId, int chapterId)
    {
        var chapter = await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
        if (!chapter.IsArchived) throw new InvalidOperationException(Texts.T("content.chapterNotArchived", new { n = chapter.Number }));
        await Repo.RestoreChapterAsync(bookId, chapterId);
        var restored = await LoadActiveChapterAsync(bookId, chapterId);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId);
        return new ContentChange(Texts.T("content.chapterBroughtBack", new { n = restored.Number }), "", BookContentRender.Render(restored), chapterId);
    }

    // ── Chapter order: insert, move, split ──────────────────────────────────────

    /// <summary>
    /// Thrown by the structure changes below while an agent run works on the book: a run holds its own list of
    /// chapters, and moving them under it would write the wrong one.
    /// </summary>
    public sealed class BookBusyException() : InvalidOperationException(Texts.T("content.busy"));

    /// <summary>
    /// The active chapters before Chapter <paramref name="number"/> with no prose yet — writing it first skips them, so
    /// the UI and the bot ask before doing that.
    /// </summary>
    public static IReadOnlyList<Chapter> UnwrittenBefore(IEnumerable<Chapter> chapters, int number) =>
        chapters.Where(c => !c.IsArchived && c.Number < number && string.IsNullOrWhiteSpace(c.Content)).OrderBy(c => c.Number).ToList();

    /// <summary>"Chapters 2 and 3 are" / "Chapter 2 is" — for the skip warning.</summary>
    public static string ChapterList(IReadOnlyList<Chapter> chapters) => chapters.Count switch
    {
        1 => $"Chapter {chapters[0].Number} is",
        _ => $"Chapters {string.Join(", ", chapters.Take(chapters.Count - 1).Select(c => c.Number))} and {chapters[^1].Number} are",
    };

    /// <summary>Refuses a structure change while a run occupies the book (the caller is not that run).</summary>
    public void EnsureNoActiveRun(int bookId)
    {
        if (StateService.GetStatus(bookId) is { IsActive: true }) throw new BookBusyException();
    }

    /// <summary>
    /// Adds an outline-only chapter right after <paramref name="afterChapterId"/> (null = at the start): in the anchor's
    /// section with <paramref name="sameSection"/>, otherwise as a new section of its own after the anchor's section.
    /// With <paramref name="sectionId"/> it goes into that section instead: after the anchor (which must be in it), or
    /// first in it when the anchor is null.
    /// </summary>
    public async Task<ContentChange> InsertChapterAsync(int bookId, int? afterChapterId, IReadOnlyDictionary<string, string> fields,
        bool sameSection = false, int? sectionId = null)
    {
        if (afterChapterId is int afterId) await LoadActiveChapterAsync(bookId, afterId);
        if (sectionId is int sid) await LoadActiveSectionAsync(bookId, sid);
        var chapter = new Chapter { BookId = bookId, SectionId = sectionId };
        ApplyOutline(chapter, fields);
        chapter = await Repo.InsertChapterAsync(chapter, afterChapterId, sameSection);
        if (chapter.Title.Length == 0)
        {
            chapter.Title = $"Chapter {chapter.Number}";
            await Repo.UpdateChapterAsync(chapter);
            // A section of its own was made with the chapter's (empty) title: it shares the one the chapter just got.
            if (await Repo.GetSectionAsync(bookId, chapter.SectionId!.Value) is { Title.Length: 0 } untitled
                && (await Repo.GetChaptersAsync(bookId)).Count(c => c.SectionId == untitled.Id) == 1)
            {
                untitled.Title = chapter.Title;
                await Repo.UpdateSectionAsync(untitled);
            }
        }
        await MarkPhaseCompleteAsync(bookId, b => b.ChaptersStatus = PlanningPhaseStatus.Complete);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapter.Id);
        return new ContentChange(Texts.T("content.chapterAdded", new { n = chapter.Number, title = chapter.Title }), "", BookContentRender.Render(chapter), chapter.Id);
    }

    /// <summary>Moves a chapter to right after <paramref name="afterChapterId"/> (null = to the start).</summary>
    public async Task<ContentChange> MoveChapterAsync(int bookId, int chapterId, int? afterChapterId)
    {
        var chapter = await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found.");
        var before = BookContentRender.Render(chapter);
        var wasNumber = chapter.Number;
        await Repo.MoveChapterAsync(bookId, chapterId, afterChapterId);
        var moved = (await Repo.GetChapterAsync(bookId, chapterId))!;
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId);
        var note = moved.IsArchived ? Texts.T("content.movedArchivedChapter", new { title = moved.Title })
            : wasNumber == moved.Number ? Texts.T("content.chapterStays", new { n = moved.Number })
            : Texts.T("content.chapterMoved", new { from = wasNumber, n = moved.Number });
        return new ContentChange(note, before, BookContentRender.Render(moved), chapterId);
    }

    /// <summary>
    /// Replaces exact pieces of a chapter's prose, all or none: every old text must occur exactly once, and they must
    /// not overlap. Saved as a chapter version; the caller queues its embedding (<see cref="PatchChapterResult.VersionId"/>).
    /// Prose left empty clears the chapter back to its outline.
    /// </summary>
    public async Task<PatchChapterResult> PatchChapterAsync(
        int bookId, int chapterId, IReadOnlyList<ChapterTextPatch> patches,
        string createdBy = "user", CancellationToken ct = default)
    {
        EnsureNoActiveRun(bookId);
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        var content = ApplyPatches(chapter.Content ?? string.Empty, patches);
        if (content == chapter.Content) return new PatchChapterResult(chapter, 0, null);
        if (string.IsNullOrWhiteSpace(content))
        {
            await ClearProseAsync(bookId, chapterId, createdBy, ct);
            return new PatchChapterResult(await LoadActiveChapterAsync(bookId, chapterId), patches.Count, null);
        }

        var saved = await Repo.AddChapterVersionAsync(CreateChapterVersion(chapter, content, chapter.Status, createdBy));
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
        return new PatchChapterResult(await LoadActiveChapterAsync(bookId, chapterId), patches.Count, saved.Id);
    }

    /// <summary>The text with every patch applied; throws, naming the edit, when one does not fit.</summary>
    internal static string ApplyPatches(string original, IReadOnlyList<ChapterTextPatch> patches)
    {
        if (patches.Count == 0) throw new InvalidOperationException(Texts.T("api.patch.none"));
        var matches = new List<(int Offset, int N, ChapterTextPatch Patch)>();
        for (var i = 0; i < patches.Count; i++)
        {
            var (patch, n) = (patches[i], i + 1);
            if (string.IsNullOrEmpty(patch.Old) || patch.Replacement is null)
                throw new InvalidOperationException(Texts.T("api.patch.incomplete", new { n }));
            var old = patch.Old.Length <= 80 ? patch.Old : patch.Old[..80] + "…";
            var first = original.IndexOf(patch.Old, StringComparison.Ordinal);
            if (first < 0) throw new InvalidOperationException(Texts.T("api.patch.notFound", new { n, old }));
            // From the next character, so occurrences that overlap count too.
            if (original.IndexOf(patch.Old, first + 1, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException(Texts.T("api.patch.notUnique", new { n, old }));
            matches.Add((first, n, patch));
        }

        matches.Sort((x, y) => x.Offset.CompareTo(y.Offset));
        for (var i = 1; i < matches.Count; i++)
            if (matches[i - 1].Offset + matches[i - 1].Patch.Old!.Length > matches[i].Offset)
                throw new InvalidOperationException(Texts.T("api.patch.overlap", new { a = matches[i - 1].N, b = matches[i].N }));

        var content = original;
        foreach (var (offset, _, patch) in Enumerable.Reverse(matches))
            content = content.Remove(offset, patch.Old!.Length).Insert(offset, patch.Replacement!);
        return content;
    }

    /// <summary>
    /// Joins the next chapter onto this one and archives it, without an LLM call: prose, outline, brief, notes and summary
    /// are the two chapters' one after the other, and the state after the merged chapter is the state after its second
    /// half. Always a version of its own, so the prose before the merge stays in the history. The caller queues the
    /// embedding of <c>VersionId</c> (null when neither chapter is written).
    /// </summary>
    public async Task<(Chapter First, Chapter Second, int? VersionId)> MergeChapterAsync(
        int bookId, int firstChapterId, int secondChapterId, CancellationToken ct = default)
    {
        EnsureNoActiveRun(bookId);
        var first = await LoadActiveChapterAsync(bookId, firstChapterId);
        var second = await LoadActiveChapterAsync(bookId, secondChapterId);
        var active = ChapterOrdering.InOrder(await Repo.GetChaptersAsync(bookId)).ToList();
        var firstIndex = active.FindIndex(c => c.Id == first.Id);
        if (firstIndex < 0 || active.FindIndex(c => c.Id == second.Id) != firstIndex + 1)
            throw new InvalidOperationException(Texts.T("api.merge.adjacent"));

        var written = new[] { first, second }.Where(ChapterOrdering.IsWritten).ToList();
        var versions = await Repo.GetActiveChapterVersionIdsAsync(bookId);
        // A half whose summary is missing or outdated leaves the joined one marked as outdated.
        var summaryCurrent = written.Count > 0 && written.All(c => ChapterSummarizer.IsSummaryCurrent(c, versions));
        var summary = Joined(written.Select(c => c.Summary));
        var end = written.LastOrDefault(c => (c.StateAfter + c.InnerAfter + c.RelationshipsAfter).Trim().Length > 0);
        var (state, inner, relationships) = (end?.StateAfter ?? "", end?.InnerAfter ?? "", end?.RelationshipsAfter ?? "");

        var merged = CreateChapterVersion(first, Joined(written.Select(c => c.Content)),
            // As far along as the less finished of the written halves; an unwritten half does not count.
            written.Count > 0 ? written.Min(c => c.Status) : first.Status, AgentCreatedBy.Merge);
        merged.Outline = Joined([first.Outline, second.Outline]);
        merged.MustInclude = ChapterBrief.Append(first.MustInclude, second.MustInclude);
        merged.InnerLine = Joined([first.InnerLine, second.InnerLine]);
        merged.KeepOut = Joined([first.KeepOut, second.KeepOut]);
        merged.ForeshadowingNotes = Joined([first.ForeshadowingNotes, second.ForeshadowingNotes]);
        merged.PayoffNotes = Joined([first.PayoffNotes, second.PayoffNotes]);
        merged.CharactersInvolvedJson = JoinedNames(first.CharactersInvolvedJson, second.CharactersInvolvedJson);
        merged.PlotThreadsJson = JoinedNames(first.PlotThreadsJson, second.PlotThreadsJson);
        if (string.IsNullOrWhiteSpace(merged.StoryDate)) merged.StoryDate = second.StoryDate;
        if (string.IsNullOrWhiteSpace(merged.PovCharacter)) merged.PovCharacter = second.PovCharacter;
        var saved = await Repo.AddChapterVersionAsync(merged);

        first = await LoadActiveChapterAsync(bookId, first.Id);
        first.Summary = summary;
        first.StateAfter = state;
        first.InnerAfter = inner;
        first.RelationshipsAfter = relationships;
        first.SummaryVersionId = summaryCurrent ? saved.Id : null;
        await Repo.UpdateChapterAsync(first);

        await Repo.ArchiveChapterAsync(bookId, second.Id);
        try { await VectorStore.DeleteChapterChunksAsync(bookId, second.Id, ct); }
        catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Removing merged chapter chunks failed.", bookId); }
        await Notifier.NotifyChapterUpdatedAsync(bookId, first.Id, ct);
        await Notifier.NotifyChapterUpdatedAsync(bookId, second.Id, ct);
        return ((await Repo.GetChapterAsync(bookId, first.Id))!, (await Repo.GetChapterAsync(bookId, second.Id))!,
            written.Count > 0 ? saved.Id : null);
    }

    /// <summary>The texts that say something, a blank line between them.</summary>
    private static string Joined(IEnumerable<string?> parts) =>
        string.Join("\n\n", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));

    private static string JoinedNames(string first, string second)
    {
        static IEnumerable<string> Names(string json)
        {
            try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
            catch (JsonException) { return []; }
        }
        return JsonSerializer.Serialize(Names(first).Concat(Names(second)).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Splits a chapter in two by its outline: the chapter keeps its title and gets <paramref name="firstOutline"/>,
    /// a new chapter right after it in the same section gets <paramref name="secondTitle"/> / <paramref name="secondOutline"/>
    /// (and the same POV, characters and plot threads). Both go back to Outlined to be written again — the old prose
    /// stays in the first chapter's versions. A section that had only this chapter keeps the whole outline as its own
    /// plan.
    /// </summary>
    public async Task<(Chapter First, Chapter Second)> SplitChapterAsync(
        int bookId, int chapterId, string firstOutline, string secondTitle, string secondOutline, CancellationToken ct = default)
    {
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        if (string.IsNullOrWhiteSpace(firstOutline) || string.IsNullOrWhiteSpace(secondOutline))
            throw new InvalidOperationException(Texts.T("content.halvesNeedOutline"));

        // The second half first: once the section has two chapters, the first half's outline is no longer mirrored
        // onto the section, which keeps the whole one.
        var second = await Repo.InsertChapterAsync(new Chapter
        {
            BookId = bookId, SectionId = chapter.SectionId, Title = secondTitle.Trim(), Outline = secondOutline.Trim(),
            PovCharacter = chapter.PovCharacter, CharactersInvolvedJson = chapter.CharactersInvolvedJson,
            PlotThreadsJson = chapter.PlotThreadsJson,
            // What happens inside the character and what stays out hold for both halves. The agreed details stay with the
            // first half: the author moves the ones that belong in the second.
            InnerLine = chapter.InnerLine, KeepOut = chapter.KeepOut, StoryDate = chapter.StoryDate,
        }, chapterId, sameSection: true);
        if (second.Title.Length == 0)
        {
            second.Title = $"{chapter.Title} (II)";
            await Repo.UpdateChapterAsync(second);
        }

        await Repo.AddChapterVersionAsync(new ChapterVersion
        {
            ChapterId = chapterId, BookId = bookId, Title = chapter.Title, Outline = firstOutline.Trim(),
            Content = string.Empty, Status = ChapterStatus.Outlined, PovCharacter = chapter.PovCharacter,
            CharactersInvolvedJson = chapter.CharactersInvolvedJson, PlotThreadsJson = chapter.PlotThreadsJson,
            ForeshadowingNotes = chapter.ForeshadowingNotes, PayoffNotes = chapter.PayoffNotes,
            MustInclude = chapter.MustInclude, InnerLine = chapter.InnerLine, KeepOut = chapter.KeepOut, StoryDate = chapter.StoryDate,
            CreatedBy = AgentCreatedBy.Split,   // never amends a manual version: the old prose must stay in the history
        });
        if (!string.IsNullOrEmpty(chapter.Content))
        {
            try { await VectorStore.DeleteChapterChunksAsync(bookId, chapterId, ct); }
            catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Removing chapter chunks failed.", bookId); }
        }
        var first = (await Repo.GetChapterAsync(bookId, chapterId))!;
        first.Summary = string.Empty;
        first.SummaryVersionId = null;
        first.StateAfter = string.Empty;
        first.InnerAfter = string.Empty;
        first.RelationshipsAfter = string.Empty;
        await Repo.UpdateChapterAsync(first);

        await Notifier.NotifyChapterUpdatedAsync(bookId, first.Id, ct);
        await Notifier.NotifyChapterUpdatedAsync(bookId, second.Id, ct);
        return (first, second);
    }

    // ── Sections ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sets a section's plan. The section leads: when it has a single active chapter with the same plan as the section
    /// before the change, that chapter's outline gets the change too (as a chapter version); a chapter whose plan
    /// differs keeps its own. A chapter's edits never change its section. A "chapters" entry
    /// (<see cref="BookContentRender.PlannedChaptersField"/>) sets how many chapters the section is planned for.
    /// Before/after are <see cref="BookContentRender.RenderPlan"/>.
    /// </summary>
    public async Task<ContentChange> UpdateSectionPlanAsync(
        int bookId, int sectionId, IReadOnlyDictionary<string, string> changes, string createdBy = AgentCreatedBy.BookChat)
    {
        var section = await LoadActiveSectionAsync(bookId, sectionId);
        var before = BookContentRender.RenderPlan(section);
        var plan = changes.Where(kv => kv.Key != BookContentRender.PlannedChaptersField).ToDictionary();
        var active = (await Repo.GetChaptersAsync(bookId)).Where(c => c.SectionId == sectionId).ToList();
        if (plan.Count > 0)
        {
            if (active.Count == 1 && section.HasPlanOf(active[0]))
                await UpdateChapterOutlineAsync(bookId, active[0].Id, plan, createdBy);
            var merged = new Chapter();
            merged.CopyPlanFrom(section);
            ApplyOutline(merged, BookContentRender.Merge(BookContentRender.Fields(section), plan));
            section.CopyPlanFrom(merged);
            await Repo.UpdateSectionAsync(section);
            if (active.Count > 0) await Notifier.NotifyChapterUpdatedAsync(bookId, active[0].Id);
        }
        if (BookContentRender.Number(changes.GetValueOrDefault(BookContentRender.PlannedChaptersField)) is int planned)
        {
            var fresh = (await Repo.GetSectionAsync(bookId, sectionId))!;
            fresh.PlannedChapters = Math.Max(1, planned);
            await Repo.UpdateSectionAsync(fresh);
            if (active.Count > 0) await Notifier.NotifyChapterUpdatedAsync(bookId, active[0].Id);
        }
        var after = (await Repo.GetSectionAsync(bookId, sectionId))!;
        return new ContentChange(Texts.T("content.sectionPlanUpdated", new { n = after.Number }), before, BookContentRender.RenderPlan(after), SectionId: sectionId);
    }

    /// <summary>
    /// Adds a section with one outline-only chapter holding its plan (as the planner makes them): at the end, after
    /// <paramref name="afterSectionId"/>, or with <paramref name="atStart"/> first. A "chapters" entry sets how many
    /// chapters it is planned for (1 by default).
    /// </summary>
    public async Task<ContentChange> AddSectionAsync(int bookId, int? afterSectionId, bool atStart, IReadOnlyDictionary<string, string> fields)
    {
        int? anchorChapterId = null;
        if (afterSectionId is int afterId)
        {
            var after = await LoadActiveSectionAsync(bookId, afterId);
            // Any chapter of it will do: the new section goes after the anchor's whole section.
            anchorChapterId = (await Repo.GetChaptersAsync(bookId)).FirstOrDefault(c => c.SectionId == after.Id)?.Id
                ?? throw new InvalidOperationException(Texts.T("content.sectionNoChapter", new { n = after.Number }));
        }
        var chapter = new Chapter { BookId = bookId };
        ApplyOutline(chapter, fields);
        chapter = anchorChapterId is null && !atStart
            ? await Repo.AddChapterAsync(chapter)
            : await Repo.InsertChapterAsync(chapter, anchorChapterId);
        if (chapter.Title.Length == 0)
        {
            chapter.Title = $"Chapter {chapter.Number}";
            await Repo.UpdateChapterAsync(chapter);
        }
        var section = (await Repo.GetSectionAsync(bookId, chapter.SectionId!.Value))!;
        // The section was made with the chapter's plan; an untitled one shares the title the chapter just got.
        if (section.Title.Length == 0) section.Title = chapter.Title;
        section.PlannedChapters = Math.Max(1, BookContentRender.Number(fields.GetValueOrDefault(BookContentRender.PlannedChaptersField)) ?? 1);
        await Repo.UpdateSectionAsync(section);
        await MarkPhaseCompleteAsync(bookId, b => b.ChaptersStatus = PlanningPhaseStatus.Complete);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapter.Id);
        section = (await Repo.GetSectionAsync(bookId, section.Id))!;
        return new ContentChange(
            section.PlannedChapters > 1
                ? Texts.T("content.sectionAddedPlanned", new { n = section.Number, title = section.Title, chapter = chapter.Number, count = section.PlannedChapters })
                : Texts.T("content.sectionAdded", new { n = section.Number, title = section.Title, chapter = chapter.Number }),
            "", BookContentRender.RenderPlan(section), chapter.Id, SectionId: section.Id);
    }

    /// <summary>Moves a section with its chapters to right after <paramref name="afterSectionId"/> (null = to the start).</summary>
    public async Task<ContentChange> MoveSectionAsync(int bookId, int sectionId, int? afterSectionId)
    {
        var section = await Repo.GetSectionAsync(bookId, sectionId)
            ?? throw new InvalidOperationException($"Section {sectionId} not found.");
        var wasNumber = section.Number;
        var before = BookContentRender.RenderPlan(section);
        await Repo.MoveSectionAsync(bookId, sectionId, afterSectionId);
        var moved = (await Repo.GetSectionAsync(bookId, sectionId))!;
        await NotifySectionAsync(bookId, sectionId);
        return new ContentChange(moved.IsArchived ? Texts.T("content.movedArchivedSection", new { title = moved.Title })
            : wasNumber == moved.Number ? Texts.T("content.sectionStays", new { n = moved.Number })
            : Texts.T("content.sectionMoved", new { from = wasNumber, n = moved.Number }),
            before, moved.IsArchived ? "" : BookContentRender.RenderPlan(moved), SectionId: sectionId);
    }

    /// <summary>Moves a chapter into a section, after <paramref name="afterChapterId"/> of it (null = first).</summary>
    public async Task<ContentChange> MoveChapterToSectionAsync(int bookId, int chapterId, int sectionId, int? afterChapterId)
    {
        await Repo.MoveChapterToSectionAsync(bookId, chapterId, sectionId, afterChapterId);
        var moved = (await Repo.GetChapterAsync(bookId, chapterId))!;
        var section = await Repo.GetSectionAsync(bookId, sectionId);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId);
        return new ContentChange(Texts.T("content.chapterInSection", new { n = moved.Number, section = section?.Number }), "", "", chapterId);
    }

    public async Task<ContentChange> ArchiveSectionAsync(int bookId, int sectionId)
    {
        var section = await LoadActiveSectionAsync(bookId, sectionId);
        var before = BookContentRender.RenderPlan(section);
        var chapters = (await Repo.GetChaptersAsync(bookId)).Where(c => c.SectionId == sectionId).ToList();
        await Repo.ArchiveSectionAsync(bookId, sectionId);
        foreach (var c in chapters)
        {
            try { await VectorStore.DeleteChapterChunksAsync(bookId, c.Id); }
            catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Removing archived chapter chunks failed.", bookId); }
        }
        await NotifySectionAsync(bookId, sectionId);
        return new ContentChange(Texts.T("content.sectionArchived", new { n = section.Number, title = section.Title, count = chapters.Count }), before, "", SectionId: sectionId);
    }

    public async Task<ContentChange> RestoreSectionAsync(int bookId, int sectionId)
    {
        await Repo.RestoreSectionAsync(bookId, sectionId);
        var section = (await Repo.GetSectionAsync(bookId, sectionId))!;
        await NotifySectionAsync(bookId, sectionId);
        return new ContentChange(Texts.T("content.sectionBroughtBack", new { n = section.Number, title = section.Title }), "", BookContentRender.RenderPlan(section), SectionId: sectionId);
    }

    /// <summary>
    /// Tells the UI the structure changed through one of the section's chapters: it reloads every chapter and section
    /// when that chapter's place or number changed.
    /// </summary>
    private async Task NotifySectionAsync(int bookId, int sectionId)
    {
        var chapter = (await Repo.GetChaptersAsync(bookId, includeArchived: true)).FirstOrDefault(c => c.SectionId == sectionId);
        if (chapter is not null) await Notifier.NotifyChapterUpdatedAsync(bookId, chapter.Id);
    }

    private async Task<Section> LoadActiveSectionAsync(int bookId, int sectionId)
    {
        var section = await Repo.GetSectionAsync(bookId, sectionId)
            ?? throw new InvalidOperationException($"Section {sectionId} not found.");
        return section.IsArchived ? throw new InvalidOperationException(Texts.T("content.sectionArchivedRestoreFirst", new { n = section.Number })) : section;
    }

    // ── Prose ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// 🧹 Clears a chapter back to its outline: a new, empty version (the written one stays in its history, where it can
    /// be restored), its summary dropped and its passages removed from RAG — so nothing written later leans on the old
    /// text. <paramref name="createdBy"/> is who asked ("user", "telegram").
    /// </summary>
    public async Task<ContentChange> ClearProseAsync(int bookId, int chapterId, string createdBy, CancellationToken ct = default)
    {
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        var before = chapter.Content;
        if (before.Trim().Length == 0) throw new InvalidOperationException(Texts.T("chat.notWritten", new { n = chapter.Number }));
        await Repo.AddChapterVersionAsync(CreateChapterVersion(chapter, "", ChapterStatus.Outlined, createdBy));
        try { await VectorStore.DeleteChapterChunksAsync(bookId, chapterId, ct); }
        catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Removing chapter chunks failed.", bookId); }
        chapter = await LoadActiveChapterAsync(bookId, chapterId);
        chapter.Summary = string.Empty;
        chapter.SummaryVersionId = null;
        chapter.StateAfter = string.Empty;
        chapter.InnerAfter = string.Empty;
        chapter.RelationshipsAfter = string.Empty;
        chapter.Status = ChapterStatus.Outlined;
        await Repo.UpdateChapterAsync(chapter);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
        return new ContentChange(Texts.T("content.proseCleared", new { n = chapter.Number }), before, "", chapterId);
    }

    /// <summary>The chapter's active version id, or null when it has none (never written).</summary>
    public async Task<int?> ActiveVersionIdAsync(int bookId, int chapterId) =>
        (await Repo.GetActiveChapterVersionIdsAsync(bookId)).TryGetValue(chapterId, out var id) ? id : null;

    /// <summary>
    /// Undoes a prose change: makes <paramref name="versionId"/> the active version again, or — when the chapter
    /// had no prose before — clears it back to an outline.
    /// </summary>
    public async Task<ContentChange> RestoreProseAsync(int bookId, int chapterId, int? versionId, CancellationToken ct)
    {
        var chapter = await LoadActiveChapterAsync(bookId, chapterId);
        var before = chapter.Content;
        if (versionId is int id)
        {
            var version = await Repo.ActivateChapterVersionAsync(bookId, chapterId, id);
            if (!version.HasEmbeddings && !string.IsNullOrEmpty(version.Content))
            {
                var (_, config) = await GetChatClientAsync(bookId);
                try { await IndexChapterAsync(bookId, chapterId, version.Id, config, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Indexing the restored version failed.", bookId); }
            }
        }
        else
        {
            try { await VectorStore.DeleteChapterChunksAsync(bookId, chapterId, ct); }
            catch (Exception ex) { Logger.LogWarning(ex, "[Book {BookId}] Removing chapter chunks failed.", bookId); }
            chapter.Content = string.Empty;
            chapter.Summary = string.Empty;
            chapter.SummaryVersionId = null;
            chapter.StateAfter = string.Empty;
            chapter.InnerAfter = string.Empty;
            chapter.RelationshipsAfter = string.Empty;
            chapter.Status = ChapterStatus.Outlined;
            await Repo.UpdateChapterAsync(chapter);
        }
        var after = await LoadActiveChapterAsync(bookId, chapterId);
        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
        return new ContentChange(versionId is null ? Texts.T("content.proseCleared", new { n = after.Number }) : Texts.T("content.proseRestored", new { n = after.Number }),
            before, after.Content, chapterId);
    }

    // ── Changes (a character's or a location's state from a chapter on) ─────────

    /// <summary>Adds a change of the character or location <paramref name="name"/> from chapter <paramref name="fromChapterId"/> on.</summary>
    public async Task<ContentChange> AddStoryChangeAsync(int bookId, bool isLocation, string name, int fromChapterId, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException(Texts.T("content.changeNeedsText"));
        var chapter = await Repo.GetChapterAsync(bookId, fromChapterId);
        if (chapter is null || chapter.IsArchived) throw new InvalidOperationException(Texts.T("content.changeNoChapter"));
        var change = new StoryChange { BookId = bookId, FromChapterId = fromChapterId, Description = text.Trim() };
        if (isLocation)
            change.LocationCardId = (await FindLocationAsync(bookId, name)
                ?? throw new InvalidOperationException(Texts.T("content.noLocation", new { name }))).Id;
        else
            change.CharacterCardId = (await FindCharacterAsync(bookId, name)
                ?? throw new InvalidOperationException(Texts.T("content.noCharacter", new { name }))).Id;
        change = await Repo.AddStoryChangeAsync(change);
        return new ContentChange(Texts.T("content.changeAdded", new { name, n = chapter.Number }), "", change.Description, StoryChangeId: change.Id);
    }

    public Task<ContentChange> ArchiveStoryChangeAsync(int bookId, int changeId) => SetChangeArchivedAsync(bookId, changeId, true);

    /// <summary>Brings an archived change back (the undo of archive_change).</summary>
    public Task<ContentChange> RestoreStoryChangeAsync(int bookId, int changeId) => SetChangeArchivedAsync(bookId, changeId, false);

    private async Task<ContentChange> SetChangeArchivedAsync(int bookId, int changeId, bool archived)
    {
        var change = (await Repo.GetStoryChangesAsync(bookId, includeArchived: true)).FirstOrDefault(c => c.Id == changeId);
        if (change is null || change.IsArchived == archived) throw new InvalidOperationException(Texts.T("content.changeGone"));
        change.IsArchived = archived;
        await Repo.UpdateStoryChangeAsync(change);
        var name = await ChangeSubjectAsync(bookId, change);
        return archived
            ? new ContentChange(Texts.T("content.changeArchived", new { name }), change.Description, "", StoryChangeId: change.Id)
            : new ContentChange(Texts.T("content.changeRestored", new { name }), "", change.Description, StoryChangeId: change.Id);
    }

    private async Task<string> ChangeSubjectAsync(int bookId, StoryChange change) =>
        change.CharacterCardId is int c
            ? (await Repo.GetAllCharacterCardsAsync(bookId)).FirstOrDefault(x => x.Id == c)?.Name ?? "?"
            : (await Repo.GetLocationsAsync(bookId, includeArchived: true)).FirstOrDefault(x => x.Id == change.LocationCardId)?.Name ?? "?";

    // ── Notes ───────────────────────────────────────────────────────────────────

    /// <summary>Saves a lasting decision as a clarification, so every later prompt carries it.</summary>
    public async Task<ContentChange> AddNoteAsync(int bookId, string text, NoteScope? scope = null)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException(Texts.T("content.noteEmpty"));
        var clarification = new Clarification
        {
            BookId = bookId,
            Source = ClarificationSource.ChatNote,
            Question = Prompts.Current.BookChatNoteQuestion,
            Answer = text.Trim(),
        };
        scope?.ApplyTo(clarification);
        var note = await Repo.AddClarificationAsync(clarification, AgentCreatedBy.BookChat);
        await Notifier.NotifyMessagesUpdatedAsync(bookId);   // the UI re-reads clarifications on this event
        return new ContentChange(Texts.T("content.noteAdded"), "", note.Answer, ClarificationId: note.Id);
    }

    /// <summary>
    /// Rewrites a clarification's answer (a note, or the author's answer to a planner question) — a new version of it —
    /// and/or its kind and chapter range; also the undo of that, with the text and scope it had. A null
    /// <paramref name="text"/> keeps the answer.
    /// </summary>
    public async Task<ContentChange> UpdateNoteAsync(int bookId, int clarificationId, string? text, NoteScope? scope = null)
    {
        if (text is not null && string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException(Texts.T("content.noteEmpty"));
        var note = await LoadActiveNoteAsync(bookId, clarificationId);
        var before = note.Answer;
        if (text is not null) note.Answer = text.Trim();
        scope?.ApplyTo(note);
        await Repo.UpdateClarificationAsync(note, AgentCreatedBy.BookChat);
        await Notifier.NotifyMessagesUpdatedAsync(bookId);
        return new ContentChange(Texts.T("content.noteUpdated"), before, note.Answer, ClarificationId: note.Id);
    }

    /// <summary>The kind and chapter range a note has now — what an update_note's undo puts back.</summary>
    public async Task<NoteScope> NoteScopeAsync(int bookId, int clarificationId) =>
        NoteScope.Of(await LoadActiveNoteAsync(bookId, clarificationId));

    public async Task<ContentChange> ArchiveNoteAsync(int bookId, int clarificationId)
    {
        var note = await LoadActiveNoteAsync(bookId, clarificationId);
        note.IsArchived = true;
        await Repo.UpdateClarificationAsync(note, AgentCreatedBy.BookChat);
        await Notifier.NotifyMessagesUpdatedAsync(bookId);
        return new ContentChange(Texts.T("content.noteArchived"), note.Answer, "", ClarificationId: note.Id);
    }

    /// <summary>Brings an archived note back (the undo of archive_note).</summary>
    public async Task<ContentChange> RestoreNoteAsync(int bookId, int clarificationId)
    {
        var note = await Repo.GetClarificationAsync(bookId, clarificationId)
            ?? throw new InvalidOperationException(Texts.T("content.noteGone"));
        note.IsArchived = false;
        await Repo.UpdateClarificationAsync(note, AgentCreatedBy.BookChat);
        await Notifier.NotifyMessagesUpdatedAsync(bookId);
        return new ContentChange(Texts.T("content.noteRestored"), "", note.Answer, ClarificationId: note.Id);
    }

    private async Task<Clarification> LoadActiveNoteAsync(int bookId, int clarificationId) =>
        await Repo.GetClarificationAsync(bookId, clarificationId) is { IsArchived: false } note
            ? note
            : throw new InvalidOperationException(Texts.T("content.noteGoneOrArchived"));

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private async Task<Book> LoadBookAsync(int bookId) =>
        await Repo.GetByIdAsync(bookId) ?? throw new InvalidOperationException($"Book {bookId} not found.");

    private async Task<Chapter> LoadActiveChapterAsync(int bookId, int chapterId) =>
        EnsureNotArchived(await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));

    /// <summary>
    /// Content added in the chat marks its planning phase complete, so switching the book to Autonomous never
    /// regenerates (and overwrites) it.
    /// </summary>
    private async Task MarkPhaseCompleteAsync(int bookId, Action<Book> mark)
    {
        var book = await LoadBookAsync(bookId);
        mark(book);
        await Repo.UpdateAsync(book);
    }

    internal static string ToJson<T>(T value) => JsonSerializer.Serialize(value);
}

/// <summary>
/// A note's kind and chapter range as a book-chat proposal carries them, in its payload's changes: "kind", and
/// "fromChapterId" / "toChapterId" (chapter ids; "" = open on that side). A key that is missing leaves that part as it is.
/// </summary>
public sealed record NoteScope(ClarificationKind? Kind, bool HasRange, int? FromChapterId, int? ToChapterId)
{
    public const string KindKey = "kind";
    public const string FromKey = "fromChapterId";
    public const string ToKey = "toChapterId";
    /// <summary>Prefix of the keys an applied update_note keeps the scope it replaced under, for its undo.</summary>
    public const string UndoPrefix = "undo.";

    public bool IsEmpty => Kind is null && !HasRange;

    public static NoteScope Of(Clarification c) => new(c.Kind, true, c.FromChapterId, c.ToChapterId);

    /// <summary>The scope in <paramref name="changes"/> (keys with <paramref name="prefix"/>); null when there is none.</summary>
    public static NoteScope? From(IReadOnlyDictionary<string, string> changes, string prefix = "")
    {
        ClarificationKind? kind = changes.TryGetValue(prefix + KindKey, out var k) && Enum.TryParse<ClarificationKind>(k, true, out var parsed)
            ? parsed : null;
        var hasRange = changes.ContainsKey(prefix + FromKey) || changes.ContainsKey(prefix + ToKey);
        int? Id(string key) => changes.TryGetValue(prefix + key, out var v) && int.TryParse(v, out var id) ? id : null;
        var scope = new NoteScope(kind, hasRange, Id(FromKey), Id(ToKey));
        return scope.IsEmpty ? null : scope;
    }

    public Dictionary<string, string> ToChanges(string prefix = "")
    {
        var changes = new Dictionary<string, string>();
        if (Kind is { } kind) changes[prefix + KindKey] = kind.ToString();
        if (HasRange)
        {
            changes[prefix + FromKey] = FromChapterId?.ToString() ?? "";
            changes[prefix + ToKey] = ToChapterId?.ToString() ?? "";
        }
        return changes;
    }

    public void ApplyTo(Clarification c)
    {
        if (Kind is { } kind) c.Kind = kind;
        if (!HasRange) return;
        c.FromChapterId = FromChapterId;
        c.ToChapterId = ToChapterId;
    }
}
