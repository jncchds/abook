using System.Reflection;
using ABook.Agents;
using ABook.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace ABook.Tests;

/// <summary>Review of PR #6: refusals of PatchChapterAsync / MergeChapterAsync leave the book as it was and say why.</summary>
public class ReviewPr6Tests
{
    private static (BookContentService Content, BookChatSectionApplyTests.Store Store) Create()
    {
        var (repo, store) = BookChatSectionApplyTests.Store.Create();
        var notifier = DispatchProxy.Create<IBookNotifier, ProposalQueueTests.NullNotifier>();
        var state = new AgentRunStateService(null!, NullLogger<AgentRunStateService>.Instance);
        return (new BookContentService(repo, null!, null!, notifier, state, NullLoggerFactory.Instance), store);
    }

    private static async Task<string> Refused(string prose, params (string, string)[] patches)
    {
        var (content, store) = Create();
        store.AddSection("A", ("One", prose));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => content.PatchChapterAsync(1, store.Chapters[0].Id,
            patches.Select(p => new ChapterTextPatch(p.Item1, p.Item2)).ToList()));
        Assert.Equal(prose, store.Chapters[0].Content);
        return ex.Message;
    }

    [Fact] public async Task OneBadEdit_SavesNothing() => await Refused("Red fox. Blue sky.", ("Red", "Grey"), ("Green", "x"));
    [Fact] public async Task Twice_IsRefused() => await Refused("Yes. No. Yes.", ("Yes.", "Maybe."));
    [Fact] public async Task Overlap_IsRefused() => await Refused("abcdef", ("abcd", "x"), ("cdef", "y"));
    [Fact] public async Task SelfOverlappingMatch_IsRefused() => await Refused("- - - end", ("- -", "x"));

    [Fact]
    public async Task NotFound_NamesTheEdit() => Assert.Contains("Green", await Refused("Red fox.", ("Green", "x")));

    [Fact]
    public async Task MergeNotAdjacent_IsExplained()
    {
        var (content, store) = Create();
        store.AddSection("A", ("One", "a")); store.AddSection("B", ("Two", "b")); store.AddSection("C", ("Three", "c"));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => content.MergeChapterAsync(1, store.Chapters[0].Id, store.Chapters[2].Id));
        Assert.DoesNotContain("api.merge", ex.Message);
    }
}
