namespace ABook.Core.Models;

/// <summary>
/// Which chapters a <see cref="Clarification"/> applies to. Its range is two chapter ids, so it follows chapters as they
/// move: a chapter applies when it stands (by <see cref="Chapter.SortOrder"/>) between the first and the last chapter of
/// the range. A bound whose chapter is gone is open on that side. Pure — callers pass the book's chapters, archived ones
/// included when a bound may be archived.
/// </summary>
public static class ClarificationScope
{
    /// <summary>No range: the whole book.</summary>
    public static bool IsWholeBook(Clarification c) => c.FromChapterId is null && c.ToChapterId is null;

    /// <summary>Whether <paramref name="c"/> applies while <paramref name="chapter"/> is worked on.</summary>
    public static bool Applies(Clarification c, Chapter chapter, IReadOnlyList<Chapter> chapters)
    {
        if (IsWholeBook(c)) return true;
        var at = chapter.SortOrder;
        var from = c.FromChapterId is int f && Find(chapters, f) is { } first ? first.SortOrder : (int?)null;
        var to = c.ToChapterId is int t && Find(chapters, t) is { } last ? last.SortOrder : (int?)null;
        return (from is null || at >= from) && (to is null || at <= to);
    }

    /// <summary>
    /// The scoped clarifications whose range ends right before or starts right after the place of
    /// <paramref name="inserted"/> — a chapter just inserted next to the range, outside it — with the bound to move to
    /// take it in. Chapters inserted inside a range are already in it.
    /// </summary>
    public static IReadOnlyList<(Clarification Clarification, bool ExtendEnd)> AdjacentTo(
        Chapter inserted, IReadOnlyList<Chapter> chapters, IEnumerable<Clarification> clarifications)
    {
        var active = chapters.Where(c => !c.IsArchived).OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToList();
        var index = active.FindIndex(c => c.Id == inserted.Id);
        if (index < 0) return [];
        var before = index > 0 ? active[index - 1].Id : (int?)null;
        var after = index < active.Count - 1 ? active[index + 1].Id : (int?)null;
        var result = new List<(Clarification, bool)>();
        foreach (var c in clarifications.Where(c => !c.IsArchived && !IsWholeBook(c)))
        {
            if (before is int b && c.ToChapterId == b) result.Add((c, true));
            else if (after is int a && c.FromChapterId == a) result.Add((c, false));
        }
        return result;
    }

    private static Chapter? Find(IReadOnlyList<Chapter> chapters, int id) => chapters.FirstOrDefault(c => c.Id == id);

}
