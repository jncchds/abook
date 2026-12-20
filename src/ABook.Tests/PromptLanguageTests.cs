using System.Reflection;
using ABook.Agents;
using ABook.Core.Localization;
using ABook.Core.Models;

namespace ABook.Tests;

public class PromptLanguageTests
{
    [Theory]
    [InlineData("English", "en")]
    [InlineData("ukrainian", "uk")]
    [InlineData("Українська", "uk")]
    [InlineData("ua", "uk")]
    [InlineData("Русский", "ru")]
    [InlineData(" polski ", "pl")]
    [InlineData("Deutsch", "de")]
    [InlineData("німецька", "de")]
    public void Find_KnowsCodesNamesAndAliases(string input, string code) =>
        Assert.Equal(code, SupportedLanguages.Find(input)?.Code);

    [Theory]
    [InlineData("French")]
    [InlineData("")]
    [InlineData(null)]
    public void Find_UnsupportedIsNull(string? input) => Assert.Null(SupportedLanguages.Find(input));

    [Fact]
    public void For_UnsupportedLanguageFallsBackToEnglish()
    {
        Assert.Same(Prompts.English, Prompts.For("French"));
        Assert.False(Prompts.IsTranslated("French"));
        Assert.IsType<GermanPrompts>(Prompts.For("Deutsch"));
    }

    /// <summary>
    /// Local servers enforce a schema's fields in its order. A field the prompt asks for later than the schema has it can no
    /// longer be written when the model gets there, and it breaks the field before it instead.
    /// </summary>
    [Theory]
    [InlineData("English")]
    [InlineData("Ukrainian")]
    [InlineData("Russian")]
    [InlineData("Polish")]
    [InlineData("German")]
    public void PlanningPrompts_AskForTheFieldsInTheSchemasOrder(string language)
    {
        var p = Prompts.For(language);
        foreach (var (prompt, schema) in new[]
                 {
                     (p.StoryBibleSystem, JsonSchemas.StoryBible), (p.CharactersSystem, JsonSchemas.Characters),
                     (p.PlotThreadsSystem, JsonSchemas.PlotThreads), (p.ChapterOutlinesSystem, JsonSchemas.ChapterOutlines),
                     (p.SectionBreakdownSystem, JsonSchemas.SectionBreakdown),
                 })
        {
            var root = System.Text.Json.JsonDocument.Parse(schema).RootElement;
            var fields = (root.TryGetProperty("items", out var items) ? items : root).GetProperty("properties")
                .EnumerateObject().Select(f => f.Name).ToList();
            Assert.All(fields, f => Assert.Contains($"\"{f}\" (", prompt));
            Assert.Equal(fields.OrderBy(f => prompt.IndexOf($"\"{f}\" (", StringComparison.Ordinal)), fields);
        }
    }

    [Fact]
    public void Use_ScopesTheCurrentSet()
    {
        Assert.Same(Prompts.English, Prompts.Current);
        using (Prompts.Use("Polish"))
            Assert.IsType<PolishPrompts>(Prompts.Current);
        Assert.Same(Prompts.English, Prompts.Current);
    }

    [Fact]
    public void EverySupportedLanguageHasAPromptSet() =>
        Assert.All(SupportedLanguages.All, l => Assert.True(Prompts.IsTranslated(l.Code), l.EnglishName));

    /// <summary>A translation must override every text member, or part of its prompts would silently stay English.</summary>
    [Theory]
    [InlineData(typeof(UkrainianPrompts))]
    [InlineData(typeof(RussianPrompts))]
    [InlineData(typeof(PolishPrompts))]
    [InlineData(typeof(GermanPrompts))]
    public void TranslationOverridesEveryTextMember(Type set)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var virtuals = typeof(PromptTemplates).GetMethods(flags)
            .Where(m => m.IsVirtual && !m.IsFinal && m.DeclaringType == typeof(PromptTemplates))
            .Select(Signature).ToHashSet();
        var overridden = set.GetMethods(flags).Where(m => m.GetBaseDefinition().DeclaringType == typeof(PromptTemplates))
            .Select(Signature).ToHashSet();
        Assert.Empty(virtuals.Except(overridden).Order());
    }

    private static string Signature(MethodInfo m) =>
        $"{m.Name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name))})";

    [Theory]
    [InlineData("Ukrainian", "українською")]
    [InlineData("Russian", "на русском")]
    [InlineData("Polish", "po polsku")]
    [InlineData("German", "auf Deutsch")]
    public void DefaultWriterPromptNamesTheLanguage(string language, string phrase)
    {
        using var _ = Prompts.Use(language);
        Assert.Contains(phrase, DefaultPrompts.Writer);
    }

    [Fact]
    public void TranslationsKeepParsedMarkersEnglish()
    {
        var book = new Book { Title = "T", Genre = "G", Language = "Russian" };
        var ru = Prompts.For("Russian");
        Assert.Contains(PromptTemplates.PreWriteNoIssuesMarker, ru.PreWriteDetectSystem(book));
        Assert.Contains("None", ru.QuestionGatheringSystem("Russian"));
        Assert.Contains("## Editorial Notes", ru.EditorSystem);
    }

    [Fact]
    public void EveryLanguageIsNamedInEveryLanguage()
    {
        foreach (var l in SupportedLanguages.All)
            foreach (var other in SupportedLanguages.All)
            {
                var name = l.NameIn(other);
                Assert.Same(l, SupportedLanguages.Find(name));
                Assert.Equal(name, SupportedLanguages.NormalizeBookLanguage($" {name.ToUpperInvariant()} "));
            }
    }

    [Theory]
    [InlineData("de", "German")]
    [InlineData("  French ", "French")]
    [InlineData("русский", "Русский")]
    public void NormalizeBookLanguage_UsesTheListedSpelling(string input, string stored) =>
        Assert.Equal(stored, SupportedLanguages.NormalizeBookLanguage(input));

    [Fact]
    public void AuthorLanguage_IsTheOwnersThenTheBooksThenEnglish()
    {
        Assert.Same(SupportedLanguages.Polish, Prompts.AuthorFor("German", "pl"));
        Assert.Same(SupportedLanguages.German, Prompts.AuthorFor("Deutsch", null));
        Assert.Same(SupportedLanguages.English, Prompts.AuthorFor("French", null));
    }

    [Fact]
    public void AuthorFacingTextIsInTheAuthorsLanguage_ContentInTheBooks()
    {
        var book = new Book { Title = "T", Genre = "G", Language = "Ukrainian" };
        using var _ = Prompts.Use(book.Language, "en");
        var checker = AgentBase.InterpolateSystemPrompt(DefaultPrompts.ContinuityCheckerPerChapter, book);
        Assert.Contains("мовою: Англійська", checker);   // findings for the author, named in Ukrainian
        Assert.Contains("власний текст розділу, українською", checker);
        Assert.Contains("Англійська", Prompts.Current.BookChatSystem(book, false, BookChatActions.Available(false)));
    }

    [Fact]
    public void HeadingStripperKnowsTheLocalChapterWord()
    {
        using var _ = Prompts.Use("Ukrainian");
        Assert.Equal("Текст.", AgentBase.StripLeadingChapterHeading("## Розділ 3\n\nТекст.", 3, "Буря"));
    }
}
