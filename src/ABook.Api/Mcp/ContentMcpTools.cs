using ABook.Core.Interfaces;
using ABook.Core.Models;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json;

namespace ABook.Api.Mcp;

public record ChapterPatchInput(string? Old, string? Replacement);

/// <summary>MCP tools for managing book content: clarifications, story bible, characters, plot threads, and chapters.</summary>
public class ContentMcpTools : McpToolBase
{
    private readonly IBookRepository _repo;
    private readonly ABook.Api.Services.ClarificationService _clarifications;
    private readonly ABook.Api.Telegram.TelegramEventSink _telegram;
    private readonly ABook.Agents.BookContentService _content;
    private readonly IChapterIndexQueue _indexQueue;
    private readonly IVectorStoreService _vectorStore;

    public ContentMcpTools(IBookRepository repo, ABook.Api.Services.ClarificationService clarifications, IHttpContextAccessor http,
        ABook.Api.Telegram.TelegramEventSink telegram, ABook.Agents.BookContentService content,
        IChapterIndexQueue indexQueue, IVectorStoreService vectorStore)
        : base(http)
    {
        _repo = repo;
        _clarifications = clarifications;
        _telegram = telegram;
        _content = content;
        _indexQueue = indexQueue;
        _vectorStore = vectorStore;
    }



    // ── Clarifications ────────────────────────────────────────────────────────

    [McpServerTool(Name = "list_clarifications", ReadOnly = true)]
    [Description("List a book's clarifications: the planner's clarifying questions with the author's answers, and notes added after planning phases. Open ones (isOpen: true) still await an answer — a planning run waits for them; answer with update_clarification. Answered clarifications reach the prompts by kind (Memo: with the premise; Rule: a rule the writer must never break and the checker flags; State: how things stand, next to the chapter outline; Style: how to write) and only for the chapters in their range (fromChapterId–toChapterId; both null = the whole book); archived ones are ignored.")]
    public async Task<string> ListClarifications(
        [Description("The book ID.")] int bookId,
        [Description("Include archived clarifications.")] bool includeArchived = false)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var items = await _repo.GetClarificationsAsync(bookId, includeArchived);
        return JsonSerializer.Serialize(items.Select(c => new
        {
            c.Id, c.Question, c.Answer, c.IsOpen, c.IsArchived, Kind = c.Kind.ToString(),
            c.FromChapterId, c.FromChapterNumber, c.ToChapterId, c.ToChapterNumber, c.CreatedAt,
        }), JsonOptions);
    }

    [McpServerTool(Name = "add_clarification")]
    [Description("Add a clarification (a question and the author's answer) to a book. Its kind decides where it reaches the prompts (see list_clarifications); a chapter range limits it to those chapters.")]
    public async Task<string> AddClarification(
        [Description("The book ID.")] int bookId,
        [Description("The question being settled.")] string question,
        [Description("The author's answer.")] string answer,
        [Description("Memo (default), Rule, State, Style or Voice (the answer is a sample the prose of its chapters should sound like).")] string? kind = null,
        [Description("Chapter ID of the first chapter it applies to; omit for the start of the book.")] int? fromChapterId = null,
        [Description("Chapter ID of the last chapter it applies to; omit for the end of the book.")] int? toChapterId = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer))
            throw new McpException("Both the question and the answer are required.");
        var c = new Clarification { BookId = bookId, Question = question.Trim(), Answer = answer.Trim() };
        await ApplyScopeAsync(bookId, c, kind, fromChapterId ?? 0, toChapterId ?? 0);
        c = await _repo.AddClarificationAsync(c);
        return JsonSerializer.Serialize(new { c.Id, c.Question, c.Answer, c.IsArchived, Kind = c.Kind.ToString(), c.FromChapterId, c.ToChapterId }, JsonOptions);
    }

    /// <summary>Sets the kind (when given) and the range bounds (null = keep, 0 = open, else an active chapter of the book).</summary>
    private async Task ApplyScopeAsync(int bookId, Clarification c, string? kind, int? fromChapterId, int? toChapterId)
    {
        if (kind is not null)
            c.Kind = Enum.TryParse<ClarificationKind>(kind, true, out var k) && !int.TryParse(kind, out _)
                ? k : throw new McpException("kind must be Memo, Rule, State, Style or Voice.");
        if (fromChapterId is null && toChapterId is null) return;
        var chapters = (await _repo.GetChaptersAsync(bookId)).ToList();
        int? Bound(int? requested, int? current) => requested switch
        {
            null => current,
            0 => null,
            int id when chapters.Any(ch => ch.Id == id) => id,
            int id => throw new McpException($"Chapter {id} is not an active chapter of book {bookId}."),
        };
        var from = Bound(fromChapterId, c.FromChapterId);
        var to = Bound(toChapterId, c.ToChapterId);
        if (from is int f && to is int t && chapters.First(ch => ch.Id == f).SortOrder > chapters.First(ch => ch.Id == t).SortOrder) (from, to) = (to, from);
        c.FromChapterId = from;
        c.ToChapterId = to;
    }

    [McpServerTool(Name = "update_clarification")]
    [Description("Answer, edit, archive or restore a clarification. Provide only the fields you want to change. Set 'answer' to answer an open planner question; archiving an open one skips it. Answering or archiving the last open question completes the clarification round and resumes a planning run waiting for it. Archived clarifications are no longer sent with the premise.")]
    public async Task<string> UpdateClarification(
        [Description("The book ID.")] int bookId,
        [Description("The clarification ID.")] int clarificationId,
        [Description("New question text.")] string? question = null,
        [Description("New answer text.")] string? answer = null,
        [Description("true to archive, false to restore.")] bool? archived = null,
        [Description("New kind: Memo, Rule, State, Style or Voice.")] string? kind = null,
        [Description("Chapter ID of the first chapter it applies to; 0 = from the start of the book; omit to keep.")] int? fromChapterId = null,
        [Description("Chapter ID of the last chapter it applies to; 0 = to the end of the book; omit to keep.")] int? toChapterId = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var c = await _repo.GetClarificationAsync(bookId, clarificationId)
            ?? throw new McpException($"Clarification {clarificationId} not found in book {bookId}.");
        await ApplyScopeAsync(bookId, c, kind, fromChapterId, toChapterId);
        if (question is not null && string.IsNullOrWhiteSpace(question)) throw new McpException("The question cannot be empty.");
        if (answer is not null && string.IsNullOrWhiteSpace(answer)) throw new McpException("The answer cannot be empty.");
        c = await _clarifications.UpdateAsync(c, question, answer, archived);
        return JsonSerializer.Serialize(new { c.Id, c.Question, c.Answer, c.IsArchived, c.IsOpen, Kind = c.Kind.ToString(), c.FromChapterId, c.ToChapterId }, JsonOptions);
    }

    // ── Story Bible ───────────────────────────────────────────────────────────

    [McpServerTool(Name = "get_story_bible", ReadOnly = true)]
    [Description("Get the story bible for a book. The story bible contains world-building information: setting, time period, themes, tone, world rules, and notes.")]
    public async Task<string> GetStoryBible(
        [Description("The book ID.")] int bookId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var bible = await _repo.GetStoryBibleAsync(bookId);
        if (bible is null)
            return JsonSerializer.Serialize(new { exists = false }, JsonOptions);
        return JsonSerializer.Serialize(new
        {
            bible.Id, bible.BookId,
            bible.SettingDescription, bible.TimePeriod, bible.Themes,
            bible.ToneAndStyle, bible.WorldRules, bible.Notes,
            bible.CreatedAt, bible.UpdatedAt
        }, JsonOptions);
    }

    [McpServerTool(Name = "update_story_bible")]
    [Description("Create or update the story bible for a book. Provide only the fields you want to set or change.")]
    public async Task<string> UpdateStoryBible(
        [Description("The book ID.")] int bookId,
        [Description("Description of the setting and world.")] string? settingDescription = null,
        [Description("The time period the story takes place in.")] string? timePeriod = null,
        [Description("Core themes of the story.")] string? themes = null,
        [Description("Narrative tone and style (e.g. dark, humorous, literary).")] string? toneAndStyle = null,
        [Description("Rules and constraints of the story's world (e.g. magic system rules).")] string? worldRules = null,
        [Description("Additional notes for the story bible.")] string? notes = null)
    {
        if (ABook.Agents.BookContentService.IsBibleLocked(await GetOwnedBookAsync(bookId, _repo)))
            throw new McpException(new ABook.Agents.StoryBibleLockedException().Message);
        var bible = await _repo.GetStoryBibleAsync(bookId) ?? new StoryBible { BookId = bookId };
        if (settingDescription != null) bible.SettingDescription = settingDescription;
        if (timePeriod != null) bible.TimePeriod = timePeriod;
        if (themes != null) bible.Themes = themes;
        if (toneAndStyle != null) bible.ToneAndStyle = toneAndStyle;
        if (worldRules != null) bible.WorldRules = worldRules;
        if (notes != null) bible.Notes = notes;
        var saved = await _repo.UpsertStoryBibleAsync(bible);
        return JsonSerializer.Serialize(new
        {
            saved.Id, saved.BookId, saved.SettingDescription, saved.TimePeriod,
            saved.Themes, saved.ToneAndStyle, saved.WorldRules, saved.Notes
        }, JsonOptions);
    }

    // ── Characters ────────────────────────────────────────────────────────────

    [McpServerTool(Name = "list_characters", ReadOnly = true)]
    [Description("List all character cards for a book. Returns name, role, personality summary, and key goals for each character.")]
    public async Task<string> ListCharacters(
        [Description("The book ID.")] int bookId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var chars = await _repo.GetCharacterCardsAsync(bookId);
        var result = chars.Select(c => new
        {
            c.Id, c.Name,
            Role = c.Role.ToString(),
            c.BirthDate, c.PhysicalDescription, c.Personality, c.Backstory,
            c.GoalMotivation, c.Arc, c.FirstAppearanceChapterNumber, c.Notes
        });
        return JsonSerializer.Serialize(result, JsonOptions);
    }

    [McpServerTool(Name = "create_character")]
    [Description("Add a new character card to a book.")]
    public async Task<string> CreateCharacter(
        [Description("The book ID.")] int bookId,
        [Description("Character's full name.")] string name,
        [Description("Character role: Protagonist, Antagonist, Supporting, or Minor.")] string role,
        [Description("Physical description of the character.")] string? physicalDescription = null,
        [Description("Personality traits.")] string? personality = null,
        [Description("Character backstory.")] string? backstory = null,
        [Description("Birth date in the story: YYYY, YYYY-MM or YYYY-MM-DD. Ages are worked out from it for chapters with a story date.")] string? birthDate = null,
        [Description("Character's primary goal and motivation.")] string? goalMotivation = null,
        [Description("Character arc — how they change through the story.")] string? arc = null,
        [Description("Chapter number where the character first appears.")] int? firstAppearanceChapterNumber = null,
        [Description("Additional notes.")] string? notes = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (!Enum.TryParse<CharacterRole>(role, ignoreCase: true, out var roleEnum))
            throw new McpException($"Invalid role '{role}'. Valid values: Protagonist, Antagonist, Supporting, Minor.");
        var card = await _repo.AddCharacterCardAsync(new CharacterCard
        {
            BookId = bookId, Name = name, Role = roleEnum,
            PhysicalDescription = physicalDescription ?? string.Empty,
            Personality = personality ?? string.Empty,
            Backstory = backstory ?? string.Empty,
            BirthDate = birthDate?.Trim() ?? string.Empty,
            GoalMotivation = goalMotivation ?? string.Empty,
            Arc = arc ?? string.Empty,
            FirstAppearanceChapterNumber = firstAppearanceChapterNumber,
            Notes = notes ?? string.Empty
        });
        return JsonSerializer.Serialize(new { card.Id, card.Name, Role = card.Role.ToString() }, JsonOptions);
    }

    [McpServerTool(Name = "update_character")]
    [Description("Update an existing character card. Provide only the fields you want to change.")]
    public async Task<string> UpdateCharacter(
        [Description("The book ID.")] int bookId,
        [Description("The character card ID.")] int characterId,
        [Description("New name (leave null to keep existing).")] string? name = null,
        [Description("New role (leave null to keep existing): Protagonist, Antagonist, Supporting, Minor.")] string? role = null,
        [Description("New physical description.")] string? physicalDescription = null,
        [Description("New personality description.")] string? personality = null,
        [Description("New backstory.")] string? backstory = null,
        [Description("New birth date in the story: YYYY, YYYY-MM or YYYY-MM-DD.")] string? birthDate = null,
        [Description("New goal and motivation.")] string? goalMotivation = null,
        [Description("New character arc.")] string? arc = null,
        [Description("New notes.")] string? notes = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var card = await _repo.GetCharacterCardAsync(bookId, characterId)
            ?? throw new McpException($"Character {characterId} not found in book {bookId}.");
        if (card.IsArchived)
            throw new McpException($"Character {characterId} is archived and cannot be modified. Restore it first.");
        if (name != null) card.Name = name;
        if (role != null)
        {
            if (!Enum.TryParse<CharacterRole>(role, ignoreCase: true, out var roleEnum))
                throw new McpException($"Invalid role '{role}'. Valid values: Protagonist, Antagonist, Supporting, Minor.");
            card.Role = roleEnum;
        }
        if (physicalDescription != null) card.PhysicalDescription = physicalDescription;
        if (personality != null) card.Personality = personality;
        if (backstory != null) card.Backstory = backstory;
        if (birthDate != null) card.BirthDate = birthDate.Trim();
        if (goalMotivation != null) card.GoalMotivation = goalMotivation;
        if (arc != null) card.Arc = arc;
        if (notes != null) card.Notes = notes;
        await _repo.UpdateCharacterCardAsync(card);
        return JsonSerializer.Serialize(new { card.Id, card.Name, Role = card.Role.ToString() }, JsonOptions);
    }

    [McpServerTool(Name = "delete_character", Destructive = true)]
    [Description("Permanently delete a character card from a book. To take a character out of the story but keep it restorable, use archive_character instead.")]
    public async Task<string> DeleteCharacter(
        [Description("The book ID.")] int bookId,
        [Description("The character card ID to delete.")] int characterId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        await _repo.DeleteCharacterCardAsync(bookId, characterId);
        return JsonSerializer.Serialize(new { deleted = true, characterId }, JsonOptions);
    }

    // ── Plot Threads ──────────────────────────────────────────────────────────

    [McpServerTool(Name = "list_plot_threads", ReadOnly = true)]
    [Description("List all plot threads for a book. Each thread has a name, type, description, and status (Active, Resolved, Dormant).")]
    public async Task<string> ListPlotThreads(
        [Description("The book ID.")] int bookId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var threads = await _repo.GetPlotThreadsAsync(bookId);
        var result = threads.Select(t => new
        {
            t.Id, t.Name,
            Type = t.Type.ToString(),
            Status = t.Status.ToString(),
            t.Description, t.Payoff, t.IntroducedChapterNumber, t.ResolvedChapterNumber, t.LastAdvancedChapterId
        });
        return JsonSerializer.Serialize(result, JsonOptions);
    }

    [McpServerTool(Name = "create_plot_thread")]
    [Description("Add a new plot thread to a book. Types: MainPlot, Subplot, CharacterArc, Mystery, Foreshadowing, WorldBuilding, ThematicThread.")]
    public async Task<string> CreatePlotThread(
        [Description("The book ID.")] int bookId,
        [Description("Name of the plot thread.")] string name,
        [Description("Description of this thread and its significance.")] string description,
        [Description("Thread type: MainPlot, Subplot, CharacterArc, Mystery, Foreshadowing, WorldBuilding, or ThematicThread.")] string type,
        [Description("Chapter number where this thread is introduced (optional).")] int? introducedChapterNumber = null,
        [Description("Chapter number where this thread is resolved (optional).")] int? resolvedChapterNumber = null,
        [Description("Status: Active, Resolved, or Dormant. Defaults to Active.")] string status = "Active",
        [Description("Where the thread is heading — its end state, with no fixed chapter (optional).")] string? payoff = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (!Enum.TryParse<PlotThreadType>(type, ignoreCase: true, out var typeEnum))
            throw new McpException($"Invalid type '{type}'. Valid values: MainPlot, Subplot, CharacterArc, Mystery, Foreshadowing, WorldBuilding, ThematicThread.");
        if (!Enum.TryParse<PlotThreadStatus>(status, ignoreCase: true, out var statusEnum))
            throw new McpException($"Invalid status '{status}'. Valid values: Active, Resolved, Dormant.");
        var thread = await _repo.AddPlotThreadAsync(new PlotThread
        {
            BookId = bookId, Name = name, Description = description,
            Type = typeEnum, Status = statusEnum,
            IntroducedChapterNumber = introducedChapterNumber,
            ResolvedChapterNumber = resolvedChapterNumber,
            Payoff = payoff ?? ""
        });
        return JsonSerializer.Serialize(new { thread.Id, thread.Name, Type = thread.Type.ToString(), Status = thread.Status.ToString() }, JsonOptions);
    }

    [McpServerTool(Name = "update_plot_thread")]
    [Description("Update an existing plot thread. Provide only the fields you want to change.")]
    public async Task<string> UpdatePlotThread(
        [Description("The book ID.")] int bookId,
        [Description("The plot thread ID.")] int threadId,
        [Description("New name (leave null to keep existing).")] string? name = null,
        [Description("New description.")] string? description = null,
        [Description("New type: MainPlot, Subplot, CharacterArc, Mystery, Foreshadowing, WorldBuilding, ThematicThread.")] string? type = null,
        [Description("New status: Active, Resolved, Dormant.")] string? status = null,
        [Description("New introduced chapter number.")] int? introducedChapterNumber = null,
        [Description("New resolved chapter number.")] int? resolvedChapterNumber = null,
        [Description("New payoff: where the thread is heading.")] string? payoff = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var thread = await _repo.GetPlotThreadAsync(bookId, threadId)
            ?? throw new McpException($"Plot thread {threadId} not found in book {bookId}.");
        if (thread.IsArchived)
            throw new McpException($"Plot thread {threadId} is archived and cannot be modified. Restore it first.");
        if (name != null) thread.Name = name;
        if (description != null) thread.Description = description;
        if (payoff != null) thread.Payoff = payoff;
        if (type != null)
        {
            if (!Enum.TryParse<PlotThreadType>(type, ignoreCase: true, out var typeEnum))
                throw new McpException($"Invalid type '{type}'.");
            thread.Type = typeEnum;
        }
        if (status != null)
        {
            if (!Enum.TryParse<PlotThreadStatus>(status, ignoreCase: true, out var statusEnum))
                throw new McpException($"Invalid status '{status}'.");
            thread.Status = statusEnum;
        }
        if (introducedChapterNumber.HasValue) thread.IntroducedChapterNumber = introducedChapterNumber;
        if (resolvedChapterNumber.HasValue) thread.ResolvedChapterNumber = resolvedChapterNumber;
        await _repo.UpdatePlotThreadAsync(thread);
        return JsonSerializer.Serialize(new { thread.Id, thread.Name, Type = thread.Type.ToString(), Status = thread.Status.ToString() }, JsonOptions);
    }

    [McpServerTool(Name = "delete_plot_thread", Destructive = true)]
    [Description("Permanently delete a plot thread from a book. To drop a thread but keep it restorable, use archive_plot_thread instead.")]
    public async Task<string> DeletePlotThread(
        [Description("The book ID.")] int bookId,
        [Description("The plot thread ID to delete.")] int threadId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        await _repo.DeletePlotThreadAsync(bookId, threadId);
        return JsonSerializer.Serialize(new { deleted = true, threadId }, JsonOptions);
    }

    // ── Locations ─────────────────────────────────────────────────────────────

    [McpServerTool(Name = "list_locations", ReadOnly = true)]
    [Description("List the book's locations: places with a description, their own rules (what is always true there) and notes.")]
    public async Task<string> ListLocations(
        [Description("The book ID.")] int bookId,
        [Description("Include archived locations.")] bool includeArchived = false)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var locations = await _repo.GetLocationsAsync(bookId, includeArchived);
        return JsonSerializer.Serialize(locations.Select(l => new { l.Id, l.Name, l.Description, l.Rules, l.Notes, l.IsArchived }), JsonOptions);
    }

    [McpServerTool(Name = "upsert_location")]
    [Description("Add a location, or update the active location with this name. Provide only the fields you want to change.")]
    public async Task<string> UpsertLocation(
        [Description("The book ID.")] int bookId,
        [Description("The location's name (matched case-insensitively).")] string name,
        [Description("What the place is and looks like.")] string? description = null,
        [Description("Rules that always hold there (laws, customs, physics, dangers).")] string? rules = null,
        [Description("Other notes.")] string? notes = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (string.IsNullOrWhiteSpace(name)) throw new McpException("A location needs a name.");
        var location = (await _repo.GetLocationsAsync(bookId))
            .FirstOrDefault(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (location is null)
        {
            location = await _repo.AddLocationAsync(new LocationCard
            {
                BookId = bookId, Name = name.Trim(),
                Description = description?.Trim() ?? "", Rules = rules?.Trim() ?? "", Notes = notes?.Trim() ?? "",
            });
        }
        else
        {
            if (description != null) location.Description = description.Trim();
            if (rules != null) location.Rules = rules.Trim();
            if (notes != null) location.Notes = notes.Trim();
            await _repo.UpdateLocationAsync(location);
        }
        return JsonSerializer.Serialize(new { location.Id, location.Name }, JsonOptions);
    }

    [McpServerTool(Name = "archive_location")]
    [Description("Archive a location (it stays restorable from the web UI).")]
    public async Task<string> ArchiveLocation(
        [Description("The book ID.")] int bookId,
        [Description("The location ID.")] int locationId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var location = (await _repo.GetLocationsAsync(bookId)).FirstOrDefault(l => l.Id == locationId)
            ?? throw new McpException($"Location {locationId} not found in book {bookId}.");
        location.IsArchived = true;
        await _repo.UpdateLocationAsync(location);
        return JsonSerializer.Serialize(new { archived = true, locationId }, JsonOptions);
    }

    // ── Changes (characters and locations over the book) ────────────────────

    [McpServerTool(Name = "list_changes", ReadOnly = true)]
    [Description("List how characters and locations change over the book: each change holds from its chapter on and overrides the card from there. Numbered T1, T2 … in book order.")]
    public async Task<string> ListChanges(
        [Description("The book ID.")] int bookId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var lines = StoryChanges.Lines(await _repo.GetStoryChangesAsync(bookId), await _repo.GetChaptersAsync(bookId),
            await _repo.GetCharacterCardsAsync(bookId), await _repo.GetLocationsAsync(bookId));
        return JsonSerializer.Serialize(lines.Select(l => new
        {
            l.Id, Number = $"T{l.Number}", l.Subject, Kind = l.IsLocation ? "location" : "character", FromChapter = l.FromChapterNumber, l.Description,
        }), JsonOptions);
    }

    [McpServerTool(Name = "add_change")]
    [Description("Record a lasting change to a character or a location from a chapter on (an injury, a new loyalty, a ruined building) — instead of rewriting the card, which tells how it starts.")]
    public async Task<string> AddChange(
        [Description("The book ID.")] int bookId,
        [Description("The character's or location's name.")] string name,
        [Description("The chapter number where the change happens.")] int chapterNumber,
        [Description("What is true of it from that chapter on.")] string description)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var chapter = (await _repo.GetChaptersAsync(bookId)).FirstOrDefault(c => c.Number == chapterNumber)
            ?? throw new McpException($"Chapter {chapterNumber} not found in book {bookId}.");
        var isCharacter = (await _repo.GetCharacterCardsAsync(bookId)).Any(c => c.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        var isLocation = !isCharacter && (await _repo.GetLocationsAsync(bookId)).Any(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!isCharacter && !isLocation) throw new McpException($"There is no character or location called '{name}'.");
        try
        {
            var change = await _content.AddStoryChangeAsync(bookId, isLocation, name.Trim(), chapter.Id, description);
            return JsonSerializer.Serialize(new { id = change.StoryChangeId, change.Note }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "archive_change")]
    [Description("Archive a change that no longer holds (by its id from list_changes).")]
    public async Task<string> ArchiveChange(
        [Description("The book ID.")] int bookId,
        [Description("The change's id.")] int changeId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        try { return JsonSerializer.Serialize(new { (await _content.ArchiveStoryChangeAsync(bookId, changeId)).Note }, JsonOptions); }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    // ── Chapters ──────────────────────────────────────────────────────────────

    [McpServerTool(Name = "list_chapters", ReadOnly = true)]
    [Description("List all chapters for a book with their number, title, outline, and status. Does not include full chapter content — use get_chapter for that.")]
    public async Task<string> ListChapters(
        [Description("The book ID.")] int bookId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var chapters = await _repo.GetChaptersAsync(bookId);
        var result = chapters.Select(c => new
        {
            c.Id, c.Number, c.SectionId, c.Title, c.Outline,
            Status = c.Status.ToString(),
            c.PovCharacter, c.ForeshadowingNotes, c.PayoffNotes, c.MustInclude, c.InnerLine, c.KeepOut, c.StoryDate
        });
        return JsonSerializer.Serialize(result, JsonOptions);
    }

    [McpServerTool(Name = "get_chapter", ReadOnly = true)]
    [Description("Get the full content and metadata for a specific chapter, including the complete markdown prose.")]
    public async Task<string> GetChapter(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID.")] int chapterId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var chapter = await _repo.GetChapterAsync(bookId, chapterId)
            ?? throw new McpException($"Chapter {chapterId} not found in book {bookId}.");
        if (chapter.IsArchived)
            throw new McpException($"Chapter {chapterId} is archived and cannot be used for writing.");
        return JsonSerializer.Serialize(new
        {
            chapter.Id, chapter.Number, chapter.Title, chapter.Outline, chapter.Content,
            Status = chapter.Status.ToString(),
            chapter.PovCharacter, chapter.ForeshadowingNotes, chapter.PayoffNotes,
            chapter.MustInclude, chapter.InnerLine, chapter.KeepOut, chapter.StoryDate,
            chapter.StateAfter, chapter.InnerAfter, chapter.RelationshipsAfter,
            chapter.CreatedAt, chapter.UpdatedAt
        }, JsonOptions);
    }

    [McpServerTool(Name = "create_chapter")]
    [Description("Add a new chapter to a book: at the end, or right after another chapter (afterChapterId) or at the start (atStart). By default a new chapter gets a section of its own (placed after the anchor's section); sameSection = true puts it in the anchor's section instead, and sectionId puts it in a given section. Chapter numbers follow the order, so the chapters after an inserted one are renumbered.")]
    public async Task<string> CreateChapter(
        [Description("The book ID.")] int bookId,
        [Description("Chapter title.")] string title,
        [Description("Chapter outline — a synopsis of events in this chapter.")] string outline,
        [Description("POV character for this chapter (optional).")] string? povCharacter = null,
        [Description("Foreshadowing notes — what hints are planted in this chapter (optional).")] string? foreshadowingNotes = null,
        [Description("Payoff notes — what earlier foreshadowing is paid off (optional).")] string? payoffNotes = null,
        [Description("Details the text has to contain (moments, lines, facts), one per line. Replaces the list.")] string? mustInclude = null,
        [Description("The POV character's inner line: what they want, fear, tell themselves, decide, and what it costs.")] string? innerLine = null,
        [Description("What must not appear in it or be known yet.")] string? keepOut = null,
        [Description("When it begins in the story: YYYY, YYYY-MM or YYYY-MM-DD.")] string? storyDate = null,
        [Description("Insert right after this chapter ID (optional; default: at the end).")] int? afterChapterId = null,
        [Description("Insert as the first chapter (optional).")] bool atStart = false,
        [Description("Join the section of afterChapterId instead of starting a new section (optional).")] bool sameSection = false,
        [Description("Put the chapter in this section ID — at its end, or after afterChapterId of it (optional).")] int? sectionId = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (sectionId is int sid && await _repo.GetSectionAsync(bookId, sid) is null)
            throw new McpException($"Section {sid} not found in book {bookId}.");
        var chapter = new Chapter
        {
            BookId = bookId,
            SectionId = sectionId,
            Title = title,
            Outline = outline,
            PovCharacter = povCharacter ?? string.Empty,
            ForeshadowingNotes = foreshadowingNotes ?? string.Empty,
            PayoffNotes = payoffNotes ?? string.Empty,
            MustInclude = ChapterBrief.Clean(mustInclude),
            InnerLine = innerLine?.Trim() ?? string.Empty,
            KeepOut = keepOut?.Trim() ?? string.Empty,
            StoryDate = storyDate?.Trim() ?? string.Empty,
        };
        if (afterChapterId is int after && await _repo.GetChapterAsync(bookId, after) is null)
            throw new McpException($"Chapter {after} not found in book {bookId}.");
        try
        {
            chapter = atStart || afterChapterId is not null
                ? await _repo.InsertChapterAsync(chapter, atStart ? null : afterChapterId, sameSection)
                : await _repo.AddChapterAsync(chapter);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
        return JsonSerializer.Serialize(new { chapter.Id, chapter.Number, chapter.SectionId, chapter.Title }, JsonOptions);
    }

    // ── Sections ──────────────────────────────────────────────────────────────

    [McpServerTool(Name = "list_sections", ReadOnly = true)]
    [Description("List a book's sections in order: parts of the plan, each spanning one or more chapters (by default one). Each has the plan fields a chapter has (title, outline, POV, characters, plot threads, foreshadowing, payoff) but no prose, plannedChapters (how many chapters it is planned for — a section planned for more than it has is broken down before it is written), and the IDs of its chapters. A section with one chapter has that chapter's plan; with several, its plan is the overall one and each chapter has its own detailed plan. Plot threads' introduced/resolved numbers and characters' first appearance count sections.")]
    public async Task<string> ListSections(
        [Description("The book ID.")] int bookId,
        [Description("Include archived sections.")] bool includeArchived = false)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var sections = await _repo.GetSectionsAsync(bookId, includeArchived);
        var chapters = (await _repo.GetChaptersAsync(bookId, includeArchived)).ToList();
        return JsonSerializer.Serialize(sections.Select(s => new
        {
            s.Id, s.Number, s.Title, s.Outline, s.PovCharacter,
            CharactersInvolved = ABook.Agents.BookContentRender.Fields(s)["charactersInvolved"],
            PlotThreads = ABook.Agents.BookContentRender.Fields(s)["plotThreads"],
            s.ForeshadowingNotes, s.PayoffNotes, s.MustInclude, s.InnerLine, s.KeepOut, s.StoryDate, s.PlannedChapters, s.IsArchived,
            Chapters = chapters.Where(c => c.SectionId == s.Id).Select(c => new { c.Id, c.Number, c.Title, c.IsArchived }),
        }), JsonOptions);
    }

    [McpServerTool(Name = "update_section")]
    [Description("Update a section's plan and/or how many chapters it is planned for. Provide only the fields to change. For a section with a single chapter this updates that chapter's outline (saved as a chapter version) and the section follows it.")]
    public async Task<string> UpdateSection(
        [Description("The book ID.")] int bookId,
        [Description("The section ID.")] int sectionId,
        [Description("New title.")] string? title = null,
        [Description("New outline.")] string? outline = null,
        [Description("New POV character.")] string? povCharacter = null,
        [Description("Characters involved, comma-separated.")] string? charactersInvolved = null,
        [Description("Plot thread names, comma-separated.")] string? plotThreads = null,
        [Description("New foreshadowing notes.")] string? foreshadowingNotes = null,
        [Description("New payoff notes.")] string? payoffNotes = null,
        [Description("Details the text has to contain (moments, lines, facts), one per line. Replaces the list.")] string? mustInclude = null,
        [Description("The POV character's inner line: what they want, fear, tell themselves, decide, and what it costs.")] string? innerLine = null,
        [Description("What must not appear in it or be known yet.")] string? keepOut = null,
        [Description("When it begins in the story: YYYY, YYYY-MM or YYYY-MM-DD.")] string? storyDate = null,
        [Description("How many chapters the section is planned for: 1 or more (at most 10 is recommended).")] int? plannedChapters = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (plannedChapters is < 1) throw new McpException("plannedChapters must be at least 1.");
        var changes = new Dictionary<string, string>();
        if (title != null) changes["title"] = title;
        if (outline != null) changes["outline"] = outline;
        if (povCharacter != null) changes["povCharacter"] = povCharacter;
        if (charactersInvolved != null) changes["charactersInvolved"] = charactersInvolved;
        if (plotThreads != null) changes["plotThreads"] = plotThreads;
        if (foreshadowingNotes != null) changes["foreshadowingNotes"] = foreshadowingNotes;
        if (payoffNotes != null) changes["payoffNotes"] = payoffNotes;
        if (mustInclude != null) changes[ABook.Agents.BookContentRender.MustIncludeField] = mustInclude;
        if (innerLine != null) changes["innerLine"] = innerLine;
        if (keepOut != null) changes["keepOut"] = keepOut;
        if (storyDate != null) changes["storyDate"] = storyDate;
        if (plannedChapters != null) changes[ABook.Agents.BookContentRender.PlannedChaptersField] = plannedChapters.Value.ToString();
        try { return JsonSerializer.Serialize(new { (await _content.UpdateSectionPlanAsync(bookId, sectionId, changes, "mcp")).Note }, JsonOptions); }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "move_section")]
    [Description("Move a section with all its chapters to right after another section, or to the start. Sections and chapters are renumbered; plot threads' and characters' section numbers move along. Refused while an agent run works on the book.")]
    public async Task<string> MoveSection(
        [Description("The book ID.")] int bookId,
        [Description("The section ID to move.")] int sectionId,
        [Description("Put it right after this section ID (leave null with atStart = true to make it the first).")] int? afterSectionId = null,
        [Description("Make it the first section.")] bool atStart = false)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (afterSectionId is null && !atStart) throw new McpException("Give afterSectionId, or atStart = true.");
        try
        {
            _content.EnsureNoActiveRun(bookId);
            return JsonSerializer.Serialize(new { (await _content.MoveSectionAsync(bookId, sectionId, atStart ? null : afterSectionId)).Note }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "move_chapter_to_section")]
    [Description("Move a chapter into another section (or to another place in its own), after one of that section's chapters or first. A section left without chapters is removed. Refused while an agent run works on the book.")]
    public async Task<string> MoveChapterToSection(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID to move.")] int chapterId,
        [Description("The target section ID.")] int sectionId,
        [Description("Put it right after this chapter ID of the target section (null = first in it).")] int? afterChapterId = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        try
        {
            _content.EnsureNoActiveRun(bookId);
            return JsonSerializer.Serialize(new { (await _content.MoveChapterToSectionAsync(bookId, chapterId, sectionId, afterChapterId)).Note }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "archive_section")]
    [Description("Archive a section and all its active chapters (they keep their place and come back with it). Refused while an agent run works on the book.")]
    public async Task<string> ArchiveSection(
        [Description("The book ID.")] int bookId,
        [Description("The section ID.")] int sectionId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        try
        {
            _content.EnsureNoActiveRun(bookId);
            return JsonSerializer.Serialize(new { (await _content.ArchiveSectionAsync(bookId, sectionId)).Note }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "restore_section")]
    [Description("Bring back an archived section with the chapters archived along with it, in its place.")]
    public async Task<string> RestoreSection(
        [Description("The book ID.")] int bookId,
        [Description("The section ID.")] int sectionId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        try
        {
            _content.EnsureNoActiveRun(bookId);
            return JsonSerializer.Serialize(new { (await _content.RestoreSectionAsync(bookId, sectionId)).Note }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "move_chapter")]
    [Description("Move a chapter (archived ones too) to right after another chapter, or to the start. Chapter numbers follow the order, so the book is renumbered; plot threads' and characters' chapter numbers move along. Refused while an agent run works on the book.")]
    public async Task<string> MoveChapter(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID to move.")] int chapterId,
        [Description("Put it right after this chapter ID (leave null with atStart = true to make it the first chapter).")] int? afterChapterId = null,
        [Description("Make it the first chapter.")] bool atStart = false)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (afterChapterId is null && !atStart) throw new McpException("Give afterChapterId, or atStart = true.");
        try
        {
            _content.EnsureNoActiveRun(bookId);
            var change = await _content.MoveChapterAsync(bookId, chapterId, atStart ? null : afterChapterId);
            var chapters = await _repo.GetChaptersAsync(bookId);
            return JsonSerializer.Serialize(new { change.Note, Chapters = chapters.Select(c => new { c.Id, c.Number, c.Title }) }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "split_chapter")]
    [Description("Split a chapter in two by its outline, e.g. when it needs more detail than one chapter holds. The chapter keeps its title and gets firstOutline; a new chapter right after it gets secondTitle and secondOutline (and the same POV, characters and plot threads). Both go back to Outlined so they can be written again with write_chapter — the old prose stays in the first chapter's version history. Refused while an agent run works on the book.")]
    public async Task<string> SplitChapter(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID to split.")] int chapterId,
        [Description("Outline of the first part (stays in this chapter).")] string firstOutline,
        [Description("Title of the new second chapter.")] string secondTitle,
        [Description("Outline of the new second chapter.")] string secondOutline)
    {
        await GetOwnedBookAsync(bookId, _repo);
        if (await _repo.GetChapterAsync(bookId, chapterId) is null)
            throw new McpException($"Chapter {chapterId} not found in book {bookId}.");
        try
        {
            _content.EnsureNoActiveRun(bookId);
            var (first, second) = await _content.SplitChapterAsync(bookId, chapterId, firstOutline, secondTitle, secondOutline);
            return JsonSerializer.Serialize(new
            {
                First = new { first.Id, first.Number, first.Title },
                Second = new { second.Id, second.Number, second.Title },
            }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "patch_chapter")]
    [Description("Apply exact-match find-and-replace edits to a chapter's prose. Every old string must match exactly once; if any edit fails, no edit is saved. The result is saved as a normal chapter version.")]
    public async Task<string> PatchChapter(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID.")] int chapterId,
        [Description("Exact replacements: each item has old and replacement strings.")] List<ChapterPatchInput?> patches)
    {
        await GetOwnedBookAsync(bookId, _repo);
        try
        {
            var result = await _content.PatchChapterAsync(bookId, chapterId,
                patches.Select(p => new ABook.Agents.ChapterTextPatch(p?.Old, p?.Replacement)).ToList(),
                "mcp");
            if (result.VersionId is int versionId) _indexQueue.QueueIndex(bookId, chapterId, versionId);
            _telegram.Post(new ABook.Api.Telegram.TgChapterEvent(bookId, chapterId));
            return JsonSerializer.Serialize(new
            {
                result.Chapter.Id,
                result.Chapter.Number,
                result.Applied,
            }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "merge_chapters")]
    [Description("Merge one chapter into the adjacent chapter after it: append the second chapter's prose, outline, brief and summary to the first's, and archive the second chapter. The two chapters must be adjacent.")]
    public async Task<string> MergeChapters(
        [Description("The book ID.")] int bookId,
        [Description("The first chapter ID to keep.")] int firstChapterId,
        [Description("The adjacent second chapter ID to append and archive.")] int secondChapterId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        try
        {
            var (first, second, versionId) = await _content.MergeChapterAsync(bookId, firstChapterId, secondChapterId);
            if (versionId is int id) _indexQueue.QueueIndex(bookId, first.Id, id);
            _telegram.Post(new ABook.Api.Telegram.TgChapterEvent(bookId, first.Id));
            _telegram.Post(new ABook.Api.Telegram.TgChapterEvent(bookId, second.Id));
            return JsonSerializer.Serialize(new
            {
                First = new { first.Id, first.Number, first.Title },
                Second = new { second.Id, second.Number, second.Title, second.IsArchived },
            }, JsonOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "update_chapter")]
    [Description("Update a chapter's metadata or content. Provide only fields you want to change. You can set the full chapter content (markdown prose) here if writing manually.")]
    public async Task<string> UpdateChapter(
        [Description("The book ID.")] int bookId,
        [Description("The chapter ID.")] int chapterId,
        [Description("New title (leave null to keep existing).")] string? title = null,
        [Description("New outline (leave null to keep existing).")] string? outline = null,
        [Description("New full chapter content in markdown (leave null to keep existing).")] string? content = null,
        [Description("New POV character (leave null to keep existing).")] string? povCharacter = null,
        [Description("New foreshadowing notes.")] string? foreshadowingNotes = null,
        [Description("New payoff notes.")] string? payoffNotes = null,
        [Description("Details the text has to contain (moments, lines, facts), one per line. Replaces the list.")] string? mustInclude = null,
        [Description("The POV character's inner line: what they want, fear, tell themselves, decide, and what it costs.")] string? innerLine = null,
        [Description("What must not appear in it or be known yet.")] string? keepOut = null,
        [Description("When it begins in the story: YYYY, YYYY-MM or YYYY-MM-DD.")] string? storyDate = null,
        [Description("New status: Outlined, Writing, Review, Editing, Done.")] string? status = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var chapter = await _repo.GetChapterAsync(bookId, chapterId)
            ?? throw new McpException($"Chapter {chapterId} not found in book {bookId}.");
        if (chapter.IsArchived)
            throw new McpException($"Chapter {chapterId} is archived and cannot be modified. Restore it first.");
        var newStatus = chapter.Status;
        if (status != null && (!Enum.TryParse(status, ignoreCase: true, out newStatus) || !Enum.IsDefined(newStatus)))
            throw new McpException($"Invalid status '{status}'. Valid values: Outlined, Writing, Review, Editing, Done.");
        // A version, like every other edit: the old text stays in the history, and the new one is embedded and (before
        // the next chapter is written) summarized.
        var before = chapter.Content;
        var saved = await _repo.AddChapterVersionAsync(new ChapterVersion
        {
            ChapterId = chapterId, BookId = bookId,
            Title = title ?? chapter.Title,
            Outline = outline ?? chapter.Outline,
            Content = content ?? chapter.Content,
            Status = newStatus,
            PovCharacter = povCharacter ?? chapter.PovCharacter,
            CharactersInvolvedJson = chapter.CharactersInvolvedJson,
            PlotThreadsJson = chapter.PlotThreadsJson,
            ForeshadowingNotes = foreshadowingNotes ?? chapter.ForeshadowingNotes,
            PayoffNotes = payoffNotes ?? chapter.PayoffNotes,
            MustInclude = mustInclude is null ? chapter.MustInclude : ChapterBrief.Clean(mustInclude),
            InnerLine = innerLine?.Trim() ?? chapter.InnerLine,
            KeepOut = keepOut?.Trim() ?? chapter.KeepOut,
            StoryDate = storyDate?.Trim() ?? chapter.StoryDate,
            CreatedBy = "mcp",
        });
        if (saved.Content.Length == 0 && before.Length > 0)
            try { await _vectorStore.DeleteChapterChunksAsync(bookId, chapterId); } catch { /* non-fatal */ }
        else if (saved.Content.Length > 0 && !saved.HasEmbeddings)
            _indexQueue.QueueIndex(bookId, chapterId, saved.Id);
        // The Telegram bot sends the chapter's file once the edits settle.
        _telegram.Post(new ABook.Api.Telegram.TgChapterEvent(bookId, chapterId));
        return JsonSerializer.Serialize(new { chapter.Id, chapter.Number, chapter.Title, Status = chapter.Status.ToString() }, JsonOptions);
    }
}
