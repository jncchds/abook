namespace ABook.Core.Localization;

/// <summary>
/// A language abook speaks: its UI can be shown in it and its agents' prompts are written in it.
/// <paramref name="Code"/> is the ISO 639-1 code (the UI locale file and the prompt set use it);
/// <paramref name="Aliases"/> are the other names a book's free-form language may be given as.
/// </summary>
public sealed record SupportedLanguage(string Code, string EnglishName, string NativeName, IReadOnlyList<string> Aliases);

/// <summary>
/// The languages abook supports. To add one: add an entry here, a prompt set in
/// <c>ABook.Agents/Prompts/</c> (registered in <c>Prompts</c>) and a UI locale in <c>abook-ui/src/i18n/locales/</c>.
/// A book whose language is not listed here is still written in it, but its agents get the English prompts.
/// </summary>
public static class SupportedLanguages
{
    public static readonly SupportedLanguage English = new("en", "English", "English",
        ["eng", "англійська", "английский", "angielski", "englisch"]);

    public static readonly SupportedLanguage Ukrainian = new("uk", "Ukrainian", "Українська",
        ["ua", "ukr", "українська мова", "украинский", "ukraiński", "ukrainisch"]);

    public static readonly SupportedLanguage Russian = new("ru", "Russian", "Русский",
        ["rus", "російська", "русский язык", "rosyjski", "russisch"]);

    public static readonly SupportedLanguage Polish = new("pl", "Polish", "Polski",
        ["pol", "польська", "польский", "polnisch", "język polski"]);

    public static readonly SupportedLanguage German = new("de", "German", "Deutsch",
        ["deu", "ger", "німецька", "немецкий", "niemiecki"]);

    public static readonly IReadOnlyList<SupportedLanguage> All = [English, Ukrainian, Russian, Polish, German];

    /// <summary>
    /// The supported language a code or name means (case-insensitive: "de", "German", "Deutsch", "німецька" …),
    /// or null when it is not one abook supports.
    /// </summary>
    public static SupportedLanguage? Find(string? codeOrName)
    {
        var key = codeOrName?.Trim();
        if (string.IsNullOrEmpty(key)) return null;
        return All.FirstOrDefault(l =>
            Same(l.Code, key) || Same(l.EnglishName, key) || Same(l.NativeName, key) || l.Aliases.Any(a => Same(a, key)));
    }

    /// <summary>The supported language's code for a UI language preference, or null (unset or unsupported).</summary>
    public static string? NormalizeCode(string? codeOrName) => Find(codeOrName)?.Code;

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
