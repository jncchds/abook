namespace ABook.Core.Localization;

/// <summary>
/// A language abook speaks: its UI can be shown in it and its agents' prompts are written in it.
/// <paramref name="Code"/> is the ISO 639-1 code (the UI locale file and the prompt set use it).
/// <paramref name="Names"/> is the language's name written in every supported language, keyed by that language's
/// code (e.g. German: en "German", uk "Німецька", ru "Немецкий", pl "Niemiecki", de "Deutsch"); a book's free-form
/// language is recognised in any of them. <paramref name="Aliases"/> are further spellings it is recognised by.
/// </summary>
public sealed record SupportedLanguage(string Code, IReadOnlyDictionary<string, string> Names, IReadOnlyList<string> Aliases)
{
    public string EnglishName => Names["en"];
    public string NativeName => Names[Code];

    /// <summary>This language's name written in <paramref name="inLanguage"/> (English when that one is not supported).</summary>
    public string NameIn(SupportedLanguage? inLanguage) =>
        inLanguage is not null && Names.TryGetValue(inLanguage.Code, out var name) ? name : EnglishName;
}

/// <summary>
/// The languages abook supports. To add one: add an entry here (with its name in every language, and add its own
/// language's name to every other entry), a prompt set in <c>ABook.Agents/Prompts/</c> (registered in <c>Prompts</c>)
/// and a UI locale in <c>abook-ui/src/i18n/locales/</c>. A book whose language is not listed here is still written in
/// it, but its agents get the English prompts.
/// </summary>
public static class SupportedLanguages
{
    public static readonly SupportedLanguage English = new("en",
        Names("English", "Англійська", "Английский", "Angielski", "Englisch"), ["eng"]);

    public static readonly SupportedLanguage Ukrainian = new("uk",
        Names("Ukrainian", "Українська", "Украинский", "Ukraiński", "Ukrainisch"), ["ua", "ukr", "українська мова"]);

    public static readonly SupportedLanguage Russian = new("ru",
        Names("Russian", "Російська", "Русский", "Rosyjski", "Russisch"), ["rus", "русский язык"]);

    public static readonly SupportedLanguage Polish = new("pl",
        Names("Polish", "Польська", "Польский", "Polski", "Polnisch"), ["pol", "język polski"]);

    public static readonly SupportedLanguage German = new("de",
        Names("German", "Німецька", "Немецкий", "Niemiecki", "Deutsch"), ["deu", "ger"]);

    public static readonly IReadOnlyList<SupportedLanguage> All = [English, Ukrainian, Russian, Polish, German];

    private static Dictionary<string, string> Names(string en, string uk, string ru, string pl, string de) =>
        new() { ["en"] = en, ["uk"] = uk, ["ru"] = ru, ["pl"] = pl, ["de"] = de };

    /// <summary>
    /// The supported language a code or name means (case-insensitive: "de", "German", "Deutsch", "Німецька" …),
    /// or null when it is not one abook supports.
    /// </summary>
    public static SupportedLanguage? Find(string? codeOrName)
    {
        var key = codeOrName?.Trim();
        if (string.IsNullOrEmpty(key)) return null;
        return All.FirstOrDefault(l =>
            Same(l.Code, key) || l.Names.Values.Any(n => Same(n, key)) || l.Aliases.Any(a => Same(a, key)));
    }

    /// <summary>
    /// The spelling a book's language is stored in: a supported language's name exactly as listed (the variant the
    /// author used — "русский" becomes "Русский", "de" becomes "German"); any other text unchanged but trimmed.
    /// </summary>
    public static string NormalizeBookLanguage(string language)
    {
        var key = language.Trim();
        if (Find(key) is not { } l) return key;
        return l.Names.Values.FirstOrDefault(n => Same(n, key)) ?? l.EnglishName;
    }

    /// <summary>
    /// The language abook speaks to a book's author in: the owner's UI language, else the book's language when supported,
    /// else English.
    /// </summary>
    public static SupportedLanguage AuthorLanguage(string? bookLanguage, string? ownerLanguage) =>
        Find(ownerLanguage) ?? Find(bookLanguage) ?? English;

    /// <summary>The supported language a browser or Telegram language tag means ("uk-UA" → Ukrainian), or null.</summary>
    public static SupportedLanguage? FromTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var first = tag.Split(',')[0].Split(';')[0].Trim();
        return Find(first) ?? Find(first.Split('-', '_')[0]);
    }

    /// <summary>The supported language's code for a UI language preference, or null (unset or unsupported).</summary>
    public static string? NormalizeCode(string? codeOrName) => Find(codeOrName)?.Code;

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
