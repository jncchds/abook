using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json;

namespace ABook.Api.Mcp;

/// <summary>MCP tools for managing books, messages, and agent status.</summary>
public class BookMcpTools : McpToolBase
{
    private readonly IBookRepository _repo;
    private readonly AgentRunStateService _runState;
    private readonly ABook.Api.Services.BookExportService _exporter;

    public BookMcpTools(IBookRepository repo, AgentRunStateService runState, ABook.Api.Services.BookExportService exporter, IHttpContextAccessor http)
        : base(http)
    {
        _repo = repo;
        _runState = runState;
        _exporter = exporter;
    }

    // ── Export ────────────────────────────────────────────────────────────────

    [McpServerTool(Name = "export_book", ReadOnly = true)]
    [Description("Download a book as a file — the same files as the web UI's downloads: html (the default), fb2, epub, or metadata (book info and stats, the Story Bible, clarifications, characters, plot threads, the plan of sections and chapters, and the full timeline). With chapterId: one chapter as its own small book (html, fb2 or epub). Archived chapters are never included; sections become part headings when the book's showSectionsInOutput is on. Text formats come back as an embedded text resource, epub as a base64 blob.")]
    public async Task<CallToolResult> ExportBook(
        [Description("The book ID.")] int bookId,
        [Description("html, fb2, epub or metadata.")] string format = "html",
        [Description("Optional chapter ID: export only that chapter (not with metadata).")] int? chapterId = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        format = format.Trim().ToLowerInvariant();
        if (format is not ("html" or "fb2" or "epub" or "metadata"))
            throw new McpException("format must be html, fb2, epub or metadata.");
        if (chapterId is not null && format == "metadata")
            throw new McpException("metadata covers the whole book; omit chapterId.");

        (byte[] Bytes, string ContentType, string Filename) file;
        try
        {
            file = chapterId is int id
                ? await _exporter.ExportChapterAsync(bookId, id, format)
                : await _exporter.ExportAsync(bookId, format);
        }
        catch (KeyNotFoundException ex) { throw new McpException(ex.Message); }

        var uri = $"abook://books/{bookId}/export/{Uri.EscapeDataString(file.Filename)}";
        var mime = file.ContentType.Split(';')[0].Trim();
        ResourceContents resource = format == "epub"
            ? BlobResourceContents.FromBytes(file.Bytes, uri, mime)
            : new TextResourceContents { Uri = uri, MimeType = mime, Text = System.Text.Encoding.UTF8.GetString(file.Bytes) };
        return new CallToolResult
        {
            Content =
            [
                new TextContentBlock { Text = $"{file.Filename} ({file.Bytes.Length:N0} bytes, {mime})" },
                new EmbeddedResourceBlock { Resource = resource },
            ],
        };
    }


    // ── Books ─────────────────────────────────────────────────────────────────

    [McpServerTool(Name = "list_books", ReadOnly = true)]
    [Description("List all books belonging to the current user. Returns a JSON array of books with their id, title, genre, status, planning phase statuses, and chapter count.")]
    public async Task<string> ListBooks()
    {
        var userId = CurrentUserId();
        var books = await _repo.GetAllAsync(userId);
        var result = books.Select(b => new
        {
            b.Id, b.Title, b.Genre, b.Premise,
            Status = b.Status.ToString(),
            ClarificationsStatus = b.ClarificationsStatus.ToString(),
            StoryBibleStatus = b.StoryBibleStatus.ToString(),
            CharactersStatus = b.CharactersStatus.ToString(),
            PlotThreadsStatus = b.PlotThreadsStatus.ToString(),
            ChaptersStatus = b.ChaptersStatus.ToString(),
            b.TargetChapterCount, b.Language, b.Mode, b.CreatedAt
        });
        return JsonSerializer.Serialize(result, JsonOptions);
    }

    [McpServerTool(Name = "get_book", ReadOnly = true)]
    [Description("Get detailed information about a specific book including its premise, genre, language, and planning phase statuses.")]
    public async Task<string> GetBook(
        [Description("The numeric ID of the book.")] int bookId)
    {
        var book = await GetOwnedBookAsync(bookId, _repo);
        return JsonSerializer.Serialize(new
        {
            book.Id, book.Title, book.Genre, book.Premise, book.Language,
            book.TargetChapterCount,
            book.Mode,
            StoryBibleLocked = book.StoryBibleLockedAt is not null,
            Status = book.Status.ToString(),
            ClarificationsStatus = book.ClarificationsStatus.ToString(),
            StoryBibleStatus = book.StoryBibleStatus.ToString(),
            CharactersStatus = book.CharactersStatus.ToString(),
            PlotThreadsStatus = book.PlotThreadsStatus.ToString(),
            ChaptersStatus = book.ChaptersStatus.ToString(),
            book.CreatedAt, book.UpdatedAt
        }, JsonOptions);
    }

    [McpServerTool(Name = "create_book")]
    [Description("Create a new book project. Returns the newly created book with its assigned ID.")]
    public async Task<string> CreateBook(
        [Description("The book title.")] string title,
        [Description("A concise synopsis of the book's premise and plot.")] string premise,
        [Description("The genre (e.g. Fantasy, Thriller, Romance, Sci-Fi).")] string genre,
        [Description("Target number of chapters. Required for Autonomous books; Interactive books are open-ended (0).")] int targetChapterCount = 0,
        [Description("Language for the book text (e.g. English, Spanish). Prompts are in it when abook supports it (English, Ukrainian, Russian, Polish, German — named in any of them), otherwise English. Defaults to English.")] string language = "English",
        [Description("Autonomous (the planning pipeline and workflow) or Interactive (written in the book chat — see send_book_chat_message). Defaults to Autonomous.")] BookMode mode = BookMode.Autonomous)
    {
        if (mode == BookMode.Autonomous && targetChapterCount < 1)
            throw new McpException("An Autonomous book needs a target chapter count.");
        var userId = CurrentUserId();
        var book = await _repo.AddAsync(new Book
        {
            Title = title,
            Premise = premise,
            Genre = genre,
            TargetChapterCount = Math.Max(0, targetChapterCount),
            Language = ABook.Core.Localization.SupportedLanguages.NormalizeBookLanguage(language),
            Mode = mode,
            UserId = userId
        });
        return JsonSerializer.Serialize(new { book.Id, book.Title, book.Genre, book.Premise, book.Language, book.TargetChapterCount, book.Mode,
            next = mode == BookMode.Interactive ? "Review the premise and LLM settings, then call start_book_chat for the LLM's opening reply (a Story Bible proposal)." : null }, JsonOptions);
    }

    [McpServerTool(Name = "update_book")]
    [Description("Update book metadata such as title, premise, genre, or target chapter count. Only provide fields you want to change.")]
    public async Task<string> UpdateBook(
        [Description("The numeric ID of the book to update.")] int bookId,
        [Description("New title (leave null to keep existing).")] string? title = null,
        [Description("New premise text (leave null to keep existing).")] string? premise = null,
        [Description("New genre (leave null to keep existing).")] string? genre = null,
        [Description("New target chapter count (leave null to keep existing).")] int? targetChapterCount = null,
        [Description("New language (leave null to keep existing).")] string? language = null,
        [Description("Plan illustrations (image prompts and positions) for each chapter the workflow finishes, and the cover at the end (leave null to keep existing).")] bool? illustrationsEnabled = null,
        [Description("Autonomous or Interactive (leave null to keep existing). Autonomous needs a target chapter count.")] BookMode? mode = null,
        [Description("Show each section as a part heading (\"I. Title\") in exports and the reader (leave null to keep existing).")] bool? showSectionsInOutput = null,
        [Description("Interactive books: let the book chat answer in two steps — first asking for the parts of the book it needs in full (chapter text, chapter plans, character cards, plot threads), then answering with them (leave null to keep existing).")] bool? chatPartRequestsEnabled = null,
        [Description("Autonomous books: review the whole plan with one extra LLM call before the first chapter is written, and fix outlines where possible (on by default; leave null to keep existing).")] bool? planReviewEnabled = null)
    {
        var book = await GetOwnedBookAsync(bookId, _repo);
        if (premise != null && premise.Trim() != book.Premise.Trim() && ABook.Agents.BookContentService.IsBibleLocked(book))
            throw new McpException(new ABook.Agents.StoryBibleLockedException().Message);
        if (mode == BookMode.Autonomous && (targetChapterCount ?? book.TargetChapterCount) < 1)
            throw new McpException("An Autonomous book needs a target chapter count.");
        if (mode.HasValue) book.Mode = mode.Value;
        if (illustrationsEnabled.HasValue) book.IllustrationsEnabled = illustrationsEnabled.Value;
        if (showSectionsInOutput.HasValue) book.ShowSectionsInOutput = showSectionsInOutput.Value;
        if (chatPartRequestsEnabled.HasValue) book.ChatPartRequestsEnabled = chatPartRequestsEnabled.Value;
        if (planReviewEnabled.HasValue) book.PlanReviewEnabled = planReviewEnabled.Value;
        if (title != null) book.Title = title;
        if (premise != null) book.Premise = premise;
        if (genre != null) book.Genre = genre;
        if (targetChapterCount.HasValue) book.TargetChapterCount = targetChapterCount.Value;
        if (language != null) book.Language = ABook.Core.Localization.SupportedLanguages.NormalizeBookLanguage(language);
        book.UpdatedAt = DateTime.UtcNow;
        await _repo.UpdateAsync(book);
        return JsonSerializer.Serialize(new { book.Id, book.Title, book.Genre, book.Premise, book.Language, book.TargetChapterCount, book.IllustrationsEnabled, book.ShowSectionsInOutput, book.ChatPartRequestsEnabled, book.PlanReviewEnabled, book.Mode }, JsonOptions);
    }

    [McpServerTool(Name = "delete_book", Destructive = true)]
    [Description("Permanently delete a book and all its chapters, characters, and story data. This cannot be undone.")]
    public async Task<string> DeleteBook(
        [Description("The numeric ID of the book to delete.")] int bookId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        await _repo.DeleteAsync(bookId);
        return JsonSerializer.Serialize(new { deleted = true, bookId }, JsonOptions);
    }

    // ── Messages ─────────────────────────────────────────────────────────────

    [McpServerTool(Name = "get_agent_messages", ReadOnly = true)]
    [Description("Retrieve agent messages for a book (agent output, questions, answers, notes). Optionally filter by chapter. Use this to read what agents have written, any questions they asked, and the answers they received.")]
    public async Task<string> GetAgentMessages(
        [Description("The book ID to get messages for.")] int bookId,
        [Description("Optional chapter ID to filter messages to a specific chapter.")] int? chapterId = null)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var messages = await _repo.GetMessagesAsync(bookId, chapterId);
        var result = messages.Select(m => new
        {
            m.Id, m.BookId, m.ChapterId,
            AgentRole = m.AgentRole.ToString(),
            MessageType = m.MessageType.ToString(),
            m.Content, m.IsResolved, m.CreatedAt
        });
        return JsonSerializer.Serialize(result, JsonOptions);
    }

    // ── Agent status ─────────────────────────────────────────────────────────

    [McpServerTool(Name = "get_agent_status", ReadOnly = true)]
    [Description("Get the current status of any running agent for a book. Returns null if no agent is running. States: Running, WaitingForInput (agent needs an answer — if list_clarifications shows open questions, answer them with update_clarification; otherwise use answer_agent_question).")]
    public async Task<string> GetAgentStatus(
        [Description("The book ID to check agent status for.")] int bookId)
    {
        await EnsureBookOwnershipAsync(bookId, _repo);
        var status = _runState.GetStatus(bookId);
        if (status is null) return JsonSerializer.Serialize(new { running = false }, JsonOptions);
        return JsonSerializer.Serialize(new
        {
            // The last run's terminal state (Done/Failed/Cancelled) is kept too — only these two are live.
            running = status.IsActive,
            role = status.Role.ToString(),
            state = status.State,
            chapterId = status.ChapterId
        }, JsonOptions);
    }

    // ── Token usage ───────────────────────────────────────────────────────────

    [McpServerTool(Name = "get_token_usage", ReadOnly = true)]
    [Description("Get token usage statistics for a book, broken down by agent role and chapter.")]
    public async Task<string> GetTokenUsage(
        [Description("The book ID to get token usage for.")] int bookId)
    {
        await GetOwnedBookAsync(bookId, _repo);
        var records = await _repo.GetTokenUsageAsync(bookId);
        var result = records.Select(r => new
        {
            r.Id,
            AgentRole = r.AgentRole.ToString(),
            r.ChapterId, r.PromptTokens, r.CompletionTokens, r.CreatedAt
        });
        return JsonSerializer.Serialize(result, JsonOptions);
    }
}
