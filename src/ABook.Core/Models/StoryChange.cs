using System.Text.Json.Serialization;

namespace ABook.Core.Models;

/// <summary>
/// A lasting change to a character or a location from a chapter on: what is true of it from then on (she lost her
/// left hand; the bridge is down; he no longer trusts his brother). The card keeps how the subject starts; changes
/// describe later states, so a chapter before the change showing the old state is not a contradiction.
/// Exactly one of <see cref="CharacterCardId"/> and <see cref="LocationCardId"/> is set.
/// </summary>
public class StoryChange
{
    public int Id { get; set; }
    public int BookId { get; set; }
    public int? CharacterCardId { get; set; }
    public int? LocationCardId { get; set; }
    /// <summary>The chapter the change happens in; it holds from there on (by the chapter's place, so it follows moves).</summary>
    public int FromChapterId { get; set; }
    /// <summary>What is true from that chapter on.</summary>
    public string Description { get; set; } = string.Empty;
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [JsonIgnore] public Book Book { get; set; } = null!;
    [JsonIgnore] public CharacterCard? CharacterCard { get; set; }
    [JsonIgnore] public LocationCard? LocationCard { get; set; }
    [JsonIgnore] public Chapter FromChapter { get; set; } = null!;
}

/// <summary>A change as the prompts show it: its subject's name, the chapter it holds from and the number the chat uses (T1, T2 …).</summary>
public sealed record StoryChangeLine(int Id, int Number, string Subject, bool IsLocation, int FromChapterNumber, string Description);

public static class StoryChanges
{
    /// <summary>
    /// The active changes of live subjects, in book order (by their chapter's place), numbered T1, T2 … as the chat
    /// refers to them. Changes whose chapter, character or location is gone or archived are left out.
    /// </summary>
    public static IReadOnlyList<StoryChangeLine> Lines(
        IEnumerable<StoryChange> changes, IEnumerable<Chapter> chapters,
        IEnumerable<CharacterCard> characters, IEnumerable<LocationCard> locations)
    {
        var chapterById = chapters.Where(c => !c.IsArchived).ToDictionary(c => c.Id);
        var characterNames = characters.Where(c => !c.IsArchived).ToDictionary(c => c.Id, c => c.Name);
        var locationNames = locations.Where(l => !l.IsArchived).ToDictionary(l => l.Id, l => l.Name);
        var lines = new List<(int Place, StoryChange Change, string Subject, bool IsLocation, int Number)>();
        foreach (var c in changes)
        {
            if (c.IsArchived || !chapterById.TryGetValue(c.FromChapterId, out var chapter)) continue;
            if (c.CharacterCardId is int ch && characterNames.TryGetValue(ch, out var name))
                lines.Add((chapter.SortOrder, c, name, false, chapter.Number));
            else if (c.LocationCardId is int loc && locationNames.TryGetValue(loc, out var place))
                lines.Add((chapter.SortOrder, c, place, true, chapter.Number));
        }
        return lines.OrderBy(l => l.Place).ThenBy(l => l.Change.Id)
            .Select((l, i) => new StoryChangeLine(l.Change.Id, i + 1, l.Subject, l.IsLocation, l.Number, l.Change.Description.Trim()))
            .ToList();
    }

    /// <summary>
    /// The changes in effect at a chapter — from it or an earlier one — for the given subjects (all when null).
    /// </summary>
    public static IReadOnlyList<StoryChangeLine> InEffectAt(
        IReadOnlyList<StoryChangeLine> lines, int chapterNumber, IEnumerable<string>? subjects = null)
    {
        var names = subjects?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return lines.Where(l => l.FromChapterNumber <= chapterNumber && (names is null || names.Contains(l.Subject))).ToList();
    }
}
