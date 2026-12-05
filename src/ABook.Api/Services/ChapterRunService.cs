using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;

namespace ABook.Api.Services;

/// <summary>
/// The runs on one chapter or one section — ✍️ Write, 🖋 Edit prose, 🔍 Check, ⋔ Break down — for every surface (web
/// UI, MCP, Telegram), so each checks the same things and does the same in both modes. The steps follow the book's mode:
/// an Interactive book runs them in the book chat (a suggestion applied at once, with undo, the check after a write or
/// revision and the fixes offered as suggestions); an Autonomous book runs the pipeline's agents (a write is Write
/// Book's cycle: pre-check → write → check → fixes). A chapter with prose is rewritten from its outline.
/// </summary>
public class ChapterRunService(IServiceScopeFactory scopeFactory, AgentRunnerService runner, BookChatService chat)
{
    /// <param name="instructions">For the writer — Interactive books only (the chat's write_chapter carries them).</param>
    public Task<BookChatOutcome> WriteChapterAsync(int bookId, int chapterId, string? instructions = null) =>
        ChapterAsync(bookId, chapterId, (book, _) => book.Mode == BookMode.Interactive
            ? chat.WriteChapterAsync(bookId, chapterId, instructions)
            : Start(AgentRole.Writer, bookId, chapterId, (o, c) => o.StartWritingAsync(bookId, chapterId, c)));

    /// <summary>
    /// 🧹 Clear a written chapter back to its outline (both modes): a new empty version — the old prose stays in its
    /// history — with its summary and RAG passages dropped. Refused while a run is busy with the book.
    /// </summary>
    public Task<BookChatOutcome> ClearChapterAsync(int bookId, int chapterId, string createdBy) =>
        ChapterAsync(bookId, chapterId, async (_, chapter) =>
        {
            if (chapter.Content.Trim().Length == 0) return await Refused(Texts.T("api.notWrittenFirst", new { n = chapter.Number }));
            if (chat.IsBusy(bookId)) return new(BookChatResult.Busy, Texts.T("api.chat.busy"));
            return new(BookChatResult.Done, await ClearAsync(bookId, chapterId, createdBy));
        });

    /// <summary>
    /// /cleanrewrite: clears the chapter, then writes it again (✍️ Write) — from its outline and the book, never from the
    /// text it had: the old version's summary and passages are gone before the writer starts.
    /// </summary>
    public Task<BookChatOutcome> CleanRewriteChapterAsync(int bookId, int chapterId, string createdBy, string? instructions = null) =>
        ChapterAsync(bookId, chapterId, async (_, chapter) =>
        {
            if (chat.IsBusy(bookId)) return new(BookChatResult.Busy, Texts.T("api.chat.busy"));
            if (chapter.Content.Trim().Length > 0) await ClearAsync(bookId, chapterId, createdBy);
            return await WriteChapterAsync(bookId, chapterId, instructions);
        });

    private async Task<string> ClearAsync(int bookId, int chapterId, string createdBy)
    {
        using var scope = scopeFactory.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<BookContentService>().ClearProseAsync(bookId, chapterId, createdBy)).Note;
    }

    /// <summary>
    /// 🖋 Edit prose of a written chapter: Autonomous books run the Editor's polish; Interactive books revise it in the
    /// book chat (with <paramref name="instructions"/>, or a polish when there are none), checked afterwards.
    /// </summary>
    public Task<BookChatOutcome> EditChapterAsync(int bookId, int chapterId, string? instructions = null) =>
        ChapterAsync(bookId, chapterId, (book, chapter) =>
        {
            if (chapter.Content.Trim().Length == 0)
                return Refused(Texts.T("api.notWrittenFirst", new { n = chapter.Number }));
            return book.Mode == BookMode.Interactive
                ? chat.EditChapterAsync(bookId, chapterId, instructions)
                : Start(AgentRole.Editor, bookId, chapterId, (o, c) => o.StartEditingAsync(bookId, chapterId, c));
        });

    /// <summary>
    /// 🔍 Check a written chapter against the Story Bible, the characters and the chapters before it. Autonomous books:
    /// the checker's fixes are applied and its findings posted to Agent Messages; Interactive books: the fixes come
    /// back as book-chat suggestions.
    /// </summary>
    public Task<BookChatOutcome> CheckChapterAsync(int bookId, int chapterId) =>
        ChapterAsync(bookId, chapterId, (book, chapter) =>
        {
            if (!IsCheckable(book, chapter))
                return Refused(Texts.T("api.notCheckable", new { n = chapter.Number, status = chapter.Status }));
            return book.Mode == BookMode.Interactive
                ? chat.CheckChaptersAsync(bookId, [chapterId], Texts.T("api.chat.askedCheckChapter", new { n = chapter.Number }))
                : Start(AgentRole.ContinuityChecker, bookId, chapterId, (o, c) => o.StartContinuityCheckAsync(bookId, chapterId, c));
        });

    /// <summary>
    /// 📝 Summarize a written chapter again — Interactive books only (Autonomous books keep no chapter summaries): the
    /// book chat's summarize_chapter, with the characters and plot-thread changes it finds offered as suggestions.
    /// </summary>
    public Task<BookChatOutcome> SummarizeChapterAsync(int bookId, int chapterId) =>
        ChapterAsync(bookId, chapterId, (book, chapter) =>
        {
            if (book.Mode != BookMode.Interactive) return Refused(Texts.T("api.summarizeInteractiveOnly"));
            if (chapter.Content.Trim().Length == 0)
                return Refused(Texts.T("api.notWrittenFirst", new { n = chapter.Number }));
            return chat.SummarizeChapterAsync(bookId, chapterId);
        });

    /// <summary>Every chapter of the section not written yet, one after another (broken down first when planned, Autonomous).</summary>
    public Task<BookChatOutcome> WriteSectionAsync(int bookId, int sectionId) =>
        SectionAsync(bookId, sectionId, (book, _, _) => book.Mode == BookMode.Interactive
            ? chat.WriteSectionAsync(bookId, sectionId)
            : Start(AgentRole.Writer, bookId, null, (o, c) => o.StartSectionWritingAsync(bookId, sectionId, c)));

    /// <summary>🔍 Checks each written chapter of a section, one at a time (see <see cref="CheckChapterAsync"/>).</summary>
    public Task<BookChatOutcome> CheckSectionAsync(int bookId, int sectionId) =>
        SectionAsync(bookId, sectionId, (book, section, own) =>
        {
            var written = own.Where(c => IsCheckable(book, c)).ToList();
            if (written.Count == 0) return Refused(Texts.T("api.sectionNothingWritten", new { n = section.Number }));
            return book.Mode == BookMode.Interactive
                ? chat.CheckChaptersAsync(bookId, written.Select(c => c.Id).ToList(), Texts.T("api.chat.askedCheckSection", new { n = section.Number }))
                : Start(AgentRole.ContinuityChecker, bookId, null, (o, c) => o.StartSectionCheckAsync(bookId, sectionId, c));
        });

    /// <summary>
    /// ⋔ The planner divides a section none of whose chapters is written into <paramref name="chapters"/> chapters (or
    /// as many as it needs, 2-4). Autonomous books get the chapters at once; Interactive books get them as suggestions to
    /// apply together.
    /// </summary>
    public Task<BookChatOutcome> BreakDownSectionAsync(int bookId, int sectionId, int? chapters = null) =>
        SectionAsync(bookId, sectionId, (book, section, own) =>
        {
            if (chapters is < 1) return Refused(Texts.T("api.chaptersRange"));
            if (own.Any(c => c.Content.Trim().Length > 0))
                return Refused(Texts.T("api.sectionHasWritten", new { n = section.Number }));
            return book.Mode == BookMode.Interactive
                ? chat.BreakDownSectionAsync(bookId, sectionId, chapters)
                : Start(AgentRole.ChaptersAgent, bookId, null, (o, c) => o.StartSectionBreakdownAsync(bookId, sectionId, chapters, c));
        });

    /// <summary>
    /// The checker reviews written chapters only: with prose — and in an Autonomous book through with writing (Review or
    /// Done), since the pipeline's own check runs before that.
    /// </summary>
    public static bool IsCheckable(Book book, Chapter c) =>
        c.Content.Trim().Length > 0 && (book.Mode == BookMode.Interactive || c.Status is ChapterStatus.Done or ChapterStatus.Review);

    private async Task<BookChatOutcome> ChapterAsync(int bookId, int chapterId, Func<Book, Chapter, Task<BookChatOutcome>> run)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        var book = await repo.GetByIdAsync(bookId);
        if (book is null) return new(BookChatResult.NotFound, Texts.T("api.bookNotFound"));
        var chapter = await repo.GetChapterAsync(bookId, chapterId);
        if (chapter is null) return new(BookChatResult.NotFound, Texts.T("api.chapterIdNotFound", new { id = chapterId.ToString() }));
        if (chapter.IsArchived) return new(BookChatResult.Invalid, Texts.T("api.chapterArchived"));
        return await run(book, chapter);
    }

    private async Task<BookChatOutcome> SectionAsync(int bookId, int sectionId, Func<Book, Section, List<Chapter>, Task<BookChatOutcome>> run)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        var book = await repo.GetByIdAsync(bookId);
        if (book is null) return new(BookChatResult.NotFound, Texts.T("api.bookNotFound"));
        var section = await repo.GetSectionAsync(bookId, sectionId);
        if (section is null) return new(BookChatResult.NotFound, Texts.T("api.sectionIdNotFound", new { id = sectionId.ToString() }));
        if (section.IsArchived) return new(BookChatResult.Invalid, Texts.T("api.sectionArchived"));
        var own = (await repo.GetChaptersAsync(bookId)).Where(c => c.SectionId == sectionId && !c.IsArchived).ToList();
        return await run(book, section, own);
    }

    private static Task<BookChatOutcome> Refused(string message) => Task.FromResult(new BookChatOutcome(BookChatResult.Invalid, message));

    private Task<BookChatOutcome> Start(AgentRole role, int bookId, int? chapterId, Func<IAgentOrchestrator, CancellationToken, Task> action) =>
        Task.FromResult(runner.TryStart(bookId, role, chapterId, action) switch
        {
            RunStartResult.Success => new BookChatOutcome(BookChatResult.Started),
            RunStartResult.AtCapacity and var r => new(BookChatResult.AtCapacity, r.ToMessage()),
            var r => new(BookChatResult.Busy, r.ToMessage()),
        });
}
