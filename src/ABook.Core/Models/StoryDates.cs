using System.Text.RegularExpressions;

namespace ABook.Core.Models;

/// <summary>
/// Dates inside the story, as precise as the author knows them: "2011", "2011-09" or "2011-09-14". Used for
/// <see cref="Chapter.StoryDate"/> and <see cref="CharacterCard.BirthDate"/>, from which ages are worked out — never
/// by the model. Any other text is kept and shown, but no age can be calculated from it.
/// </summary>
public static partial class StoryDates
{
    [GeneratedRegex(@"^\s*(\d{1,4})(?:-(\d{1,2}))?(?:-(\d{1,2}))?\s*$")]
    private static partial Regex Pattern();

    [GeneratedRegex(@"^\W*(\d{4}(?:-\d{1,2}){0,2})\W*$")]
    private static partial Regex Wrapped();

    /// <summary>A date as a model wrote it: stray brackets, quotes and commas around it are dropped; other text stays as it is.</summary>
    public static string Clean(string? text)
    {
        var t = (text ?? "").Trim();
        return Range(t) is null && Wrapped().Match(t) is { Success: true } m && Range(m.Groups[1].Value) is not null ? m.Groups[1].Value : t;
    }

    /// <summary>The first and last day the text can mean; null when it is not a date in the known form.</summary>
    public static (DateOnly First, DateOnly Last)? Range(string? text)
    {
        if (text is null || Pattern().Match(text) is not { Success: true } m) return null;
        var year = int.Parse(m.Groups[1].Value);
        if (year < 1) return null;
        if (!m.Groups[2].Success) return (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
        var month = int.Parse(m.Groups[2].Value);
        if (month is < 1 or > 12) return null;
        var days = DateTime.DaysInMonth(year, month);
        if (!m.Groups[3].Success) return (new DateOnly(year, month, 1), new DateOnly(year, month, days));
        var day = int.Parse(m.Groups[3].Value);
        if (day < 1 || day > days) return null;
        return (new DateOnly(year, month, day), new DateOnly(year, month, day));
    }

    /// <summary>
    /// The age of someone born at <paramref name="birth"/> on <paramref name="date"/>: "16", or "15–16" when the dates are
    /// not precise enough to tell. Null when either is missing or not a date, or the date is before the birth.
    /// </summary>
    public static string? Age(string? birth, string? date)
    {
        if (Range(birth) is not { } b || Range(date) is not { } d || d.Last < b.First) return null;
        var youngest = Math.Max(0, Years(b.Last, d.First));
        var oldest = Years(b.First, d.Last);
        return youngest == oldest ? $"{oldest}" : $"{youngest}–{oldest}";
    }

    private static int Years(DateOnly from, DateOnly to) =>
        to.Year - from.Year - ((to.Month, to.Day).CompareTo((from.Month, from.Day)) < 0 ? 1 : 0);

    /// <summary>
    /// The ages of the characters with a birth date at <paramref name="storyDate"/>, in the given order; empty when the
    /// chapter's date is not known.
    /// </summary>
    public static IReadOnlyList<(string Name, string Age)> Ages(IEnumerable<CharacterCard> characters, string? storyDate) =>
        characters.Select(c => (c.Name, Age: Age(c.BirthDate, storyDate)))
            .Where(x => x.Age is not null).Select(x => (x.Name, x.Age!)).ToList();
}
