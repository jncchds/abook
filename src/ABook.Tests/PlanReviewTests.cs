using ABook.Agents;
using ABook.Core.Models;

namespace ABook.Tests;

/// <summary>The review of the whole plan before writing: reading its answer and changing only what it points at.</summary>
public class PlanReviewTests
{
    [Fact]
    public void Parse_ReadsIssues_AndTreatsChapterZeroOrNullAsTheWholePlan()
    {
        var issues = ContinuityCheckerAgent.ParsePlanReview("""
            {"issues":[{"chapter":2,"problem":"Too sudden.","originalText":"She loves him.","replacementText":"She begins to like him."},
                       {"chapter":null,"problem":"The ring never returns.","originalText":"","replacementText":""},
                       {"chapter":3,"problem":"","originalText":"","replacementText":"x"}]}
            """);
        Assert.Equal([2, null], issues.Select(i => i.Chapter));
        Assert.Empty(ContinuityCheckerAgent.ParsePlanReview("""{"issues":[]}"""));
        Assert.Throws<FormatException>(() => ContinuityCheckerAgent.ParsePlanReview("{}"));
    }

    [Fact]
    public void Fixes_ReplaceOrAdd_AndNeverDropTheRestOfTheOutline()
    {
        PlanIssue replace = new(1, "a", "She loves him.", "She begins to like him.");
        PlanIssue add = new(1, "b", "", "She finds the ring.");
        PlanIssue notThere = new(1, "c", "He leaves town.", "He stays.");
        PlanIssue cut = new(1, "d", "It rains.", "");

        var (outline, applied) = ContinuityCheckerAgent.ApplyPlanFixes("They meet. She loves him. It rains.", [replace, add, notThere, cut]);

        Assert.Equal("They meet. She begins to like him. It rains.\n\nShe finds the ring.", outline);
        Assert.Equal([replace, add], applied);
    }

    [Fact]
    public void Prompt_ShowsEveryOutlineWithItsBriefAndDate()
    {
        var text = Prompts.Current.PlanReviewUser(
            [new Chapter { Number = 1, Title = "A", Outline = "They meet.", MustInclude = "- The scarf", StoryDate = "2011-09" },
             new Chapter { Number = 2, Title = "B", Outline = "They part." }], "CANON");
        Assert.StartsWith("CANON", text);
        foreach (var part in new[] { "They meet.", "The scarf", "2011-09", "They part." }) Assert.Contains(part, text);
    }

    [Fact]
    public void Books_AreReviewedUnlessTurnedOff() => Assert.True(new Book().PlanReviewEnabled);
}
