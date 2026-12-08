using ABook.Agents;
using ABook.Core.Models;

namespace ABook.Tests;

public class ChapterSummaryTests
{
    [Fact]
    public void Parse_KeepsSummaryAndFacts_DropsKnownCharactersAndUnknownThreads()
    {
        const string raw = """
            {"summary":"Mara steals the map.","facts":["Mara has green eyes", " "],
             "newCharacters":[{"name":"Mara","role":"Protagonist","description":"x"},
                              {"name":"Tobin","role":"minor","description":"A ferryman."}],
             "threadChanges":[{"name":"the map","status":"resolved","note":"Found."},
                              {"name":"Invented","status":"Active","note":"?"}]}
            """;

        var result = ChapterSummarizer.Parse(raw, ["mara"], ["The Map"]);

        Assert.Equal("Mara steals the map.\nEstablished facts:\n- Mara has green eyes", result.Summary);
        var tobin = Assert.Single(result.NewCharacters);
        Assert.Equal(("Tobin", CharacterRole.Minor), (tobin.Name, tobin.Role));
        var thread = Assert.Single(result.ThreadChanges);
        Assert.Equal(("The Map", PlotThreadStatus.Resolved), (thread.Name, thread.Status));
    }

    [Fact]
    public void Parse_DropsCharactersKnownUnderAnotherFormOfTheName()
    {
        const string raw = """
            {"summary":"S.","facts":[],
             "newCharacters":[{"name":"Mara","role":"Minor","description":"x"},
                              {"name":"Captain Ilya Voss","role":"Minor","description":"x"},
                              {"name":"Erik Voss","role":"Minor","description":"Her brother."}],
             "threadChanges":[]}
            """;

        var result = ChapterSummarizer.Parse(raw, ["Mara Voss", "Captain Voss"], []);

        Assert.Equal(["Erik Voss"], result.NewCharacters.Select(c => c.Name));
    }

    [Theory]
    [InlineData("Mara", "Mara Voss", true)]
    [InlineData("mara voss", "Mara Voss", true)]
    [InlineData("Captain Voss", "Captain Ilya Voss", true)]
    [InlineData("Erik Voss", "Mara Voss", false)]
    [InlineData("Tobin", "Mara", false)]
    [InlineData("", "Mara", false)]
    public void SameName_MatchesWhenOneNameIsPartOfTheOther(string a, string b, bool same) =>
        Assert.Equal(same, ChapterSummarizer.SameName(a, b));

    [Fact]
    public void Parse_DropsSetupsAlreadySuggested_AndReadsDroppedChangesOfThisChapterOnly()
    {
        const string raw = """
            {"summary":"S.","facts":[],"newCharacters":[],"threadChanges":[],
             "setups":[{"name":"The scar","description":"x"},{"name":"The promise","description":"y"}],
             "dropChanges":["T2","t2","5",3]}
            """;
        StoryChangeLine[] here = [new(10, 2, "Mara", false, 4, "Lost her hand."), new(11, 3, "Tom", false, 4, "Left.")];

        var result = ChapterSummarizer.Parse(raw, [], [], [], ["the scar"], here);

        Assert.Equal(["The promise"], result.Setups.Select(s => s.Name));
        Assert.Equal([2, 3], result.DroppedChanges.Select(c => c.Number));
    }

    [Fact]
    public void SummaryUser_ListsWhatIsKnownWithDetails_AndMarksSuggestions()
    {
        var known = new ChapterSummaryKnown(
            [new("Mara Voss", "Protagonist", "A thief."), new("Tobin", "Minor", "A ferryman.", Suggested: true)],
            [new("The map", "Resolved", "")],
            ["The Citadel"],
            [new(10, 1, "Mara", false, 2, "Lost her hand.")],
            [new("Tom", "2", "Left the guild.", Suggested: true)]);

        var user = Prompts.Current.ChapterSummaryUser(new Chapter { Number = 2, Title = "T", Content = "Prose." }, known);

        Assert.Contains("- Mara Voss (Protagonist) — A thief.", user);
        Assert.Contains("- Tobin (Minor) — A ferryman. (suggested", user);
        Assert.Contains("- The map (Resolved)", user);
        Assert.Contains("- T1. Mara — from chapter 2: Lost her hand.", user);
        Assert.Contains("- Tom — from chapter 2: Left the guild. (suggested", user);
    }

    [Fact]
    public void Brief_KeepsShortTextAndCutsLongTextAtAWord()
    {
        Assert.Equal("A thief from the docks.", ChapterSummarizer.Brief("A thief\nfrom the docks."));
        var cut = ChapterSummarizer.Brief(string.Join(' ', Enumerable.Repeat("word", 60)), 30);
        Assert.True(cut.Length <= 31);
        Assert.EndsWith("word…", cut);
    }

    [Fact]
    public void Parse_WithoutSummary_Throws()
    {
        Assert.Throws<FormatException>(() =>
            ChapterSummarizer.Parse("""{"summary":"","facts":[],"newCharacters":[],"threadChanges":[]}""", [], []));
    }

    [Fact]
    public void Gist_PrefersTheSummaryOnOneLine_OverTheOutline()
    {
        Assert.Equal("Planned.", PromptTemplates.Gist(new Chapter { Outline = "Planned." }));
        Assert.Equal("Happened. Established facts: - A",
            PromptTemplates.Gist(new Chapter { Outline = "Planned.", Summary = "Happened.\nEstablished facts:\n- A" }));
    }

    [Fact]
    public void ChapterCount_ZeroIsOpenEnded()
    {
        Assert.Equal("open-ended", Prompts.Current.ChapterCount(new Book { TargetChapterCount = 0 }));
        Assert.Equal("12", Prompts.Current.ChapterCount(new Book { TargetChapterCount = 12 }));
    }

    [Fact]
    public void WriterSystem_NeverStatesAChapterTotal()
    {
        // The target counts sections, and a section may have several chapters: no "4 of 9".
        var chapter = new Chapter { Number = 4, Title = "Ash" };
        Assert.Contains("Current chapter: 4 — \"Ash\"",
            Prompts.Current.WriterSystem("base", new Book { TargetChapterCount = 0 }, chapter, "", ""));
        Assert.Contains("Current chapter: 4 — \"Ash\"",
            Prompts.Current.WriterSystem("base", new Book { TargetChapterCount = 9 }, chapter, "", ""));
    }
}
