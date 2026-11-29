using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;

namespace ABook.Api.Services;

/// <summary>
/// The one "✍️ Write" of a chapter or a section, for every surface (web UI, MCP, Telegram). What it does follows the
/// book's mode: an Interactive book writes in the book chat (a Write suggestion applied at once — written, summarized,
/// checked, the fixes offered as suggestions); an Autonomous book runs Write Book's cycle (pre-check → write → check →
/// fixes). A chapter with prose is rewritten from its outline.
/// </summary>
public class ChapterWriteService(IServiceScopeFactory scopeFactory, AgentRunnerService runner, BookChatService chat)
{
    /// <param name="instructions">For the writer — Interactive books only (the chat's write_chapter carries them).</param>
    public async Task<BookChatOutcome> WriteChapterAsync(int bookId, int chapterId, string? instructions = null)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        var book = await repo.GetByIdAsync(bookId);
        if (book is null) return new(BookChatResult.NotFound, "Book not found.");
        var chapter = await repo.GetChapterAsync(bookId, chapterId);
        if (chapter is null) return new(BookChatResult.NotFound, $"Chapter {chapterId} not found.");
        if (chapter.IsArchived) return new(BookChatResult.Invalid, "This chapter is archived. Restore it first.");
        if (book.Mode == BookMode.Interactive) return await chat.WriteChapterAsync(bookId, chapterId, instructions);
        return Started(runner.TryStart(bookId, AgentRole.Writer, chapterId, (o, c) => o.StartWritingAsync(bookId, chapterId, c)));
    }

    /// <summary>Every chapter of the section not written yet, one after another (broken down first when planned, Autonomous).</summary>
    public async Task<BookChatOutcome> WriteSectionAsync(int bookId, int sectionId)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBookRepository>();
        var book = await repo.GetByIdAsync(bookId);
        if (book is null) return new(BookChatResult.NotFound, "Book not found.");
        var section = await repo.GetSectionAsync(bookId, sectionId);
        if (section is null) return new(BookChatResult.NotFound, $"Section {sectionId} not found.");
        if (section.IsArchived) return new(BookChatResult.Invalid, "This section is archived. Restore it first.");
        if (book.Mode == BookMode.Interactive) return await chat.WriteSectionAsync(bookId, sectionId);
        return Started(runner.TryStart(bookId, AgentRole.Writer, null, (o, c) => o.StartSectionWritingAsync(bookId, sectionId, c)));
    }

    private static BookChatOutcome Started(RunStartResult result) => result switch
    {
        RunStartResult.Success => new(BookChatResult.Started),
        RunStartResult.AtCapacity => new(BookChatResult.AtCapacity, result.ToMessage()),
        _ => new(BookChatResult.Busy, result.ToMessage()),
    };
}
