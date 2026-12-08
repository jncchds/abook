using ABook.Agents;
using ABook.Core.Models;

namespace ABook.Tests;

public class StoryChangeTests
{
    private static readonly List<Chapter> Chapters =
    [
        new() { Id = 10, Number = 1, SortOrder = 1, Title = "One" },
        new() { Id = 11, Number = 2, SortOrder = 2, Title = "Two" },
        new() { Id = 12, Number = 3, SortOrder = 3, Title = "Three" },
        new() { Id = 13, Number = 3, SortOrder = 4, Title = "Gone", IsArchived = true },
    ];
    private static readonly List<CharacterCard> Characters = [new() { Id = 1, Name = "Mara" }, new() { Id = 2, Name = "Old", IsArchived = true }];
    private static readonly List<LocationCard> Locations = [new() { Id = 5, Name = "The Citadel" }];

    private static IReadOnlyList<StoryChangeLine> Lines() => StoryChanges.Lines(
        [
            new() { Id = 100, CharacterCardId = 1, FromChapterId = 12, Description = "Lost her left hand." },
            new() { Id = 101, LocationCardId = 5, FromChapterId = 11, Description = "Its gate is broken." },
            new() { Id = 102, CharacterCardId = 1, FromChapterId = 10, Description = "Joins the crew.", IsArchived = true },
            new() { Id = 103, CharacterCardId = 2, FromChapterId = 10, Description = "Of an archived character." },
            new() { Id = 104, CharacterCardId = 1, FromChapterId = 13, Description = "From an archived chapter." },
        ],
        Chapters, Characters, Locations);

    [Fact]
    public void Lines_NumberLiveChangesInBookOrder()
    {
        var lines = Lines();

        Assert.Equal([(1, "The Citadel", true, 2), (2, "Mara", false, 3)],
            lines.Select(l => (l.Number, l.Subject, l.IsLocation, l.FromChapterNumber)));
    }

    [Fact]
    public void InEffectAt_HoldsFromItsChapterOn_ForTheGivenSubjects()
    {
        var lines = Lines();

        Assert.Empty(StoryChanges.InEffectAt(lines, 1));
        Assert.Equal(["The Citadel"], StoryChanges.InEffectAt(lines, 2).Select(l => l.Subject));
        Assert.Equal(2, StoryChanges.InEffectAt(lines, 3).Count);
        Assert.Equal(["Mara"], StoryChanges.InEffectAt(lines, 3, ["mara"]).Select(l => l.Subject));
    }

    [Fact]
    public void ChangesBlock_SaysWhichHappenInThisChapter_AndIsEmptyWithoutChanges()
    {
        Assert.Equal("", Prompts.Current.ChangesBlock([], 3));
        var block = Prompts.Current.ChangesBlock(StoryChanges.InEffectAt(Lines(), 3), 3);
        Assert.Contains("- The Citadel — since chapter 2: Its gate is broken.", block);
        Assert.Contains("- Mara — happens in this chapter: Lost her left hand.", block);
        Assert.Contains("T2. Mara — from chapter 3: Lost her left hand.", Prompts.Current.DigestChanges(Lines()));
    }

    private static RawChatAction A(string type, string? name = null, int? chapter = null, string? text = null) =>
        new(type, "", chapter, name, [], null, null, null, text, null);

    [Fact]
    public void Normalize_AddChange_ResolvesItsSubjectAndChapter_AndNeedsATextAndAnExistingChapter()
    {
        var state = new BookChatState(false, ["Mara"], [],
            [new BookChatChapter(10, 1, "One", ""), new BookChatChapter(11, 2, "Two", "")],
            Locations: ["The Citadel"]);

        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.AddChange, "mara", 2, "Lost her left hand."),
                A(BookChatActions.AddChange, "the citadel", 1, "Its gate is broken."),
                A(BookChatActions.AddChange, "Nobody", 1, "x"),
                A(BookChatActions.AddChange, "Mara", 9, "x"),
                A(BookChatActions.AddChange, "Mara", 1),
            ],
            state);

        Assert.Equal(3, dropped.Count);
        Assert.Equal(2, actions.Count);
        Assert.Equal(("Mara", 11, "Lost her left hand."), (actions[0].Payload.Name, actions[0].Payload.ChapterId, actions[0].Payload.Text));
        Assert.Equal(BookChatActions.ChangeKindCharacter, actions[0].Payload.Changes[BookChatActions.ChangeKindField]);
        Assert.Equal(BookChatActions.ChangeKindLocation, actions[1].Payload.Changes[BookChatActions.ChangeKindField]);
        Assert.Equal(BookContentService.ChangeTarget, actions[0].Target);
    }

    [Fact]
    public void Normalize_ArchiveChange_FindsTheChangeByItsNumber()
    {
        var state = new BookChatState(false, ["Mara"], [], [], Changes: Lines());

        var (actions, dropped) = BookChatActions.Normalize(
            [A(BookChatActions.ArchiveChange, "T2"), A(BookChatActions.ArchiveChange, "T7"), A(BookChatActions.ArchiveChange)], state);

        var action = Assert.Single(actions);
        Assert.Equal(BookContentService.ChangeIdTarget(100), action.Target);
        Assert.Equal(2, dropped.Count);
    }

    [Fact]
    public void SummaryParse_KeepsStateChangesOfKnownCharactersAndLocations()
    {
        var result = ChapterSummarizer.Parse("""
            {"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[],
             "stateChanges":[{"name":"mara","change":"Lost her hand."},{"name":"The Citadel","change":"Burned."},
                             {"name":"Stranger","change":"x"},{"name":"Mara","change":""}]}
            """, ["Mara"], [], ["The Citadel"]);

        Assert.Equal([("Mara", "Lost her hand."), ("The Citadel", "Burned.")], result.StateChanges.Select(c => (c.Name, c.Change)));
        Assert.Empty(ChapterSummarizer.Parse("""{"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[]}""", [], []).StateChanges);
    }
}

public class AcceptedConflictTests
{
    [Fact]
    public void Conflicts_RoundTripWithTheirAcceptedNote_AndOldJsonStillReads()
    {
        var conflicts = ChatConflict.ListOf("""[{"description":"Blue eyes","canon":"green","chapter":2}]""");
        Assert.Null(Assert.Single(conflicts).AcceptedNoteId);

        conflicts[0] = conflicts[0] with { AcceptedNoteId = 7 };
        var json = ChatConflict.Json(conflicts);
        Assert.Contains("\"acceptedNoteId\":7", json);
        Assert.Equal(7, Assert.Single(ChatConflict.ListOf(json)).AcceptedNoteId);
        Assert.Empty(ChatConflict.ListOf("not json"));
    }
}

public class RollingStateTests
{
    [Fact]
    public void SummaryParse_ReadsTheStateAfterTheChapter()
    {
        var result = ChapterSummarizer.Parse("""
            {"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[],"stateChanges":[],
             "state":"- Mara is in the citadel, wounded.\n- Tom knows the map is fake."}
            """, ["Mara"], []);

        Assert.Equal("- Mara is in the citadel, wounded.\n- Tom knows the map is fake.", result.State);
        Assert.Equal("", ChapterSummarizer.Parse("""{"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[]}""", [], []).State);
    }

    [Fact]
    public void StatePrompts_CarryTheStateBefore()
    {
        Assert.Equal("", Prompts.Current.StoryStateBlock(2, "  "));
        var block = Prompts.Current.StoryStateBlock(2, "- Mara is wounded.");
        Assert.Contains("after Chapter 2", block);
        Assert.Contains("- Mara is wounded.", block);

        var known = ChapterSummaryKnown.None with { Characters = [new("Mara", "Protagonist", "")] };
        var user = Prompts.Current.ChapterSummaryUser(new Chapter { Number = 3, Title = "T", Content = "Prose." }, known, "- Mara is wounded.");
        Assert.Contains("State before this chapter:", user);
        Assert.Contains("- Mara is wounded.", user);
    }
}

public class PlotThreadPaceTests
{
    private static readonly List<Section> Sections =
    [
        new() { Id = 1, Number = 1, SortOrder = 1 }, new() { Id = 2, Number = 2, SortOrder = 2 },
        new() { Id = 3, Number = 3, SortOrder = 3 }, new() { Id = 4, Number = 4, SortOrder = 4 },
        new() { Id = 5, Number = 5, SortOrder = 5 },
    ];
    private static readonly List<Chapter> Chapters =
    [
        new() { Id = 10, SectionId = 1, SortOrder = 1, Number = 1, Content = "One." },
        new() { Id = 11, SectionId = 2, SortOrder = 2, Number = 2, Content = "Two." },
        new() { Id = 12, SectionId = 3, SortOrder = 3, Number = 3, Content = "Three." },
        new() { Id = 13, SectionId = 4, SortOrder = 4, Number = 4, Content = "Four." },
        new() { Id = 14, SectionId = 5, SortOrder = 5, Number = 5 },
    ];

    [Fact]
    public void Of_CountsSectionsSinceTheThreadLastMoved_UpToTheLastWrittenChapter()
    {
        var quiet = new PlotThread { Id = 1, IntroducedChapterNumber = 1 };
        var moved = new PlotThread { Id = 2, IntroducedChapterNumber = 1, LastAdvancedChapterId = 12 };
        var resolved = new PlotThread { Id = 3, IntroducedChapterNumber = 1, Status = PlotThreadStatus.Resolved };
        var unknown = new PlotThread { Id = 4 };

        var pace = PlotThreadPace.Of([quiet, moved, resolved, unknown], Chapters, Sections);

        Assert.Equal(new ThreadPace(1, 3), pace[1]);
        Assert.True(pace[1].IsDormant);
        Assert.Equal(new ThreadPace(3, 1), pace[2]);
        Assert.False(pace[2].IsDormant);
        Assert.Equal(new ThreadPace(1, null), pace[3]);
        Assert.False(pace[3].IsDormant);
        Assert.Equal(new ThreadPace(null, null), pace[4]);
    }

    [Fact]
    public void Digest_ShowsPayoffAndFlagsQuietThreads()
    {
        var quiet = new PlotThread { Id = 1, Name = "The heir", Description = "Who rules?", Payoff = "Mara takes the throne", IntroducedChapterNumber = 1 };
        var digest = Prompts.Current.BookChatDigest(new Book { Title = "B" }, true, null, [], [quiet], Chapters, [], sections: Sections,
            pace: PlotThreadPace.Of([quiet], Chapters, Sections));

        Assert.Contains("heading for: Mara takes the throne", digest);
        Assert.Contains("last moved in section 1; ⚠ quiet for 3 sections", digest);
        var block = Prompts.Current.OpenThreadsBlock([quiet], PlotThreadPace.Of([quiet], Chapters, Sections));
        Assert.Contains("- The heir (MainPlot): Who rules? — heading for: Mara takes the throne", block);
        Assert.Equal("", Prompts.Current.OpenThreadsBlock([], new Dictionary<int, ThreadPace>()));
    }

    [Fact]
    public void SummaryParse_ReadsAdvancedThreadsAndNewSetups()
    {
        var result = ChapterSummarizer.Parse("""
            {"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[],
             "threadsAdvanced":["the heir","Unknown"],
             "setups":[{"name":"The scar","description":"Mara's scar is never explained."},
                       {"name":"The Heir","description":"Already a thread."},{"name":"Empty","description":""}]}
            """, [], ["The heir"]);

        Assert.Equal(["The heir"], result.ThreadsAdvanced);
        Assert.Equal([new SummarySetup("The scar", "Mara's scar is never explained.")], result.Setups);
        var bare = ChapterSummarizer.Parse("""{"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[]}""", [], []);
        Assert.Empty(bare.ThreadsAdvanced);
        Assert.Empty(bare.Setups);
    }
}

public class CheckerSeverityTests
{
    private static CheckerIssue Issue(string type, string severity) =>
        new(type, "Fix the thing", "", "original text", "new text", Severity: severity);

    [Fact]
    public void SeverityOf_AnythingButMinorIsBlocking()
    {
        Assert.Equal(CheckerIssue.Minor, CheckerIssue.SeverityOf(" Minor "));
        Assert.Equal(CheckerIssue.Blocking, CheckerIssue.SeverityOf(null));
        Assert.Equal(CheckerIssue.Blocking, CheckerIssue.SeverityOf("major"));
        Assert.False(new CheckerIssue("continuity", "", "", "", "").IsMinor);
    }

    [Fact]
    public void AutoApplied_KeepsBlockingIssuesAndAllGrammar()
    {
        var result = new CheckerResult(true,
            [Issue("continuity", "blocking"), Issue("continuity", "minor"), Issue("grammar", "minor"), Issue("style", "minor"), Issue("rewrite", "blocking")],
            "S.");

        var applied = EditorAgent.AutoApplied(result);

        Assert.Equal(["continuity", "grammar", "rewrite"], applied.Issues.Select(i => i.Type));
        Assert.Equal(5, result.Issues.Length);
    }

    [Fact]
    public void MinorIssues_AreMarkedInTheReportAndTheirFixCards()
    {
        var report = ContinuityCheckerAgent.FormatCheckerReport(new CheckerResult(true, [Issue("style", "minor"), Issue("continuity", "blocking")], ""));
        Assert.Contains("(minor): Fix the thing", report);
        Assert.Single(report.Split('\n'), l => l.Contains("(minor)"));

        Assert.Equal("Minor: Fix the thing", ProposalExecutor.PatchLabel(Issue("style", "minor")));
        Assert.Equal("Fix the thing", ProposalExecutor.PatchLabel(Issue("style", "blocking")));
    }
}
