using System.Reflection;
using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace ABook.Tests;

/// <summary>Queued chapter writes: each waits for the chapter before it to be written, checked and reviewed.</summary>
public class ProposalQueueTests
{
    public class FakeRepo : DispatchProxy
    {
        public List<ChatProposal> Proposals = [];
        public List<Chapter> Chapters = [];
        public Dictionary<int, int> ActiveVersions = [];

        public static (IBookRepository Repo, FakeRepo Fake) Create()
        {
            var repo = Create<IBookRepository, FakeRepo>();
            return (repo, (FakeRepo)(object)repo);
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            nameof(IBookRepository.GetProposalsByStatusAsync) =>
                Task.FromResult<IReadOnlyList<ChatProposal>>(Proposals.Where(p => p.Status == (ChatProposalStatus)args![1]!).ToList()),
            nameof(IBookRepository.GetProposalAsync) => Task.FromResult(Proposals.FirstOrDefault(p => p.Id == (int)args![1]!)),
            nameof(IBookRepository.GetOpenProposalsSinceAsync) => Task.FromResult<IReadOnlyList<ChatProposal>>(Proposals
                .Where(p => p.CreatedAt >= (DateTime)args![1]! && p.Status is ChatProposalStatus.Pending or ChatProposalStatus.Failed)
                .ToList()),
            nameof(IBookRepository.UpdateProposalAsync) => Task.CompletedTask,
            nameof(IBookRepository.GetChaptersAsync) => Task.FromResult<IEnumerable<Chapter>>(Chapters),
            nameof(IBookRepository.GetActiveChapterVersionIdsAsync) => Task.FromResult<IReadOnlyDictionary<int, int>>(ActiveVersions),
            nameof(IBookRepository.GetChatMessageAsync) => Task.FromResult<BookChatMessage?>(new BookChatMessage
            {
                Id = (int)args![1]!, BookId = 1, Proposals = Proposals.Where(p => p.MessageId == (int)args[1]!).ToList(),
            }),
            _ => throw new NotSupportedException(method.Name),
        };
    }

    public class NullNotifier : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Task.CompletedTask;
    }

    private static readonly DateTime T0 = new(2026, 10, 25, 10, 0, 0, DateTimeKind.Utc);

    private static ProposalExecutor Create(params ChatProposal[] proposals)
    {
        var (repo, fake) = FakeRepo.Create();
        fake.Proposals = [.. proposals];
        return new ProposalExecutor(repo, DispatchProxy.Create<IBookNotifier, NullNotifier>(), null!, null!, null!,
            null!, null!, null!, null!, null!, null!, NullLogger<ProposalExecutor>.Instance);
    }

    private static ChatProposal Write(int id, ChatProposalStatus status, int? after = null, DateTime? appliedAt = null) => new()
    {
        Id = id, BookId = 1, Type = BookChatActions.WriteChapter, Label = $"Write {id}", Status = status,
        QueuedAfterProposalId = after, AppliedAt = appliedAt, CreatedAt = T0.AddMinutes(-10),
    };

    private static ChatProposal FollowUp(int id, ChatProposalStatus status) => new()
    {
        Id = id, BookId = 1, Type = BookChatActions.PatchChapter, Label = $"Fix {id}", Status = status, CreatedAt = T0.AddMinutes(5),
    };

    private static ChatProposal Placement(int id, int ordinal, string type = BookChatActions.MoveChapter,
        ChatProposalStatus status = ChatProposalStatus.Pending, string? option = null) => new()
    {
        Id = id, BookId = 1, MessageId = 7, Ordinal = ordinal, Type = type, Label = $"Move {id}", Status = status, OptionGroup = option,
    };

    [Fact]
    public async Task Placement_AppliedAlone_BringsTheEarlierOpenPlacementsOfItsReply()
    {
        // A reply: move (0), outline edit (1), insert (2), rejected move (3), option-B move (4), move (5), move (6).
        var proposals = new[]
        {
            Placement(1, 0), Placement(2, 1, BookChatActions.UpdateChapterOutline), Placement(3, 2, BookChatActions.AddChapter),
            Placement(4, 3, status: ChatProposalStatus.Rejected), Placement(5, 4, option: "B"), Placement(6, 5), Placement(7, 6),
        };
        var executor = Create(proposals);
        var applying = await executor.WithEarlierPlacementsAsync(1, [proposals[5]]);
        // The earlier open placements come along — not the outline edit, the rejected one, another alternative or later ones.
        Assert.Equal([6, 1, 3], applying.Select(p => p.Id));
    }

    [Fact]
    public async Task NonPlacement_AppliedAlone_StaysAlone()
    {
        var proposals = new[] { Placement(1, 0), Placement(2, 1, BookChatActions.UpdateChapterOutline) };
        Assert.Equal([2], (await Create(proposals).WithEarlierPlacementsAsync(1, [proposals[1]])).Select(p => p.Id));
    }

    [Fact]
    public async Task Queued_WaitsWhileThePreviousChapterIsNotWrittenYet()
    {
        var executor = Create(Write(1, ChatProposalStatus.Applying), Write(2, ChatProposalStatus.Queued, after: 1));
        Assert.Null(await executor.NextQueuedAsync(1));
    }

    [Fact]
    public async Task Queued_WaitsForTheFollowUpsOfThePreviousChapter_ThenStarts()
    {
        var fix = FollowUp(10, ChatProposalStatus.Pending);
        var executor = Create(Write(1, ChatProposalStatus.Applied, appliedAt: T0), Write(2, ChatProposalStatus.Queued, after: 1), fix);
        Assert.Null(await executor.NextQueuedAsync(1));

        fix.Status = ChatProposalStatus.Rejected;
        Assert.Equal(2, (await executor.NextQueuedAsync(1))?.Id);
    }

    [Fact]
    public async Task Queued_StartsRightAwayWhenTheCheckFoundNothing()
    {
        var executor = Create(Write(1, ChatProposalStatus.Applied, appliedAt: T0), Write(2, ChatProposalStatus.Queued, after: 1));
        Assert.Equal(2, (await executor.NextQueuedAsync(1))?.Id);
    }

    [Fact]
    public async Task OlderOpenSuggestions_DoNotHoldTheQueue()
    {
        var older = FollowUp(10, ChatProposalStatus.Pending);
        older.CreatedAt = T0.AddMinutes(-30);
        var executor = Create(Write(1, ChatProposalStatus.Applied, appliedAt: T0), Write(2, ChatProposalStatus.Queued, after: 1), older);
        Assert.Equal(2, (await executor.NextQueuedAsync(1))?.Id);
    }

    [Theory]
    [InlineData(ChatProposalStatus.Failed)]
    [InlineData(ChatProposalStatus.Rejected)]
    [InlineData(ChatProposalStatus.Undone)]
    public async Task Queued_GoesBackToPending_WhenThePreviousOneDidNotGoThrough(ChatProposalStatus status)
    {
        var next = Write(2, ChatProposalStatus.Queued, after: 1);
        var executor = Create(Write(1, status), next);
        Assert.Null(await executor.NextQueuedAsync(1));
        Assert.Equal(ChatProposalStatus.Pending, next.Status);
        Assert.Contains("did not go through", next.ResultNote);
    }

    [Fact]
    public void QueuedSuggestions_CanBeStartedEarly() =>
        Assert.True(ProposalExecutor.CanApply(Write(2, ChatProposalStatus.Queued, after: 1)));

    // ── Summaries held back while fixes are open ─────────────────────────────────

    private static ChatProposal OfChapter(int id, string type, ChatProposalStatus status, int chapterId) => new()
    {
        Id = id, BookId = 1, Type = type, Label = $"{type} {id}", Status = status, Target = $"prose:{chapterId}",
        PayloadJson = new ChatActionPayload(type, chapterId, null, null, [], null, null, null, null).ToJson(),
    };

    private static (ProposalExecutor Executor, FakeRepo Fake) WithChapter(string summary, int? summaryVersion, params ChatProposal[] proposals)
    {
        var (repo, fake) = FakeRepo.Create();
        fake.Proposals = [.. proposals];
        fake.Chapters = [new Chapter { Id = 5, BookId = 1, Number = 1, Content = "Prose.", Summary = summary, SummaryVersionId = summaryVersion }];
        fake.ActiveVersions = new() { [5] = 42 };
        var executor = new ProposalExecutor(repo, DispatchProxy.Create<IBookNotifier, NullNotifier>(), null!, null!, null!,
            null!, null!, null!, null!, null!, null!, NullLogger<ProposalExecutor>.Instance);
        return (executor, fake);
    }

    [Fact]
    public async Task HeldBackSummary_WaitsForTheOpenFixes_ThenIsDue()
    {
        var fix = OfChapter(2, BookChatActions.PatchChapter, ChatProposalStatus.Pending, 5);
        var (executor, _) = WithChapter("", null, OfChapter(1, BookChatActions.WriteChapter, ChatProposalStatus.Applied, 5), fix);
        Assert.Empty(await executor.SettledStaleChaptersAsync(1));

        fix.Status = ChatProposalStatus.Rejected;
        Assert.Equal([5], (await executor.SettledStaleChaptersAsync(1)).Select(c => c.Id));
    }

    [Fact]
    public async Task CurrentSummary_IsNotWrittenAgain()
    {
        var (executor, _) = WithChapter("What happened.", 42, OfChapter(1, BookChatActions.WriteChapter, ChatProposalStatus.Applied, 5));
        Assert.Empty(await executor.SettledStaleChaptersAsync(1));
    }

    [Fact]
    public async Task SummaryOfAnOlderVersion_IsDue()
    {
        var (executor, _) = WithChapter("What happened.", 41, OfChapter(1, BookChatActions.PatchChapter, ChatProposalStatus.Applied, 5));
        Assert.Equal([5], (await executor.SettledStaleChaptersAsync(1)).Select(c => c.Id));
    }

    [Fact]
    public async Task FailedSummaryCard_WaitsForTheAuthor()
    {
        var (executor, _) = WithChapter("", null, OfChapter(1, BookChatActions.WriteChapter, ChatProposalStatus.Applied, 5),
            OfChapter(2, BookChatActions.SummarizeChapter, ChatProposalStatus.Failed, 5));
        Assert.Empty(await executor.SettledStaleChaptersAsync(1));
    }

    [Fact]
    public async Task ChapterTheChatNeverChanged_IsLeftToTheChatTurnRefresh()
    {
        var (executor, _) = WithChapter("", null);
        Assert.Empty(await executor.SettledStaleChaptersAsync(1));
    }
}
