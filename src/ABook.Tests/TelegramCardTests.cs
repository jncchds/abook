using ABook.Api.Telegram;
using ABook.Api.Telegram.Cards;
using ABook.Core.Models;

namespace ABook.Tests;

public class TelegramCardFieldTests
{
    private static CardField F(string key) => CardFields.NewBook.Concat(CardFields.Character).First(f => f.Key == key);

    [Theory]
    [InlineData("chapters", "12", "12", null)]
    [InlineData("chapters", " 7 ", "7", null)]
    [InlineData("chapters", "many", null, "Sections must be a whole number.")]
    [InlineData("mode", "interactive", "Interactive", null)]
    [InlineData("mode", "both", null, "Mode is one of: Autonomous, Interactive.")]
    [InlineData("genre", "Cozy mystery", "Cozy mystery", null)]
    [InlineData("language", "russian", "Russian", null)]
    [InlineData("title", "  ", null, "Title can't be empty.")]
    [InlineData("role", "antagonist", "Antagonist", null)]
    public void Validate(string key, string text, string? value, string? error)
    {
        var (v, e) = CardFields.Validate(F(key), text);
        Assert.Equal(value, v);
        Assert.Equal(error, e);
    }

    [Fact]
    public void ChapterAndSectionCards_ShowTheSectionsPlannedChapterCount_AnyNumber()
    {
        Assert.Contains(CardFields.PlannedChapters, CardFields.Chapter);
        Assert.Contains(CardFields.PlannedChapters, CardFields.Section);
        Assert.Equal("Chapters planned for the section", CardFields.PlannedChapters.Label);

        var fields = CardFields.Of(new Chapter { Title = "Fog" }, new Section { PlannedChapters = 14 });
        Assert.Equal(("Fog", "14"), (fields["title"], fields["chapters"]));
        Assert.Equal("", CardFields.Of(new Chapter(), null)["chapters"]);
        // Past the recommended 10 is fine.
        Assert.Equal(("25", (string?)null), CardFields.Validate(CardFields.PlannedChapters, "25"));
    }

    [Fact]
    public void State_RoundTrips_AndGoToClearsTheDraft()
    {
        var s = new CardState { Kind = "char", ItemId = 4, Awaiting = "arc", Draft = { ["arc"] = "falls" }, Note = "x" };
        var back = CardState.Parse(s.Serialize());
        Assert.Equal(("char", 4, "arc", "falls"), (back.Kind, back.ItemId, back.Awaiting, back.Draft["arc"]));
        back.GoTo("chars");
        Assert.Equal(("chars", (int?)null, (string?)null, 0), (back.Kind, back.ItemId, back.Awaiting, back.Draft.Count));
    }

    [Theory]
    [InlineData("k12:ed:title", true)]
    [InlineData("12:apply:3", false)]
    [InlineData("k", false)]
    [InlineData(null, false)]
    public void CardCallbacks_AreRecognized(string? data, bool expected) => Assert.Equal(expected, TelegramCardService.IsCardCallback(data));
}

public class TelegramProposalDetailsTests
{
    [Fact]
    public void Details_ShowTheChangeAsTheUiDiff()
    {
        var p = new ChatProposal
        {
            Id = 45, BookId = 7, Label = "Make Mortimer crueler", Type = "upsert_character", Status = ChatProposalStatus.Pending,
            PreviewBefore = "{\n  \"name\": \"Mortimer\",\n  \"personality\": \"grumpy\",\n  \"arc\": \"redemption\"\n}",
            PreviewAfter = "{\n  \"name\": \"Mortimer\",\n  \"personality\": \"cruel <and> cold\",\n  \"arc\": \"redemption\"\n}",
            ConflictNote = "Chapter 2 calls him kind.",
        };
        var html = TelegramFormat.ProposalDetailsRich(p, 2);
        Assert.Contains("🔍 2. Make Mortimer crueler", html);
        Assert.Contains("<b>Character</b>", html);
        Assert.Contains("🔴 <s>  \"personality\": \"grumpy\",</s>", html);
        Assert.Contains("🟢   \"personality\": \"cruel &lt;and&gt; cold\",", html);
        Assert.Contains("<br>  \"arc\": \"redemption\"", html);   // context
        Assert.Contains("Conflict", html);
        Assert.DoesNotContain("Open ↗", html);   // only once applied
    }

    [Fact]
    public void DetailKeyboard_PagesThroughTheSuggestions_AndActsOnTheOneShown()
    {
        List<ChatProposal> list =
        [
            new() { Id = 1, Label = "One", Type = "add_note", Status = ChatProposalStatus.Pending },
            new() { Id = 2, Label = "Two", Type = "add_note", Status = ChatProposalStatus.Applied },
            new() { Id = 3, Label = "Three", Type = "add_note", Status = ChatProposalStatus.Pending },
        ];

        var middle = TelegramFormat.ProposalDetailKeyboard(9, 50, list, 1, canAct: true);
        Assert.Equal(["↩️ Undo"], middle[0].Select(b => b.Text));
        Assert.Equal(["‹ 1", "☰ All changes", "3 ›"], middle[1].Select(b => b.Text));
        Assert.Equal(["9:det:1", "9:list:50", "9:det:3"], middle[1].Select(b => b.CallbackData));

        var first = TelegramFormat.ProposalDetailKeyboard(9, 50, list, 0, canAct: false);
        Assert.Equal(["☰ All changes", "2 ›"], Assert.Single(first).Select(b => b.Text));
        Assert.Contains("1 of 3", TelegramFormat.ProposalDetailsRich(list[0], 1, total: 3));
    }

    [Fact]
    public void Details_OfAWriteAction_ShowItsInstructions()
    {
        var p = new ChatProposal
        {
            Label = "Write Chapter 4", Type = "write_chapter", Status = ChatProposalStatus.Pending,
            PayloadJson = """{"type":"write_chapter","instructions":"A tense chase across the rooftops."}""",
        };
        var html = TelegramFormat.ProposalDetailsRich(p, 1, bibleLocked: false);
        Assert.Contains("rooftops", html);
        Assert.Contains("locks the premise", html);
        Assert.DoesNotContain("Changes", html);
    }

    [Fact]
    public void Details_OfAnAppliedChange_LinkToIt()
    {
        var p = new ChatProposal { BookId = 7, Label = "Add Mara", Type = "upsert_character", Status = ChatProposalStatus.Applied,
            Target = "character:Mara", PreviewAfter = "{\n  \"name\": \"Mara\"\n}" };
        Assert.Contains("https://book.example.com/books/7/characters", TelegramFormat.ProposalDetailsRich(p, 1, baseUrl: "https://book.example.com"));
    }

    [Fact]
    public void Diff_FoldsLongUnchangedStretches()
    {
        var before = string.Join("\n", Enumerable.Range(1, 20).Select(i => $"line {i}"));
        var after = before.Replace("line 10", "line ten");
        var diff = TelegramFormat.DiffText(before, after);
        Assert.Contains("⋯ 7 unchanged lines", diff);
        Assert.Contains("− line 10", diff);
        Assert.Contains("+ line ten", diff);
        Assert.Contains("  line 12", diff);
        Assert.DoesNotContain("line 13", diff);
        Assert.Equal("", TelegramFormat.DiffText("same", "same"));
    }

    [Theory]
    [InlineData("bible", "ed", false)]      // content: Participate
    [InlineData("char", "save", false)]
    [InlineData("chapter", "add", false)]
    [InlineData("clars", "ans", false)]
    [InlineData("book", "exp", false)]      // downloads
    [InlineData("book", "ed", true)]        // the book's own settings
    [InlineData("book", "save", true)]
    [InlineData("char", "arch", true)]
    [InlineData("chapter", "restore", true)]
    [InlineData("chapter", "write", false)] // writing and rewriting: like applying the chat's Write
    [InlineData("chapter", "write!", false)] // ✍️ Write anyway (chapters before it unwritten)
    [InlineData("section", "wsec!", false)]
    [InlineData("chapter", "ins", false)]   // inserting a chapter before / after
    [InlineData("chapter", "check", true)]
    [InlineData("section", "save", false)]  // a section's plan: content
    [InlineData("section", "addin", false)] // adding a chapter to it
    [InlineData("section", "mv", true)]     // structure and checks
    [InlineData("section", "brk", true)]
    [InlineData("section", "arch", true)]
    [InlineData("chapter", "mv", true)]
    [InlineData("section", "wsec", false)]  // writing the section
    [InlineData("section", "csec", true)]
    [InlineData("book", "lock", false)]     // locking the bible starts the writing stage, as writing a chapter does
    public void CardActions_ControlOnlyForSettingsArchivingRestoringAndRuns(string kind, string op, bool control) =>
        Assert.Equal(control, ABook.Api.Telegram.Cards.TelegramCardService.NeedsControlFor(kind, op));

    [Fact]
    public void UnwrittenBefore_ListsTheActiveChaptersWithoutProse()
    {
        var chapters = new[]
        {
            new Chapter { Id = 1, Number = 1, Content = "Written." },
            new Chapter { Id = 2, Number = 2 },
            new Chapter { Id = 9, Number = 2, IsArchived = true },
            new Chapter { Id = 3, Number = 3, Content = "  " },
            new Chapter { Id = 4, Number = 4 },
        };
        Assert.Equal([2, 3], ABook.Agents.BookContentService.UnwrittenBefore(chapters, 4).Select(c => c.Id));
        Assert.Empty(ABook.Agents.BookContentService.UnwrittenBefore(chapters, 2));
        Assert.Equal("Chapters 2 and 3 are", ABook.Agents.BookContentService.ChapterList(ABook.Agents.BookContentService.UnwrittenBefore(chapters, 4)));
        Assert.Equal("Chapter 2 is", ABook.Agents.BookContentService.ChapterList(ABook.Agents.BookContentService.UnwrittenBefore(chapters, 3)));
    }

    [Fact]
    public void DiffRich_WrapsLinesInsteadOfACodeBlock()
    {
        var html = TelegramFormat.DiffRich("a\nold <x>\nc", "a\nnew\nc");
        Assert.Equal("a<br>🟢 new<br>🔴 <s>old &lt;x&gt;</s><br>c", html);
        var p = new ChatProposal { Label = "Edit", Type = "upsert_character", PreviewBefore = "a", PreviewAfter = "b" };
        Assert.DoesNotContain("<pre>", TelegramFormat.ProposalDetailsRich(p, 1));
    }

    [Fact]
    public void SuggestionsList_LinksEachToItsDetails()
    {
        var text = TelegramFormat.ProposalsText([new ChatProposal { Id = 45, Label = "A" }, new ChatProposal { Id = 46, Label = "B" }]);
        Assert.Contains("/details_45", text);
        Assert.Contains("/details_46", text);
    }
}
