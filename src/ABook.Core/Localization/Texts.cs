using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ABook.Core.Localization;

/// <summary>
/// The text abook itself writes for people (progress and system notes, server messages, the Telegram bot), in the
/// author's language — never book content, which stays in the book's language. Texts live in JSON catalogs embedded
/// from <c>Localization/Texts/{code}.json</c>: nested objects, <c>{name}</c> placeholders, and plurals as
/// <c>{ "one", "few", "many", "other" }</c> objects chosen by the <c>count</c> argument. <c>en.json</c> defines the keys;
/// a key a catalog lacks falls back to English (<c>TextCatalogTests</c> checks that none is missing).
/// <para>The language comes from the ambient scope (<see cref="Use"/>): a run uses the book owner's language, an API
/// request the UI's (<c>Accept-Language</c>), the Telegram bot the language of the book's owner or of the chat's user.</para>
/// </summary>
public static class Texts
{
    private static readonly AsyncLocal<SupportedLanguage?> Scope = new();
    private static readonly ConcurrentDictionary<string, TextCatalog> Catalogs = new();

    /// <summary>The language texts are written in now (English outside any scope).</summary>
    public static SupportedLanguage Current => Scope.Value ?? SupportedLanguages.English;

    /// <summary>Writes texts in <paramref name="language"/> (English when null) for this async flow until disposed.</summary>
    public static IDisposable Use(SupportedLanguage? language)
    {
        var previous = Scope.Value;
        Scope.Value = language ?? SupportedLanguages.English;
        return new Restore(previous);
    }

    /// <summary>The text of <paramref name="key"/> in the current language, its placeholders filled from <paramref name="args"/>'s properties.</summary>
    public static string T(string key, object? args = null) => For(Current).T(key, args);

    /// <summary>The text of <paramref name="key"/>, or <paramref name="fallback"/> when no catalog has the key.</summary>
    public static string TOr(string key, string fallback, object? args = null)
    {
        var text = T(key, args);
        return text == key ? fallback : text;
    }

    /// <summary>The culture of the current text language (dates, numbers).</summary>
    public static System.Globalization.CultureInfo Culture => System.Globalization.CultureInfo.GetCultureInfo(Current.Code);

    /// <summary>The catalog of a language (English when null).</summary>
    public static TextCatalog For(SupportedLanguage? language) =>
        Catalogs.GetOrAdd((language ?? SupportedLanguages.English).Code, code => TextCatalog.Load(code));

    private sealed class Restore(SupportedLanguage? previous) : IDisposable
    {
        public void Dispose() => Scope.Value = previous;
    }
}

/// <summary>One language's texts (see <see cref="Texts"/>).</summary>
public sealed class TextCatalog
{
    private readonly string _code;
    private readonly Dictionary<string, JsonElement> _entries;
    private readonly TextCatalog? _fallback;

    private TextCatalog(string code, Dictionary<string, JsonElement> entries, TextCatalog? fallback)
    {
        _code = code;
        _entries = entries;
        _fallback = fallback;
    }

    /// <summary>Every key of the catalog (dotted paths; a plural counts as one key).</summary>
    public IReadOnlyCollection<string> Keys => _entries.Keys;

    /// <summary>The raw entry of a key: a string or a plural object.</summary>
    public JsonElement? Raw(string key) => _entries.TryGetValue(key, out var e) ? e : null;

    internal static TextCatalog Load(string code)
    {
        var fallback = code == SupportedLanguages.English.Code ? null : Texts.For(SupportedLanguages.English);
        var entries = new Dictionary<string, JsonElement>();
        foreach (var json in ReadResources(code))
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
            Flatten(doc.RootElement, "", entries);
        }
        return new TextCatalog(code, entries, fallback);
    }

    /// <summary>Every catalog file of a language: <c>Localization/Texts/{area}.{code}.json</c>, merged.</summary>
    private static IEnumerable<string> ReadResources(string code)
    {
        var assembly = typeof(TextCatalog).Assembly;
        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(n => n.Contains(".Localization.Texts.", StringComparison.Ordinal) && n.EndsWith($".{code}.json", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            yield return reader.ReadToEnd();
        }
    }

    private static void Flatten(JsonElement node, string prefix, Dictionary<string, JsonElement> into)
    {
        foreach (var prop in node.EnumerateObject())
        {
            var key = prefix.Length == 0 ? prop.Name : $"{prefix}.{prop.Name}";
            if (prop.Value.ValueKind == JsonValueKind.Object && !IsPlural(prop.Value)) Flatten(prop.Value, key, into);
            else into[key] = prop.Value.Clone();
        }
    }

    public static bool IsPlural(JsonElement e) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty("other", out var o) && o.ValueKind == JsonValueKind.String
        && e.EnumerateObject().All(p => PluralCategories.Contains(p.Name));

    private static readonly HashSet<string> PluralCategories = ["zero", "one", "two", "few", "many", "other"];

    /// <summary>The text of <paramref name="key"/>, its <c>{name}</c> placeholders filled from <paramref name="args"/>'s properties.</summary>
    public string T(string key, object? args = null)
    {
        if (!_entries.TryGetValue(key, out var entry))
            return _fallback?.T(key, args) ?? key;
        var values = Arguments(args);
        string template;
        if (entry.ValueKind == JsonValueKind.String) template = entry.GetString()!;
        else
        {
            var count = values.TryGetValue("count", out var c) ? Convert.ToInt64(c, CultureInfo.InvariantCulture) : 0;
            var category = PluralRules.Category(_code, count);
            template = entry.TryGetProperty(category, out var t) ? t.GetString()! : entry.GetProperty("other").GetString()!;
        }
        return Placeholder.Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var v) ? Format(v) : m.Value);
    }

    private static readonly Regex Placeholder = new(@"\{(\w+)\}", RegexOptions.Compiled);

    private string Format(object? value) => value switch
    {
        null => "",
        // Counts with the language's digit grouping ("1,234", "1 234", "1.234").
        int or long => ((IFormattable)value).ToString("N0", CultureFor(_code)),
        IFormattable f => f.ToString(null, CultureFor(_code)),
        _ => value.ToString() ?? "",
    };

    private static CultureInfo CultureFor(string code)
    {
        try { return CultureInfo.GetCultureInfo(code); } catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropertiesByType = new();

    private static Dictionary<string, object?> Arguments(object? args)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (args is null) return values;
        if (args is IReadOnlyDictionary<string, object?> dict)
        {
            foreach (var (k, v) in dict) values[k] = v;
            return values;
        }
        foreach (var p in PropertiesByType.GetOrAdd(args.GetType(), t => t.GetProperties()))
            values[p.Name] = p.GetValue(args);
        return values;
    }
}

/// <summary>CLDR cardinal plural categories of the supported languages.</summary>
public static class PluralRules
{
    public static string Category(string code, long n)
    {
        n = Math.Abs(n);
        long mod10 = n % 10, mod100 = n % 100;
        switch (code)
        {
            case "uk":
            case "ru":
                if (mod10 == 1 && mod100 != 11) return "one";
                if (mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14) return "few";
                return "many";
            case "pl":
                if (n == 1) return "one";
                if (mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14) return "few";
                return "many";
            default:
                return n == 1 ? "one" : "other";
        }
    }
}
