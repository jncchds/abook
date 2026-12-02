using System.Reflection;
using ABook.Agents;
using ABook.Api.Services;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ABook.Tests;

/// <summary>
/// <see cref="ChapterRunService"/> is what every surface (web, MCP, Telegram) calls for Write / Edit prose / Check /
/// Break down: these tests pin down what it refuses, the same in both modes, before any run starts.
/// </summary>
public class ChapterRunServiceTests
{
    private class FakeRepo : DispatchProxy
    {
        public Book Book = new() { Id = 1, Mode = BookMode.Autonomous };
        public List<Chapter> Chapters = [];
        public List<Section> Sections = [];

        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            nameof(IBookRepository.GetByIdAsync) => Task.FromResult<Book?>((int)args![0]! == Book.Id ? Book : null),
            nameof(IBookRepository.GetChapterAsync) => Task.FromResult(Chapters.FirstOrDefault(c => c.Id == (int)args![1]!)),
            nameof(IBookRepository.GetSectionAsync) => Task.FromResult(Sections.FirstOrDefault(s => s.Id == (int)args![1]!)),
            nameof(IBookRepository.GetChaptersAsync) => Task.FromResult<IEnumerable<Chapter>>(Chapters),
            _ => throw new NotSupportedException(method.Name),
        };
    }

    private static (ChapterRunService Runs, FakeRepo Repo, AgentRunStateService State) Create(BookMode mode)
    {
        var repo = DispatchProxy.Create<IBookRepository, FakeRepo>();
        var fake = (FakeRepo)(object)repo;
        fake.Book.Mode = mode;
        var services = new ServiceCollection().AddSingleton(repo).BuildServiceProvider();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var state = new AgentRunStateService(scopes, NullLogger<AgentRunStateService>.Instance);
        var runner = new AgentRunnerService(scopes, state, NullLogger<AgentRunnerService>.Instance);
        return (new ChapterRunService(scopes, runner, new BookChatService(scopes, runner, state)), fake, state);
    }

    private static Chapter Chapter(int id, string content = "", ChapterStatus status = ChapterStatus.Outlined, int sectionId = 10) =>
        new() { Id = id, BookId = 1, Number = id, Title = $"C{id}", Content = content, Status = status, SectionId = sectionId };

    [Theory]
    [InlineData(BookMode.Autonomous)]
    [InlineData(BookMode.Interactive)]
    public async Task Edit_prose_needs_a_written_chapter(BookMode mode)
    {
        var (runs, repo, state) = Create(mode);
        repo.Chapters.Add(Chapter(1));
        var outcome = await runs.EditChapterAsync(1, 1);
        Assert.Equal(BookChatResult.Invalid, outcome.Result);
        Assert.Contains("not written yet", outcome.Message);
        Assert.Null(state.GetStatus(1));
    }

    [Fact]
    public async Task Autonomous_check_needs_a_chapter_through_with_writing()
    {
        var (runs, repo, _) = Create(BookMode.Autonomous);
        repo.Chapters.Add(Chapter(1, "Some prose.", ChapterStatus.Writing));
        Assert.Equal(BookChatResult.Invalid, (await runs.CheckChapterAsync(1, 1)).Result);
    }

    [Fact]
    public void Interactive_chapters_are_checkable_once_they_have_prose()
    {
        var interactive = new Book { Mode = BookMode.Interactive };
        var autonomous = new Book { Mode = BookMode.Autonomous };
        var handWritten = Chapter(1, "Prose typed in by hand.");
        Assert.True(ChapterRunService.IsCheckable(interactive, handWritten));
        Assert.False(ChapterRunService.IsCheckable(autonomous, handWritten));
        Assert.True(ChapterRunService.IsCheckable(autonomous, Chapter(2, "Prose.", ChapterStatus.Done)));
        Assert.False(ChapterRunService.IsCheckable(interactive, Chapter(3)));
    }

    [Theory]
    [InlineData(BookMode.Autonomous)]
    [InlineData(BookMode.Interactive)]
    public async Task Archived_chapters_and_sections_are_refused(BookMode mode)
    {
        var (runs, repo, _) = Create(mode);
        var archived = Chapter(1, "Prose.", ChapterStatus.Done);
        archived.IsArchived = true;
        repo.Chapters.Add(archived);
        repo.Sections.Add(new Section { Id = 10, BookId = 1, Number = 1, IsArchived = true });
        Assert.Contains("archived", (await runs.WriteChapterAsync(1, 1)).Message);
        Assert.Contains("archived", (await runs.CheckChapterAsync(1, 1)).Message);
        Assert.Contains("archived", (await runs.CheckSectionAsync(1, 10)).Message);
        Assert.Contains("archived", (await runs.BreakDownSectionAsync(1, 10)).Message);
    }

    [Theory]
    [InlineData(BookMode.Autonomous)]
    [InlineData(BookMode.Interactive)]
    public async Task Break_down_refuses_a_written_section_and_bad_counts(BookMode mode)
    {
        var (runs, repo, state) = Create(mode);
        repo.Sections.Add(new Section { Id = 10, BookId = 1, Number = 2 });
        repo.Chapters.Add(Chapter(1, "Prose.", ChapterStatus.Done));
        Assert.Contains("already has written chapters", (await runs.BreakDownSectionAsync(1, 10)).Message);
        repo.Chapters[0].Content = "";
        Assert.Contains("at least 1", (await runs.BreakDownSectionAsync(1, 10, 0)).Message);
        Assert.Null(state.GetStatus(1));
    }

    [Theory]
    [InlineData(BookMode.Autonomous)]
    [InlineData(BookMode.Interactive)]
    public async Task Section_check_needs_a_written_chapter(BookMode mode)
    {
        var (runs, repo, _) = Create(mode);
        repo.Sections.Add(new Section { Id = 10, BookId = 1, Number = 3 });
        repo.Chapters.Add(Chapter(1));
        repo.Chapters.Add(Chapter(2));
        var outcome = await runs.CheckSectionAsync(1, 10);
        Assert.Equal(BookChatResult.Invalid, outcome.Result);
        Assert.Contains("Section 3 has no written chapters", outcome.Message);
    }

    [Fact]
    public async Task Missing_chapter_or_section_is_not_found()
    {
        var (runs, _, _) = Create(BookMode.Autonomous);
        Assert.Equal(BookChatResult.NotFound, (await runs.EditChapterAsync(1, 99)).Result);
        Assert.Equal(BookChatResult.NotFound, (await runs.WriteSectionAsync(1, 99)).Result);
        Assert.Equal(BookChatResult.NotFound, (await runs.CheckChapterAsync(2, 1)).Result);
    }
}
