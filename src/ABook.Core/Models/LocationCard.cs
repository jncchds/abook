using System.Text.Json.Serialization;

namespace ABook.Core.Models;

/// <summary>
/// A place of the story, kept like a character card: what it is and looks like, and its own rules — what always
/// holds there (one way in, no magic within its walls, the bridge is out after dark). The world's global rules stay in
/// the Story Bible; a location's rules hold only where the scene takes place. Matched to chapters by name.
/// </summary>
public class LocationCard
{
    public int Id { get; set; }
    public int BookId { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>What the place is and looks like: layout, size, atmosphere, who lives or works there.</summary>
    public string Description { get; set; } = string.Empty;
    /// <summary>What always holds in this place — the writer must never break it, the checker reports breaking it.</summary>
    public string Rules { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [JsonIgnore] public Book Book { get; set; } = null!;
}
