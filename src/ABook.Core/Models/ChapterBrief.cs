namespace ABook.Core.Models;

/// <summary>
/// The "must include" list of a chapter's or section's brief: one agreed detail per line. Kept as plain text so the
/// author can edit it anywhere; read through <see cref="Items"/>.
/// </summary>
public static class ChapterBrief
{
    /// <summary>The details, one per line, without the bullet or number a line may start with.</summary>
    public static IReadOnlyList<string> Items(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Bare).Where(l => l.Length > 0).ToList();

    /// <summary>The list with <paramref name="added"/>'s items at its end; ones it already has are not repeated.</summary>
    public static string Append(string? text, string added)
    {
        var items = Items(text).ToList();
        foreach (var item in Items(added))
            if (!items.Contains(item, StringComparer.OrdinalIgnoreCase)) items.Add(item);
        return Text(items);
    }

    /// <summary>The list without <paramref name="removed"/>'s items (compared without case); the rest keep their order.</summary>
    public static string Without(string? text, string removed)
    {
        var gone = Items(removed).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Text(Items(text).Where(i => !gone.Contains(i)));
    }

    /// <summary>The items of <paramref name="whole"/> that no list of <paramref name="parts"/> has.</summary>
    public static IReadOnlyList<string> Unplaced(string? whole, IEnumerable<string> parts)
    {
        var placed = parts.SelectMany(Items).Select(Key).ToList();
        return Items(whole).Where(i => !placed.Any(p => p.Contains(Key(i)))).ToList();
    }

    public static string Text(IEnumerable<string> items) => string.Join("\n", items.Select(i => $"- {i}"));

    private static string Bare(string line)
    {
        var l = line.TrimStart('-', '*', '•', ' ', '\t');
        var digits = l.TakeWhile(char.IsAsciiDigit).Count();
        // "3. " or "3) " is a list number; "3 days later" is text.
        return (digits is > 0 and < 3 && l.Length > digits + 1 && l[digits] is '.' or ')' && l[digits + 1] == ' '
            ? l[(digits + 1)..] : l).Trim();
    }

    /// <summary>Letters and digits only, so a changed quote mark or full stop does not hide a match.</summary>
    private static string Key(string item) => new(item.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
