using System.Reflection;
using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace ABook.Tests;

/// <summary>
/// <see cref="BookContentService.PatchChapterAsync"/>: every edit fits or nothing is saved, and the refusal names the
/// edit. <see cref="BookContentService.MergeChapterAsync"/>: which chapters can be merged.
/// </summary>
public class ChapterPatchTests
{
    private static ChapterTextPatch[] P(params (string?, string?)[] patches) =>
        patches.Select(p => new ChapterTextPatch(p.Item1, p.Item2)).ToArray();

    private static string Refused(string prose, params (string?, string?)[] patches) =>
        Assert.Throws<InvalidOperationException>(() => BookContentService.ApplyPatches(prose, P(patches))).Message;

    [Fact]
    public void AllEdits_AreMadeAtTheirPlaces() =>
        Assert.Equal("Grey fox. sky, dark.", BookContentService.ApplyPatches("Red fox. Blue sky.", P(("Blue sky.", "sky, dark."), ("Red", "Grey"))));

    [Fact] public void AMissingText_NamesTheEdit() => Assert.Contains("Edit 2: “Green”", Refused("Red fox.", ("Red", "Grey"), ("Green", "x")));
    [Fact] public void ARepeatedText_IsRefused() => Assert.Contains("more than once", Refused("Yes. No. Yes.", ("Yes.", "Maybe.")));
    [Fact] public void OccurrencesThatOverlap_Count() => Assert.Contains("more than once", Refused("- - - end", ("- -", "x")));
    [Fact] public void OverlappingEdits_AreRefused() => Assert.Contains("overlap", Refused("abcdef", ("cdef", "y"), ("abcd", "x")));
    [Fact] public void AnEditWithoutReplacement_DeletesNothing() => Assert.Contains("Edit 1", Refused("Red fox.", ("Red", null)));
    [Fact] public void NoEdits_IsRefused() => Assert.DoesNotContain("api.patch", Refused("Red fox."));

    /// <summary>Before a chapter is written: the written chapters before it without a current summary, in order, once each.</summary>
    [Fact]
    public async Task CatchUp_SummarizesTheOutdatedChaptersBefore()
    {
        var (repo, store) = BookChatSectionApplyTests.Store.Create();
        var state = new AgentRunStateService(null!, NullLogger<AgentRunStateService>.Instance);
        var summarizer = new ChapterSummarizer(repo, null!, null!, DispatchProxy.Create<IBookNotifier, ProposalQueueTests.NullNotifier>(), state, NullLoggerFactory.Instance);
        store.AddSection("A", ("Current", "a"), ("Edited", "b"), ("Unwritten", ""), ("Edited too", "c"));
        store.AddSection("B", ("Next", ""), ("After", "d"));
        var c = store.Chapters;
        c[0].Summary = c[1].Summary = "s";
        c[1].SummaryVersionId = 7;   // another version than the active one
        var summarized = new List<int>();
        await summarizer.CatchUpBeforeAsync(1, c[4].Id, CancellationToken.None, id => { summarized.Add(id); return Task.CompletedTask; });
        Assert.Equal([c[1].Id, c[3].Id], summarized);
    }

    [Fact]
    public async Task OnlyNeighbours_CanBeMerged()
    {
        var (repo, store) = BookChatSectionApplyTests.Store.Create();
        var state = new AgentRunStateService(null!, NullLogger<AgentRunStateService>.Instance);
        var content = new BookContentService(repo, null!, null!, DispatchProxy.Create<IBookNotifier, ProposalQueueTests.NullNotifier>(), state, NullLoggerFactory.Instance);
        store.AddSection("A", ("One", "a"));
        store.AddSection("B", ("Two", "b"));
        store.AddSection("C", ("Three", "c"));
        foreach (var (first, second) in new[] { (0, 2), (1, 0), (0, 0) })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => content.MergeChapterAsync(1, store.Chapters[first].Id, store.Chapters[second].Id));
            Assert.Contains("right after it", ex.Message);
        }
        Assert.DoesNotContain(store.Chapters, c => c.IsArchived);
    }
}
