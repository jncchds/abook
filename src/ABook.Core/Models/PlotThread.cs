using System.Text.Json.Serialization;

namespace ABook.Core.Models;

public class PlotThread
{
    public int Id { get; set; }
    public int BookId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public PlotThreadType Type { get; set; } = PlotThreadType.MainPlot;
    public int? IntroducedChapterNumber { get; set; }
    public int? ResolvedChapterNumber { get; set; }
    public PlotThreadStatus Status { get; set; } = PlotThreadStatus.Active;
    /// <summary>Where the thread is heading — the end state it builds toward, with no fixed section.</summary>
    public string Payoff { get; set; } = string.Empty;
    /// <summary>The last chapter that moved the thread forward (by the summarizer); null = not since it was introduced.</summary>
    public int? LastAdvancedChapterId { get; set; }
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [JsonIgnore] public Book Book { get; set; } = null!;
}
