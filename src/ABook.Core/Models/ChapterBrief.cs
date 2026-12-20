namespace ABook.Core.Models;

/// <summary>One agreed detail. <paramref name="Planned"/>: the planner's idea, not the author's.</summary>
public sealed record BriefItem(string Text, bool Planned = false);

/// <summary>
/// The "must include" list of a chapter's or section's brief: one agreed detail per line. Kept as plain text so the
/// author can edit it anywhere; read through <see cref="Items"/> / <see cref="Lines"/>. A line starting with "~ " is the
/// planner's idea; every other line is the author's (typed, or agreed in the book chat), and the checker is stricter on those.
/// </summary>
public static class ChapterBrief
{
    /// <summary>The details, one per line, without the bullet, number or mark a line may start with.</summary>
    public static IReadOnlyList<string> Items(string? text) => Lines(text).Select(l => l.Text).ToList();

    /// <summary>The details with whose they are.</summary>
    public static IReadOnlyList<BriefItem> Lines(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Parse).Where(l => l.Text.Length > 0).ToList();

    /// <summary>The list as it is stored: one bullet per detail, the planner's marked.</summary>
    public static string Clean(string? text) => Text(Lines(text));

    /// <summary>
    /// The list with <paramref name="added"/>'s details at its end; ones it already has are not repeated, but one of the
    /// planner's the author now gives becomes the author's.
    /// </summary>
    public static string Append(string? text, string added)
    {
        var items = Lines(text).ToList();
        foreach (var item in Lines(added))
        {
            var known = items.FindIndex(i => Same(i, item));
            if (known < 0) items.Add(item);
            else if (!item.Planned) items[known] = items[known] with { Planned = false };
        }
        return Text(items);
    }

    /// <summary>The list without <paramref name="removed"/>'s details (compared without case); the rest keep their order.</summary>
    public static string Without(string? text, string removed)
    {
        var gone = Items(removed).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Text(Lines(text).Where(i => !gone.Contains(i.Text)));
    }

    /// <summary>The details of <paramref name="whole"/> that no list of <paramref name="parts"/> has.</summary>
    public static IReadOnlyList<BriefItem> Unplaced(string? whole, IEnumerable<string> parts)
    {
        var placed = parts.SelectMany(Items).Select(Key).ToList();
        return Lines(whole).Where(i => !placed.Any(p => p.Contains(Key(i.Text)))).ToList();
    }

    /// <summary>
    /// A list the planner wrote: its details are the planner's, except those that carry one of the author's in
    /// <paramref name="before"/>, which stay the author's.
    /// </summary>
    public static string FromPlanner(string? text, string? before = null)
    {
        var authors = Lines(before).Where(i => !i.Planned).Select(i => Key(i.Text)).Where(k => k.Length > 0).ToList();
        return Text(Lines(text).Select(i => i with { Planned = !authors.Any(Key(i.Text).Contains) }));
    }

    /// <summary>
    /// A list the book chat wrote back in full: it sees the details without their marks, so the ones of the planner it
    /// only repeated stay the planner's.
    /// </summary>
    public static string KeepMarks(string? text, string? before)
    {
        var planned = Lines(before).Where(i => i.Planned).Select(i => Key(i.Text)).ToHashSet();
        return Text(Lines(text).Select(i => planned.Contains(Key(i.Text)) ? i with { Planned = true } : i));
    }

    public static string Text(IEnumerable<string> items) => Text(items.Select(i => new BriefItem(i)));

    public static string Text(IEnumerable<BriefItem> items) => string.Join("\n", items.Select(i => $"{(i.Planned ? '~' : '-')} {i.Text}"));

    private static bool Same(BriefItem a, BriefItem b) => a.Text.Equals(b.Text, StringComparison.OrdinalIgnoreCase);

    /// <summary>"~3 days" is text; "~ three days" (also behind a bullet) is a detail of the planner's.</summary>
    private static BriefItem Parse(string line)
    {
        var l = line.TrimStart('-', '*', '•', ' ', '\t');
        return l.StartsWith("~ ") ? new(Bare(l[2..]), true) : new(Bare(l));
    }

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
