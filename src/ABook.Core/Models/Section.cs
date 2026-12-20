using System.Text.Json.Serialization;

namespace ABook.Core.Models;

/// <summary>
/// A part of the book's plan spanning one or more chapters. Planning works in sections; a new section has one chapter.
/// It has a chapter's plan fields but no prose — its chapters hold that. The section leads: a new
/// section and its chapter start with the same plan, and editing the plan of a section with a single active chapter
/// changes that chapter's too while the two are the same. A chapter's edits never change its section, so a section and
/// its chapter can have different titles and plans. Once it has several chapters, its plan is the overall plan and each
/// chapter has its own detailed one.
/// </summary>
public class Section
{
    public int Id { get; set; }
    public int BookId { get; set; }
    /// <summary>1..N over the active sections in order; an archived section keeps the number it last had.</summary>
    public int Number { get; set; }
    /// <summary>Place among the book's sections, archived ones included. 1..N, dense.</summary>
    public int SortOrder { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Outline { get; set; } = string.Empty;
    public string PovCharacter { get; set; } = string.Empty;
    public string CharactersInvolvedJson { get; set; } = "[]";
    public string PlotThreadsJson { get; set; } = "[]";
    public string ForeshadowingNotes { get; set; } = string.Empty;
    public string PayoffNotes { get; set; } = string.Empty;
    /// <summary>The brief of the section (see <see cref="Chapter.MustInclude"/>); a breakdown shares it out among its chapters.</summary>
    public string MustInclude { get; set; } = string.Empty;
    public string InnerLine { get; set; } = string.Empty;
    public string KeepOut { get; set; } = string.Empty;
    /// <summary>When the section starts in the story (<see cref="StoryDates"/>).</summary>
    public string StoryDate { get; set; } = string.Empty;
    /// <summary>
    /// How many chapters the planner expects the section to need (1 by default). In an Autonomous run a section planned
    /// for more than one chapter is broken down into chapters before it is written.
    /// </summary>
    public int PlannedChapters { get; set; } = 1;

    /// <summary>
    /// The most chapters a section is recommended to be planned for or broken down into. Not a limit: any number from 1
    /// up is accepted; the planner and the author are only advised to stay within it.
    /// </summary>
    public const int RecommendedMaxChapters = 10;
    /// <summary>True when none of its chapters is active — kept by the repository, never set on its own.</summary>
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [JsonIgnore] public Book Book { get; set; } = null!;
    [JsonIgnore] public ICollection<Chapter> Chapters { get; set; } = new List<Chapter>();

    /// <summary>The plan fields a section shares with a chapter (and passes to its only chapter while they are the same).</summary>
    public static readonly string[] PlanFields =
    [
        nameof(Title), nameof(Outline), nameof(PovCharacter), nameof(CharactersInvolvedJson), nameof(PlotThreadsJson),
        nameof(ForeshadowingNotes), nameof(PayoffNotes), nameof(MustInclude), nameof(InnerLine), nameof(KeepOut), nameof(StoryDate),
    ];

    /// <summary>True when the section's plan fields equal the chapter's.</summary>
    public bool HasPlanOf(Chapter c) =>
        Title == c.Title && Outline == c.Outline && PovCharacter == c.PovCharacter
        && CharactersInvolvedJson == c.CharactersInvolvedJson && PlotThreadsJson == c.PlotThreadsJson
        && ForeshadowingNotes == c.ForeshadowingNotes && PayoffNotes == c.PayoffNotes
        && MustInclude == c.MustInclude && InnerLine == c.InnerLine && KeepOut == c.KeepOut && StoryDate == c.StoryDate;

    /// <summary>Copies the plan fields from a chapter; true when anything changed.</summary>
    public bool CopyPlanFrom(Chapter c)
    {
        if (HasPlanOf(c)) return false;
        Title = c.Title;
        Outline = c.Outline;
        PovCharacter = c.PovCharacter;
        CharactersInvolvedJson = c.CharactersInvolvedJson;
        PlotThreadsJson = c.PlotThreadsJson;
        ForeshadowingNotes = c.ForeshadowingNotes;
        PayoffNotes = c.PayoffNotes;
        MustInclude = c.MustInclude;
        InnerLine = c.InnerLine;
        KeepOut = c.KeepOut;
        StoryDate = c.StoryDate;
        return true;
    }
}
