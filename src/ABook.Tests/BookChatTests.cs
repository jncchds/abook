using ABook.Agents;
using ABook.Core.Models;

namespace ABook.Tests;

public class BookChatTests
{
    private static BookChatState State(bool locked = false, params BookChatChapter[] chapters) =>
        new(locked, ["Mara"], ["The Map"], chapters);

    private static RawChatAction A(string type, int? chapter = null, string? name = null,
        (string, string)[]? changes = null, string? text = null, string? instructions = null,
        string? original = null, string? replacement = null, string? option = null) =>
        new(type, "", chapter, name, (changes ?? []).Select(c => KeyValuePair.Create(c.Item1, c.Item2)).ToList(),
            instructions, original, replacement, text, option);

    [Fact]
    public void Parse_ReadsMessageConflictsAndActions_AcceptingAnObjectForChanges()
    {
        var reply = BookChatActions.Parse("""
            Sure! {"message":"Done.","conflicts":[{"description":"Eyes","canon":"green","chapter":"2"}],
             "actions":[{"type":"UPSERT_CHARACTER","label":"x","chapter":null,"name":"Mara","changes":{"personality":"wry"},
                         "instructions":null,"originalText":null,"replacementText":null,"text":null,"option":"a"}]}
            """);

        Assert.NotNull(reply);
        Assert.Equal("Done.", reply!.Message);
        Assert.Equal(2, Assert.Single(reply.Conflicts).Chapter);
        var action = Assert.Single(reply.Actions);
        Assert.Equal(("upsert_character", "A"), (action.Type, action.Option));
        Assert.Equal("wry", Assert.Single(action.Changes).Value);
    }

    [Theory]
    [InlineData("just text, no JSON")]
    [InlineData("""{"actions":[]}""")]
    public void Parse_WithoutAMessageObject_IsNull(string raw) => Assert.Null(BookChatActions.Parse(raw));

    [Fact]
    public void Normalize_KeepsKnownFieldsOnly_AndMatchesExistingNamesCaseInsensitively()
    {
        var (actions, dropped) = BookChatActions.Normalize(
            [A(BookChatActions.UpsertCharacter, name: "mara", changes: [("PERSONALITY", "wry"), ("eyeColour", "green")])], State());

        var action = Assert.Single(actions);
        Assert.Empty(dropped);
        Assert.Equal("Mara", action.Payload.Name);
        Assert.Equal(new Dictionary<string, string> { ["personality"] = "wry" }, action.Payload.Changes);
        Assert.Equal("character:Mara", action.Target);
    }

    [Fact]
    public void Normalize_DropsBibleActions_WhenLocked()
    {
        var (actions, dropped) = BookChatActions.Normalize(
            [A(BookChatActions.UpdateStoryBible, changes: [("themes", "loss")]), A(BookChatActions.UpdatePremise, text: "New")],
            State(locked: true));

        Assert.Empty(actions);
        Assert.Equal(2, dropped.Count);
        Assert.All(dropped, d => Assert.Contains("locked", d));
        Assert.DoesNotContain(BookChatActions.UpdateStoryBible, BookChatActions.ReplySchema(bibleLocked: true));
        Assert.Contains(BookChatActions.UpdateStoryBible, BookChatActions.ReplySchema(bibleLocked: false));
    }

    [Fact]
    public void Normalize_AddChapter_AppendsByDefault_AndAWriteOfItDependsOnIt()
    {
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.AddChapter, changes: [("title", "Ash"), ("outline", "Fire.")]),
                A(BookChatActions.WriteChapter, chapter: 3),
            ],
            State(false, new BookChatChapter(10, 1, "One", ""), new BookChatChapter(11, 2, "Two", "")));

        Assert.Empty(dropped);
        Assert.Equal(3, actions[0].Payload.ChapterNumber);
        Assert.Equal("Add Chapter 3: Ash", actions[0].Label);
        Assert.Null(actions[0].Payload.AfterChapterId);
        Assert.False(actions[0].Payload.AtStart);
        Assert.Null(actions[1].Payload.ChapterId);
        Assert.Equal(0, actions[1].DependsOnIndex);
    }

    [Fact]
    public void Normalize_AddChapter_WithAnEarlierChapter_InsertsAfterIt()
    {
        var state = State(false, new BookChatChapter(10, 1, "One", "Written."), new BookChatChapter(11, 2, "Two", ""));
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.AddChapter, chapter: 1, changes: [("title", "Ash")]),
                A(BookChatActions.AddChapter, chapter: 0, changes: [("title", "Prologue")]),
                A(BookChatActions.AddChapter, chapter: 2, changes: [("title", "End")]),   // after the last: appended
            ], state);

        // Nothing goes before a written chapter: the prologue would land before Chapter 1.
        Assert.Contains("before Chapter 1", Assert.Single(dropped));
        Assert.Equal((10, false), (actions[0].Payload.AfterChapterId!.Value, actions[0].Payload.AtStart));
        Assert.Equal("Insert a chapter after Chapter 1: Ash", actions[0].Label);
        Assert.Equal("Add Chapter 3: End", actions[1].Label);
    }

    [Fact]
    public void Normalize_ArchiveChapter_AnyUnwritten_WrittenOnlyTheLast()
    {
        var state = State(false, new BookChatChapter(10, 1, "One", "Prose."), new BookChatChapter(11, 2, "Two", "Prose."),
            new BookChatChapter(12, 3, "Three", ""));
        var (actions, dropped) = BookChatActions.Normalize(
            [A(BookChatActions.ArchiveChapter, chapter: 1), A(BookChatActions.ArchiveChapter, chapter: 3)], state);

        Assert.Equal(12, Assert.Single(actions).Payload.ChapterId);
        Assert.Contains("only the last one", Assert.Single(dropped));
    }

    [Fact]
    public void Normalize_MoveChapter_OnlyUnwritten_ToAnExistingPlace()
    {
        var state = State(false, new BookChatChapter(10, 1, "One", "Prose."), new BookChatChapter(11, 2, "Two", ""),
            new BookChatChapter(12, 3, "Three", ""));
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.MoveChapter, chapter: 3, changes: [("after", "1")]),
                A(BookChatActions.MoveChapter, chapter: 3, changes: [("after", "0")]),   // before written Chapter 1
                A(BookChatActions.MoveChapter, chapter: 1, changes: [("after", "3")]),   // written
                A(BookChatActions.MoveChapter, chapter: 2, changes: [("after", "9")]),   // no such chapter
                A(BookChatActions.MoveChapter, chapter: 2, changes: [("after", "1")]),   // already there
            ], state);

        var move = Assert.Single(actions);
        Assert.Equal((12, false, "Move Chapter 3 after Chapter 1"), (move.Payload.ChapterId!.Value, move.Payload.AtStart, move.Label));
        Assert.Equal(4, dropped.Count);
    }

    [Fact]
    public void Normalize_Patch_NeedsTextThatIsInTheChapter()
    {
        var state = State(false, new BookChatChapter(10, 1, "One", "Mara had green eyes.\n\nShe ran."));
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.PatchChapter, chapter: 1, original: "Mara had green eyes.", replacement: "Mara had blue eyes."),
                A(BookChatActions.PatchChapter, chapter: 1, original: "Not in the text.", replacement: "x"),
                A(BookChatActions.ReviseChapter, chapter: 1),
            ], state);

        Assert.Equal("prose:10", Assert.Single(actions).Target);
        Assert.Equal(2, dropped.Count);
    }

    [Fact]
    public void Normalize_Steps_NeedSomethingToCheck_AndHaveNoTarget()
    {
        var state = State(false,
            new BookChatChapter(10, 1, "One", "Mara ran.", "Mara runs."),
            new BookChatChapter(11, 2, "Two", "", "Mara hides."),
            new BookChatChapter(12, 3, "Three", "", ""));
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.CheckChapter, chapter: 1),
                A(BookChatActions.SummarizeChapter, chapter: 1),
                A(BookChatActions.CheckOutline, chapter: 2),
                A(BookChatActions.CheckChapter, chapter: 2),     // not written
                A(BookChatActions.CheckOutline, chapter: 3),     // no outline
            ], state);

        Assert.Equal([10, 10, 11], actions.Select(a => a.Payload.ChapterId!.Value));
        Assert.All(actions, a => Assert.Null(a.Target));
        Assert.Equal(2, dropped.Count);
    }

    [Fact]
    public void Normalize_CheckOutline_OfAChapterAddedInTheSameReply_DependsOnIt()
    {
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.AddChapter, changes: [("title", "Ash"), ("outline", "Fire.")]),
                A(BookChatActions.CheckOutline, chapter: 1),
                A(BookChatActions.CheckChapter, chapter: 1),
            ], State());

        Assert.Equal(2, actions.Count);
        Assert.Equal(0, actions[1].DependsOnIndex);
        Assert.Contains("added in this same reply", Assert.Single(dropped));
    }

    [Fact]
    public void Normalize_UnknownTypes_ReferencesAndTheCap_AreDropped()
    {
        var many = Enumerable.Range(0, BookChatActions.MaxActions + 1)
            .Select(i => A(BookChatActions.AddNote, text: $"n{i}"))
            .Prepend(A("delete_book"))
            .Append(A(BookChatActions.ArchivePlotThread, name: "Nope"))
            .ToList();
        var (actions, dropped) = BookChatActions.Normalize(many, State());

        Assert.Equal(BookChatActions.MaxActions, actions.Count);
        Assert.Equal(3, dropped.Count);
    }

    [Fact]
    public void PatchPreview_ShowsOnlyTheTouchedParagraph()
    {
        var (before, after) = BookChatAgent.PatchPreview("First.\n\nMara had green eyes.\n\nLast.", "green eyes", "blue eyes");
        Assert.Equal("Mara had green eyes.", before);
        Assert.Equal("Mara had blue eyes.", after);
    }

    [Fact]
    public void History_ResendsRepliesAsTextAndOutcome_CutToTheLimit_AndOpensWithTheAuthor()
    {
        var reply = new BookChatMessage
        {
            Role = BookChatRole.Assistant,
            Content = "Added her.\n\n⚠️ _Left out — …_",
            Proposals = [new ChatProposal { Label = "Add Mara", Status = ChatProposalStatus.Applied, PreviewAfter = new string('x', 5000) }],
        };
        var (role, content) = BookChatAgent.Turn(reply);
        Assert.Equal(LlmRole.Assistant, role);
        Assert.Equal("Added her.\n[Proposed: Add Mara (applied)]", content);

        var longAuthor = BookChatAgent.Turn(new BookChatMessage { Role = BookChatRole.Author, Content = new string('a', 50_000) });
        Assert.Equal(PromptTemplates.BookChatHistoryAuthorChars + 2, longAuthor.Content.Length);
        // What the author writes is the source of the details: a long message is resent whole.
        Assert.Equal(5000, BookChatAgent.Turn(new BookChatMessage { Role = BookChatRole.Author, Content = new string('a', 5000) }).Content.Length);

        var messages = BookChatAgent.BuildMessages("sys", [(LlmRole.Assistant, "orphan"), (LlmRole.User, "hi")], "now");
        Assert.Equal([LlmRole.System, LlmRole.User], messages.Select(m => m.Role));
        Assert.Equal("hi\n\nnow", messages[1].Text);
    }

    [Fact]
    public void History_AlsoResendsWhatTheMemoryDoesNotCoverYet()
    {
        var before = Enumerable.Range(1, 20).Select(n => new BookChatMessage { Id = n }).ToList();
        var last = PromptTemplates.BookChatHistoryMessages;
        Assert.Equal(Enumerable.Range(11, 10), BookChatAgent.ToResend(before, memoryThrough: 10).Select(m => m.Id));
        Assert.Equal(Enumerable.Range(21 - last, last), BookChatAgent.ToResend(before, memoryThrough: 20).Select(m => m.Id));
    }

    [Fact]
    public void Normalize_AddDetail_NeedsTextAndAPlace_AndDependsOnAChapterAddedInTheSameReply()
    {
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.AddChapter, changes: [("title", "Ash")]),
                A(BookChatActions.AddDetail, chapter: 2, text: "1. The dog barks\n2. She lies"),
                A(BookChatActions.AddDetail, chapter: 1, text: " "),
                A(BookChatActions.AddDetail, chapter: 9, text: "x"),
            ], State(false, new BookChatChapter(10, 1, "One", "")));
        Assert.Equal(2, dropped.Count);
        Assert.Equal(("- The dog barks\n- She lies", 0), (actions[1].Payload.Text, actions[1].DependsOnIndex));
    }

    [Fact]
    public void Digest_ShowsTheWholePlanOfUnwrittenChapters_AndWhereTheStoryStands()
    {
        var outline = string.Join(' ', Enumerable.Repeat("scene", 400)) + " END";
        List<Chapter> chapters =
        [
            new() { Number = 1, SortOrder = 1, Title = "A", Content = "x", Summary = "s", InnerAfter = "- Mara: afraid of being left" },
            new() { Number = 2, SortOrder = 2, Title = "B", Outline = outline, MustInclude = "- He laughs first", InnerLine = "wants to be seen" },
        ];
        var digest = Prompts.Current.BookChatDigest(new Book { Title = "B", Premise = "P" }, false, null, [], [], chapters, []);
        Assert.Contains("END", digest);
        Assert.Contains("He laughs first", digest);
        Assert.Contains("wants to be seen", digest);
        Assert.Contains("afraid of being left", digest);
    }

    [Fact]
    public void Digest_StaysWithinBudget_ShrinkingOldChaptersFirst()
    {
        var chapters = Enumerable.Range(1, 40)
            .Select(n => new Chapter { Number = n, Title = $"T{n}", Content = "x", Summary = new string('s', 400) })
            .ToList();
        var digest = Prompts.Current.BookChatDigest(new Book { Title = "B", Premise = "P" }, false, null, [], [], chapters, [], budget: 6000);

        Assert.True(digest.Length <= 6002);
        Assert.Contains("1. T1 [written]", digest);
        Assert.Contains("40. T40 [written] — sss", digest);
    }
}
