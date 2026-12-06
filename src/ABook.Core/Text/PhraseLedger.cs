using System.Text.RegularExpressions;

namespace ABook.Core.Text;

/// <summary>A wording the book keeps using: the words (lower-cased), how often it occurs and in how many chapters.</summary>
public sealed record RepeatedPhrase(string Phrase, int Count, int Chapters);

/// <summary>A chapter's first and last sentence, so the next one can start and end differently.</summary>
public sealed record ChapterEdges(int Number, string First, string Last);

/// <summary>
/// Finds the wordings a book repeats across its chapters by counting word sequences — no LLM and no embeddings, so it
/// sees the exact wording a semantic search misses. Each chapter is written in a prompt of its own, so the writer
/// cannot know what earlier chapters already said this way; this list tells it. Language-agnostic: a phrase counts
/// only when at least two of its words have four letters or more, which leaves out runs of function words
/// ("and then he") in any language.
/// </summary>
public static partial class PhraseLedger
{
    public const int MinWords = 3;
    public const int MaxWords = 6;

    [GeneratedRegex(@"\p{L}+(?:['’]\p{L}+)*")]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"(?<=[.!?…])[""”»)]*\s+")]
    private static partial Regex SentenceEndRegex();

    /// <summary>The words of a text, lower-cased, apostrophes folded.</summary>
    public static List<string> Words(string? text) =>
        string.IsNullOrEmpty(text) ? []
        : WordRegex().Matches(text).Select(m => m.Value.Replace('’', '\'').ToLowerInvariant()).ToList();

    /// <summary>
    /// The phrases of <paramref name="chapters"/> (id, prose) used at least <paramref name="minCount"/> times in at
    /// least <paramref name="minChapters"/> chapters, most repeated first (count, then length). A shorter phrase inside
    /// a longer one is left out unless it is also used on its own more often.
    /// </summary>
    public static IReadOnlyList<RepeatedPhrase> Find(IEnumerable<(int ChapterId, string Text)> chapters,
        int minCount = 3, int minChapters = 2, int max = 40)
    {
        var counts = new Dictionary<string, (int Count, HashSet<int> Chapters)>();
        foreach (var (id, text) in chapters)
        {
            var words = Words(text);
            for (var n = MinWords; n <= MaxWords; n++)
                for (var i = 0; i + n <= words.Count; i++)
                {
                    var slice = words.GetRange(i, n);
                    if (slice.Count(w => w.Length >= 4) < 2) continue;
                    var key = string.Join(' ', slice);
                    if (!counts.TryGetValue(key, out var entry)) counts[key] = entry = (0, []);
                    entry.Chapters.Add(id);
                    counts[key] = (entry.Count + 1, entry.Chapters);
                }
        }

        var candidates = counts
            .Where(kv => kv.Value.Count >= minCount && kv.Value.Chapters.Count >= minChapters)
            .Select(kv => new RepeatedPhrase(kv.Key, kv.Value.Count, kv.Value.Chapters.Count))
            .OrderByDescending(p => p.Phrase.Count(c => c == ' '))   // longest first
            .ThenByDescending(p => p.Count)
            .ToList();

        var kept = new List<RepeatedPhrase>();
        foreach (var p in candidates)
        {
            // Inside a phrase already kept, and not used much more on its own: the longer one says it.
            if (kept.Any(k => Contains(k.Phrase, p.Phrase) && p.Count <= k.Count + 1)) continue;
            kept.Add(p);
        }
        return kept.OrderByDescending(p => p.Count).ThenByDescending(p => p.Phrase.Length).Take(max).ToList();
    }

    /// <summary>The phrases of <paramref name="ledger"/> that occur in <paramref name="text"/>.</summary>
    public static IReadOnlyList<RepeatedPhrase> In(string? text, IEnumerable<RepeatedPhrase> ledger)
    {
        var words = $" {string.Join(' ', Words(text))} ";
        return ledger.Where(p => words.Contains($" {p.Phrase} ", StringComparison.Ordinal)).ToList();
    }

    /// <summary>The first and last sentence of a chapter's prose (headings and blank lines skipped), each cut to 200 characters.</summary>
    public static ChapterEdges Edges(int number, string? text)
    {
        var paragraphs = ParagraphAnchors.Split(text).Where(p => !p.TrimStart().StartsWith('#')).ToList();
        if (paragraphs.Count == 0) return new ChapterEdges(number, "", "");
        var first = SentenceEndRegex().Split(paragraphs[0].Trim()).FirstOrDefault() ?? "";
        var last = SentenceEndRegex().Split(paragraphs[^1].Trim()).LastOrDefault(s => s.Trim().Length > 0) ?? "";
        return new ChapterEdges(number, Cut(first), Cut(last));
    }

    private static bool Contains(string longer, string shorter) =>
        $" {longer} ".Contains($" {shorter} ", StringComparison.Ordinal);

    private static string Cut(string s)
    {
        s = s.Replace('\n', ' ').Trim();
        return s.Length <= 200 ? s : s[..200].TrimEnd() + "…";
    }
}
