using System.Text.Json;
using System.Text.RegularExpressions;
using ABook.Core.Localization;

namespace ABook.Tests;

/// <summary>
/// The server texts (<c>ABook.Core/Localization/Texts/*.{code}.json</c>): every supported language has every English
/// key, with the same placeholders, and plural texts have the forms the language needs.
/// </summary>
public partial class TextCatalogTests
{
    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var l in SupportedLanguages.All.Where(l => l != SupportedLanguages.English)) data.Add(l.Code);
        return data;
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryEnglishKey_IsTranslated(string code)
    {
        var english = Texts.For(SupportedLanguages.English);
        var catalog = Texts.For(SupportedLanguages.Find(code));
        var missing = english.Keys.Where(k => catalog.Raw(k) is null).Order().ToList();
        Assert.True(missing.Count == 0, $"{code} misses {missing.Count} keys: {string.Join(", ", missing.Take(40))}");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Translations_KeepThePlaceholders(string code)
    {
        var english = Texts.For(SupportedLanguages.English);
        var catalog = Texts.For(SupportedLanguages.Find(code));
        var wrong = new List<string>();
        foreach (var key in english.Keys)
        {
            if (catalog.Raw(key) is not { } translated) continue;
            var expected = Placeholders(english.Raw(key)!.Value);
            // A plural text needs {count} only to choose its form: a form may leave it out ("один розділ").
            var actual = Placeholders(translated);
            if (!actual.SetEquals(expected) && !(TextCatalog.IsPlural(translated) && actual.Union(["count"]).ToHashSet().SetEquals(expected.Union(["count"]))))
                wrong.Add($"{key} ({string.Join(",", expected.Order())} ≠ {string.Join(",", actual.Order())})");
        }
        Assert.True(wrong.Count == 0, $"{code}: {string.Join("; ", wrong.Take(30))}");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void PluralTexts_HaveTheLanguagesForms(string code)
    {
        var english = Texts.For(SupportedLanguages.English);
        var catalog = Texts.For(SupportedLanguages.Find(code));
        string[] forms = code is "uk" or "ru" or "pl" ? ["one", "few", "many", "other"] : ["one", "other"];
        var wrong = english.Keys
            .Where(k => TextCatalog.IsPlural(english.Raw(k)!.Value) && catalog.Raw(k) is { } t
                        && !(TextCatalog.IsPlural(t) && forms.All(f => t.TryGetProperty(f, out _))))
            .ToList();
        Assert.True(wrong.Count == 0, $"{code}: plural forms missing in {string.Join(", ", wrong)}");
    }

    [Fact]
    public void Plurals_FollowTheLanguagesRules()
    {
        Assert.Equal("one", PluralRules.Category("uk", 21));
        Assert.Equal("few", PluralRules.Category("ru", 3));
        Assert.Equal("many", PluralRules.Category("ru", 12));
        Assert.Equal("many", PluralRules.Category("pl", 22 + 3));
        Assert.Equal("few", PluralRules.Category("pl", 23));
        Assert.Equal("other", PluralRules.Category("de", 2));
    }

    [Fact]
    public void Texts_AreInTheScopesLanguage()
    {
        using (Texts.Use(SupportedLanguages.German))
            Assert.NotEqual(Texts.For(SupportedLanguages.English).T("tg.cancel"), Texts.T("tg.cancel"));
        Assert.Equal("Cancel", Texts.T("tg.cancel"));
    }

    private static HashSet<string> Placeholders(JsonElement e) =>
        e.ValueKind == JsonValueKind.String
            ? Placeholder().Matches(e.GetString()!).Select(m => m.Groups[1].Value).ToHashSet()
            : e.EnumerateObject().SelectMany(p => Placeholder().Matches(p.Value.GetString()!).Select(m => m.Groups[1].Value)).ToHashSet();

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}
