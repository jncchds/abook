using System.Reflection;
using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace ABook.Tests;

/// <summary>The chapter brief from plan to check, story dates and ages, and what a continuation takes over.</summary>
public class ChapterBriefTests
{
    [Theory]
    [InlineData("1995", "2011", "15–16")]
    [InlineData("1995-04", "2011-09", "16")]
    [InlineData("1995-04", "2011-04", "15–16")]
    [InlineData("1995-04-12", "2011-04-11", "15")]
    [InlineData("1995-04-12", "2011-04-12", "16")]
    [InlineData("2012", "2011", null)]
    [InlineData("spring", "2011", null)]
    [InlineData("1995-13", "2011", null)]
    [InlineData("1995", "", null)]
    public void Age_IsAsPreciseAsTheDates(string birth, string date, string? age) => Assert.Equal(age, StoryDates.Age(birth, date));

    [Fact]
    public void Items_DropBulletsAndListNumbers_ButKeepNumbersOfTheText() =>
        Assert.Equal(["He waits", "3 days later", "She lies"], ChapterBrief.Items("- He waits\r\n\n3 days later\n2) She lies"));

    [Fact]
    public void Parse_ReadsTheBrief_AsAListOrAsText()
    {
        const string raw = """
            [{"number":1,"title":"A","outline":"O","mustInclude":["He laughs first","She keeps\nthe scarf"],"innerLine":"wants him","keepOut":"the baby","storyDate":"2011-09"},
             {"number":2,"title":"B","outline":"O","mustInclude":"- one\n- two","storyDate":null}]
            """;
        var chapters = PlannerAgent.ParseChapterOutlines(1, raw);
        Assert.Equal("- He laughs first\n- She keeps the scarf", chapters[0].MustInclude);
        Assert.Equal(("wants him", "the baby", "2011-09"), (chapters[0].InnerLine, chapters[0].KeepOut, chapters[0].StoryDate));
        Assert.Equal(("- one\n- two", ""), (chapters[1].MustInclude, chapters[1].StoryDate));
        Assert.Equal("- one\n- two", PlannerAgent.ParseSectionOutlines(1, raw)[1].MustInclude);
    }

    [Theory]
    [InlineData("2011-09-01), ", "2011-09-01")]
    [InlineData("\"2011-09\"", "2011-09")]
    [InlineData(" 2011 ", "2011")]
    [InlineData("early autumn", "early autumn")]
    [InlineData("2011-2015", "2011-2015")]
    [InlineData("(2011-13)", "(2011-13)")]
    [InlineData(null, "")]
    public void Dates_LoseTheStrayMarksAModelAdds_AndNothingElse(string? text, string date) => Assert.Equal(date, StoryDates.Clean(text));

    [Theory]
    [InlineData("The umbrella was yellow... a rib had snapped.", BriefCheck.Present)]
    [InlineData("The umbrella was yellow… *One.*", BriefCheck.Present)]
    [InlineData("The umbrella was yellow... a rib was mended.", BriefCheck.Unconfirmed)]
    [InlineData("...", BriefCheck.Unconfirmed)]
    public void Quote_WithWordsLeftOut_NeedsEveryPieceInTheChapter(string quote, string status)
    {
        var result = ContinuityCheckerAgent.WithBrief(new CheckerResult(false, [], ""), [new BriefItem("The umbrella", false)],
            [new BriefCheck("The umbrella", "present", quote)], "The umbrella was yellow. Near the top, a rib had snapped.\n\n*One.*");
        Assert.Equal(status, Assert.Single(result.Brief).Status);
    }

    [Fact]
    public void Plan_IsShort_WhenNeitherItsSectionsNorTheirChaptersReachTheTarget()
    {
        static Section S(int chapters) => new() { PlannedChapters = chapters };
        Assert.True(PlannerAgent.IsShort([S(1)], 3));
        Assert.False(PlannerAgent.IsShort([S(1), S(2)], 3));
        Assert.False(PlannerAgent.IsShort([S(1), S(1), S(1)], 3));
        Assert.False(PlannerAgent.IsShort([S(1)], 0));
        Assert.False(PlannerAgent.IsShort([], 3));
    }

    [Fact]
    public void Continuation_AddsOnlyTheMissingSections_AndEndsOnNothingUsable()
    {
        List<Section> have = [new() { Number = 1 }, new() { Number = 2 }];
        const string raw = """[{"number":2,"title":"B","outline":"x"},{"number":3,"title":"C","outline":"y"}]""";
        Assert.Equal("C", Assert.Single(PlannerAgent.NewOutlines(1, raw, have)).Title);
        Assert.Empty(PlannerAgent.NewOutlines(1, "[]", have));
        Assert.Empty(PlannerAgent.NewOutlines(1, "sorry", have));
    }

    [Fact]
    public void Replan_NeverTakesFromTheAuthorsBrief()
    {
        var planned = new Section { Number = 1, MustInclude = "- He laughs first.", KeepOut = "new" };
        PlannerAgent.KeepBriefs([planned], [new Section { Number = 1, MustInclude = "- he laughs first\n- The scarf", InnerLine = "fear", KeepOut = "old", StoryDate = "2011" }]);
        Assert.Equal("- He laughs first.\n- The scarf", planned.MustInclude);
        Assert.Equal(("fear", "new", "2011"), (planned.InnerLine, planned.KeepOut, planned.StoryDate));
    }

    [Fact]
    public void Breakdown_PutsDetailsNoChapterGot_IntoTheLastOne()
    {
        var section = new Section { MustInclude = "- The scarf\n- The letter burns", KeepOut = "the baby", StoryDate = "2011-09" };
        List<Chapter> parts = [new() { MustInclude = "- The scarf" }, new() { MustInclude = "- Rain" }];
        Assert.Equal([new BriefItem("The letter burns")], PlannerAgent.PlaceRest(section, parts));
        Assert.Equal("- Rain\n- The letter burns", parts[1].MustInclude);
        Assert.Equal("2011-09", parts[0].StoryDate);
        Assert.Equal("", parts[1].StoryDate);
        Assert.All(parts, p => Assert.Equal("the baby", p.KeepOut));
    }

    [Fact]
    public void Checker_TurnsGapsOfTheBriefIntoBlockingRewrites_AndDoubtsAQuoteThatIsNotThere()
    {
        var result = ContinuityCheckerAgent.WithBrief(new CheckerResult(false, [], ""),
            [new("He laughs first"), new("The scarf"), new("The letter burns"), new("Rain")],
            [
                new("He laughs first", "present", "He laughed, “first of all”"),
                new("the scarf.", "Weak", "a scarf"),
                new("The letter burns", "missing", ""),
                new("Rain", "present", "It poured all night."),
            ],
            "He laughed, \"first of all\", and she saw a scarf.");

        Assert.Equal([BriefCheck.Present, BriefCheck.Weak, BriefCheck.Missing, BriefCheck.Unconfirmed], result.Brief.Select(b => b.Status));
        Assert.True(result.HasIssues);
        Assert.Equal(2, result.Issues.Length);
        Assert.All(result.Issues, i => Assert.False(i.IsMinor));
        Assert.Equal(2, EditorAgent.SelectRewrites(EditorAgent.AutoApplied(result)).Count);
        var report = ContinuityCheckerAgent.FormatCheckerReport(result);
        Assert.Contains("2 of 4", report);
        Assert.Contains("❌ The letter burns", report);
    }

    [Fact]
    public void Checker_IsMoreRelaxedAboutThePlannersDetails_ThanAboutTheAuthors()
    {
        var result = ContinuityCheckerAgent.WithBrief(new CheckerResult(false, [], ""),
            ChapterBrief.Lines("- The scarf\n~ Rain\n~ The bell"),
            [new("The scarf", "weak", ""), new("Rain", "weak", ""), new("The bell", "missing", "")], "text");

        Assert.Equal([false, true, false], result.Issues.Select(i => i.IsMinor));
        Assert.Equal(1, ContinuityCheckerAgent.FormatCheckerReport(result).Split("Rain (planner").Length - 1);
    }

    [Fact]
    public void Marks_SayWhoseADetailIs_AndSurviveListEdits()
    {
        Assert.Equal([new("Rain", true), new("~3 days later"), new("The bell", true)], ChapterBrief.Lines("~ Rain\n- ~3 days later\n- ~ The bell"));
        Assert.Equal("~ Rain\n- The scarf", ChapterBrief.Append("~ Rain", "The scarf"));
        // The author gives a detail the planner had already thought of: it is the author's from now on.
        Assert.Equal("- Rain", ChapterBrief.Append("~ Rain", "- rain"));
        Assert.Equal("- Rain", ChapterBrief.Append("- Rain", "~ rain"));
        Assert.Equal("~ Rain", ChapterBrief.Without("~ Rain\n- The scarf", "the scarf"));
        Assert.Equal("- The red scarf, kept\n~ Rain", ChapterBrief.FromPlanner("- The red scarf, kept\n- Rain", "- The red scarf\n~ Rain"));
        // The chat writes the whole list back without the marks it never saw.
        Assert.Equal("~ Rain\n- The scarf", ChapterBrief.KeepMarks("- Rain.\n- The scarf", "~ Rain").Replace("Rain.", "Rain"));
    }

    [Fact]
    public void Plan_MarksWhatThePlannerAdds()
    {
        var planned = new Section { Number = 1, MustInclude = "- The scarf\n- Rain" };
        var fresh = new Section { Number = 2, MustInclude = "- The bell" };
        PlannerAgent.KeepBriefs([planned, fresh], [new Section { Number = 1, MustInclude = "- The scarf\n- The letter" }]);
        Assert.Equal("- The scarf\n~ Rain\n- The letter", planned.MustInclude);
        Assert.Equal("~ The bell", fresh.MustInclude);
        Assert.DoesNotContain("~", Prompts.Current.BriefBlock(planned.MustInclude, "", ""));
    }

    [Fact]
    public void CheckAfterARevision_LooksAtWhatItWasAskedToFix()
    {
        static ChatProposal P(string type, int chapter, string? instructions, ChatProposalStatus status = ChatProposalStatus.Applied) => new()
        {
            Type = type, Status = status,
            PayloadJson = new ChatActionPayload(type, chapter, null, null, [], instructions, null, null, null).ToJson(),
        };
        ChatProposal[] batch = [P(BookChatActions.ReviseChapter, 7, "Show why she lies. "), P(BookChatActions.ReviseChapter, 8, "Other"),
                                P(BookChatActions.ReviseChapter, 7, "Not done", ChatProposalStatus.Failed), P(BookChatActions.WriteChapter, 9, "Short")];
        Assert.Equal("Show why she lies.", ProposalExecutor.RevisionGoals(batch, 7));
        Assert.Null(ProposalExecutor.RevisionGoals(batch, 9));
        Assert.Contains("Show why she lies.", Prompts.Current.CheckerAlsoCheck("Show why she lies."));
    }

    [Fact]
    public void Checker_WithoutAnAnswerOnTheBrief_InventsNoIssue() =>
        Assert.False(ContinuityCheckerAgent.WithBrief(new CheckerResult(false, [], ""), [new("Rain")], [], "text").HasIssues);

    [Fact]
    public void Summary_ReadsInnerStateAndRelationships_AsTextOrList()
    {
        var r = ChapterSummarizer.Parse("""
            {"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[],"state":"- x",
             "inner":["Mara: afraid","- Tobin: proud"],"relationships":"- Mara → Tobin: trusts him"}
            """, [], []);
        Assert.Equal("- Mara: afraid\n- Tobin: proud", r.Inner);
        Assert.Equal("- Mara → Tobin: trusts him", r.Relationships);
    }

    [Fact]
    public void PromptBlocks_StateTheBriefAndTheAges()
    {
        var p = Prompts.Current;
        var brief = p.BriefBlock(new Chapter { MustInclude = "- He laughs first", InnerLine = "wants to be seen", KeepOut = "the baby" });
        Assert.Contains("He laughs first", brief);
        Assert.Contains("wants to be seen", brief);
        Assert.Contains("the baby", brief);
        Assert.Equal("", p.BriefBlock(new Chapter()));
        Assert.Contains("Mara", p.TimeBlock("2011-09", "2011-06", StoryDates.Ages([new CharacterCard { Name = "Mara", BirthDate = "1995-04" }], "2011-09")));
    }

    /// <summary>Records what the continuation adds to the new book.</summary>
    public class Books : DispatchProxy
    {
        public readonly List<object> Added = [];

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            T Add<T>(T item) { Added.Add(item!); return item; }
            return method!.Name switch
            {
                nameof(IBookRepository.GetCharacterCardsAsync) => Task.FromResult<IEnumerable<CharacterCard>>(
                    [new() { Id = 1, BookId = 1, Name = "Mara", Backstory = "Grew up by the sea.", BirthDate = "1995-04", FirstAppearanceChapterNumber = 1 }]),
                nameof(IBookRepository.GetLocationsAsync) => Task.FromResult<IReadOnlyList<LocationCard>>([new() { Id = 5, Name = "School", Description = "Old." }]),
                nameof(IBookRepository.GetChaptersAsync) => Task.FromResult<IEnumerable<Chapter>>([new() { Id = 7, Number = 3, SortOrder = 3 }]),
                nameof(IBookRepository.GetStoryChangesAsync) => Task.FromResult<IReadOnlyList<StoryChange>>(
                    [new() { Id = 9, CharacterCardId = 1, FromChapterId = 7, Description = "Has a scar on her left hand." }]),
                nameof(IBookRepository.GetPlotThreadsAsync) => Task.FromResult<IEnumerable<PlotThread>>(
                    [new() { Name = "The promise", Status = PlotThreadStatus.Active, IntroducedChapterNumber = 2 }, new() { Name = "Exam", Status = PlotThreadStatus.Resolved }]),
                nameof(IBookRepository.AddCharacterCardAsync) => Task.FromResult(Add((CharacterCard)args![0]!)),
                nameof(IBookRepository.AddLocationAsync) => Task.FromResult(Add((LocationCard)args![0]!)),
                nameof(IBookRepository.AddPlotThreadAsync) => Task.FromResult(Add((PlotThread)args![0]!)),
                nameof(IBookRepository.AddCharacterVersionAsync) => Task.FromResult((CharacterCardVersion)args![0]!),
                nameof(IBookRepository.AddPlotThreadVersionAsync) => Task.FromResult((PlotThreadVersion)args![0]!),
                _ => throw new NotSupportedException(method.Name),
            };
        }
    }

    [Fact]
    public async Task Continuation_TakesOverPeopleAsTheyStand_AndOnlyOpenThreads()
    {
        var repo = DispatchProxy.Create<IBookRepository, Books>();
        var content = new BookContentService(repo, null!, null!, null!, null!, NullLoggerFactory.Instance);
        await content.CarryOverAsync(new Book { Id = 1, Title = "First", Language = "English" }, 2);

        var added = ((Books)(object)repo).Added;
        var mara = Assert.Single(added.OfType<CharacterCard>());
        Assert.Equal((2, "1995-04", null), (mara.BookId, mara.BirthDate, mara.FirstAppearanceChapterNumber));
        Assert.Equal("Grew up by the sea.\n\nChanged in \"First\":\n- Has a scar on her left hand.", mara.Backstory);
        Assert.Equal("Old.", Assert.Single(added.OfType<LocationCard>()).Description);
        Assert.Equal(("The promise", null), Assert.Single(added.OfType<PlotThread>().Select(t => (t.Name, t.IntroducedChapterNumber))));
    }
}
