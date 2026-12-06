using ABook.Core.Text;

namespace ABook.Tests;

public class PhraseLedgerTests
{
    [Fact]
    public void Find_ReportsWordingsRepeatedAcrossChapters_LongestFirstAndCounted()
    {
        var phrases = PhraseLedger.Find([
            (1, "The smell of wet stone filled the hall. She smiled."),
            (2, "Again the smell of wet stone. Something in her shifted."),
            (3, "The smell of wet stone, always. Something in her shifted."),
        ]);

        var top = phrases[0];
        Assert.Equal(("the smell of wet stone", 3, 3), (top.Phrase, top.Count, top.Chapters));
        // Its shorter parts are not listed separately.
        Assert.DoesNotContain(phrases, p => p.Phrase == "of wet stone");
        // Used only twice: below the threshold of 3.
        Assert.DoesNotContain(phrases, p => p.Phrase.Contains("shifted"));
    }

    [Fact]
    public void Find_IgnoresRunsOfShortWords_AndRepeatsWithinOneChapter()
    {
        var phrases = PhraseLedger.Find([
            (1, "and then he was and then he was and then he was"),
            (2, "and then he was. Grey fog crept in. Grey fog crept in. Grey fog crept in."),
        ]);
        Assert.Empty(phrases);
    }

    [Fact]
    public void In_FindsThePhrasesOfAText_IgnoringCaseAndPunctuation()
    {
        var ledger = new[] { new RepeatedPhrase("smell of wet stone", 3, 3), new RepeatedPhrase("cold iron gate", 4, 2) };
        var hits = PhraseLedger.In("The SMELL of wet stone! Nothing else.", ledger);
        Assert.Equal("smell of wet stone", Assert.Single(hits).Phrase);
    }

    [Fact]
    public void Edges_AreTheFirstAndLastSentence()
    {
        var edges = PhraseLedger.Edges(4, "# Heading\n\nRain fell. She waited.\n\nLater, the door opened. \"Come in,\" he said.");
        Assert.Equal((4, "Rain fell.", "\"Come in,\" he said."), (edges.Number, edges.First, edges.Last));
    }
}
