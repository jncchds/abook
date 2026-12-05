using ABook.Agents;
using ABook.Core.Models;

namespace ABook.Tests;

/// <summary>
/// Clarification kinds and chapter ranges: which chapters a note applies to, where each kind reaches the prompts, the
/// book chat's note scope, and the offer to extend a range to a chapter inserted next to it.
/// </summary>
public class ClarificationScopeTests
{
    private static Chapter Ch(int id, int sortOrder, bool archived = false) =>
        new() { Id = id, Number = sortOrder, SortOrder = sortOrder * 10, Title = $"C{id}", Outline = $"Outline {id}", IsArchived = archived };

    private static Clarification Note(int id, string answer, ClarificationKind kind = ClarificationKind.Memo,
        int? from = null, int? to = null) =>
        new() { Id = id, Question = $"Q{id}", Answer = answer, Kind = kind, FromChapterId = from, ToChapterId = to,
                CreatedAt = DateTime.UnixEpoch.AddMinutes(id) };

    private static readonly List<Chapter> Chapters = [Ch(10, 1), Ch(20, 2), Ch(30, 3), Ch(40, 4)];

    [Fact]
    public void A_range_takes_in_the_chapters_between_its_bounds_by_place()
    {
        var note = Note(1, "x", from: 20, to: 30);
        Assert.False(ClarificationScope.Applies(note, Chapters[0], Chapters));
        Assert.True(ClarificationScope.Applies(note, Chapters[1], Chapters));
        Assert.True(ClarificationScope.Applies(note, Chapters[2], Chapters));
        Assert.False(ClarificationScope.Applies(note, Chapters[3], Chapters));

        // Open on one side; the whole book when both are open.
        Assert.True(ClarificationScope.Applies(Note(2, "x", from: 30), Chapters[3], Chapters));
        Assert.False(ClarificationScope.Applies(Note(3, "x", to: 20), Chapters[2], Chapters));
        Assert.True(ClarificationScope.Applies(Note(4, "x"), Chapters[0], Chapters));

        // A chapter moved into the range (a new place between the bounds) is in it.
        var inserted = Ch(50, 2);
        inserted.SortOrder = 25;
        Assert.True(ClarificationScope.Applies(note, inserted, [.. Chapters, inserted]));
    }

    [Fact]
    public void A_chapter_inserted_right_after_or_before_a_range_is_offered_to_it()
    {
        var inserted = Ch(50, 0);
        inserted.SortOrder = 35;   // between chapters 30 and 40 (places 30 and 40)
        var all = new List<Chapter>(Chapters) { inserted };
        var endsBefore = Note(1, "ends at 30", from: 10, to: 30);
        var startsAfter = Note(2, "starts at 40", from: 40);
        var whole = Note(3, "whole book");
        var inside = Note(4, "inside", from: 20, to: 40);

        var adjacent = ClarificationScope.AdjacentTo(inserted, all, [endsBefore, startsAfter, whole, inside]);
        Assert.Equal(2, adjacent.Count);
        Assert.Contains(adjacent, a => a.Clarification.Id == 1 && a.ExtendEnd);
        Assert.Contains(adjacent, a => a.Clarification.Id == 2 && !a.ExtendEnd);
    }

    [Fact]
    public void Notes_reach_the_prompt_by_kind_and_only_for_their_chapters()
    {
        var book = new Book { Premise = "A heist.", Clarifications =
        [
            Note(1, "The vault is in Zurich."),
            Note(2, "Nobody dies.", ClarificationKind.Rule),
            Note(3, "Mara has a broken arm.", ClarificationKind.State, from: 20, to: 30),
            Note(4, "Present tense.", ClarificationKind.Style),
            Note(5, "Only in the finale.", ClarificationKind.Memo, from: 40),
        ] };
        var notes = PromptTemplates.NotesFor(book.Clarifications, Chapters[1], Chapters);

        var premise = Prompts.Current.Premise(book, notes);
        Assert.Contains("Zurich", premise);
        Assert.DoesNotContain("Nobody dies", premise);      // rules have a block of their own
        Assert.DoesNotContain("Only in the finale", premise); // out of range

        Assert.Contains("Nobody dies", Prompts.Current.RulesBlock(notes));
        Assert.Contains("broken arm", Prompts.Current.StateBlock(notes));
        Assert.Contains("Present tense", Prompts.Current.StyleBlock(notes));

        // Outside the state note's range it is not sent.
        Assert.Equal("", Prompts.Current.StateBlock(PromptTemplates.NotesFor(book.Clarifications, Chapters[3], Chapters)));

        // Planning (no chapter): everything, by kind, the scoped ones marked with their range.
        book.Clarifications[2].FromChapterNumber = 2;
        book.Clarifications[2].ToChapterNumber = 3;
        var planning = Prompts.Current.Premise(book);
        Assert.Contains(Prompts.Current.AuthorRulesHeading, planning);
        Assert.Contains("broken arm. (chapters 2–3)", planning);
    }

    [Fact]
    public void The_book_chat_sets_a_notes_kind_and_range_by_chapter_number()
    {
        var chapters = new[] { new BookChatChapter(10, 1, "One", "Prose."), new BookChatChapter(20, 2, "Two", ""), new BookChatChapter(30, 3, "Three", "") };
        var state = new BookChatState(true, [], [], chapters, [new BookChatNote(7, 1, "Old text")]);

        var (added, dropped) = BookChatActions.Normalize(
            [new RawChatAction(BookChatActions.AddNote, "", null, null,
                [new("kind", "rule"), new("from", "3"), new("to", "2")], null, null, null, "Nobody dies.", null)], state);
        Assert.Empty(dropped);
        var scope = NoteScope.From(added[0].Payload.Changes)!;
        Assert.Equal(ClarificationKind.Rule, scope.Kind);
        Assert.Equal((20, 30), (scope.FromChapterId!.Value, scope.ToChapterId!.Value));   // reversed bounds swapped

        // update_note may change only the scope, without text.
        var (updated, notDropped) = BookChatActions.Normalize(
            [new RawChatAction(BookChatActions.UpdateNote, "", null, "N1", [new("to", "")], null, null, null, null, null)], state);
        Assert.Empty(notDropped);
        Assert.Null(updated[0].Payload.Text);
        Assert.True(NoteScope.From(updated[0].Payload.Changes)!.HasRange);

        var (_, bad) = BookChatActions.Normalize(
            [new RawChatAction(BookChatActions.AddNote, "", null, null, [new("kind", "law")], null, null, null, "x", null)], state);
        Assert.Single(bad);
    }

    [Fact]
    public void Writing_a_written_chapter_rewrites_it_even_the_last_one()
    {
        var chapters = new[] { new BookChatChapter(10, 1, "One", "Prose."), new BookChatChapter(20, 2, "Two", "More prose.") };
        var (actions, dropped) = BookChatActions.Normalize(
            [new RawChatAction(BookChatActions.WriteChapter, "", 2, null, [], null, null, null, null, null)],
            new BookChatState(true, [], [], chapters));
        Assert.Empty(dropped);
        Assert.Equal(20, actions[0].Payload.ChapterId);
    }

    [Fact]
    public void A_fix_caption_is_short()
    {
        var issue = new CheckerIssue("style",
            "The narrator repeats the description of the hall that chapter two already gave in full. It should be cut.", "", "a", "b", 3);
        Assert.Equal("The narrator repeats the description of the hall that chapter two already gave…",
            ProposalExecutor.PatchLabel(issue));
        Assert.Equal("Fix the tense shift", ProposalExecutor.PatchLabel(issue with { Description = "Fix the tense shift." }));
    }

    [Fact]
    public void A_one_chapter_section_written_differently_goes_to_the_writer()
    {
        var section = new Section { Number = 2, Title = "The Flight", Outline = "Keep the tone light throughout." };
        var one = new Chapter { Id = 1, Number = 3, Title = "Gate", Outline = "At the gate." };
        Assert.Contains("Keep the tone light", Prompts.Current.SectionContext(section, [one], one));
        section.Outline = one.Outline;
        Assert.Equal("", Prompts.Current.SectionContext(section, [one], one));
    }
}
