namespace ABook.Core.Models;

/// <summary>
/// Planning data of one ancestor of a continuation book, used to give the agents the
/// established facts of the earlier books. Collections exclude archived items.
/// </summary>
public sealed record AncestorBookContext(
    Book Book,
    StoryBible? Bible,
    IReadOnlyList<CharacterCard> Characters,
    IReadOnlyList<PlotThread> PlotThreads,
    IReadOnlyList<Chapter> Chapters,
    bool IsDirectParent,
    IReadOnlyList<StoryChangeLine>? Changes = null)
{
    /// <summary>The lasting changes to characters and places over the book: the cards only tell how they started.</summary>
    public IReadOnlyList<StoryChangeLine> Changes { get; init; } = Changes ?? [];

    /// <summary>The last written chapter, whose prose ends the book; null when nothing is written.</summary>
    public Chapter? LastWritten => ChapterOrdering.InOrder(Chapters.Where(ChapterOrdering.IsWritten)).LastOrDefault();

    /// <summary>The last written chapter with a recorded state: how the book ended.</summary>
    public Chapter? LastState => ChapterOrdering.InOrder(Chapters.Where(ChapterOrdering.IsWritten))
        .LastOrDefault(c => c.StateAfter.Length + c.InnerAfter.Length + c.RelationshipsAfter.Length > 0);
}
