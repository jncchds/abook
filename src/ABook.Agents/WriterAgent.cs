using ABook.Core.Interfaces;
using ABook.Core.Models;
using ABook.Infrastructure.VectorStore;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

public class WriterAgent : AgentBase
{
    public WriterAgent(
        IBookRepository repo,
        ILlmProviderFactory llmFactory,
        IVectorStoreService vectorStore,
        IBookNotifier notifier,
        AgentRunStateService stateService,
        ILoggerFactory loggerFactory)
        : base(repo, llmFactory, vectorStore, notifier, stateService, loggerFactory) { }

    public async Task WriteAsync(int bookId, int chapterId, CancellationToken ct = default, string? authorInstructions = null)
    {
        var book = await Repo.GetByIdAsync(bookId)
            ?? throw new InvalidOperationException($"Book {bookId} not found.");
        var chapter = EnsureNotArchived(await Repo.GetChapterAsync(bookId, chapterId)
            ?? throw new InvalidOperationException($"Chapter {chapterId} not found."));

        chapter.Status = ChapterStatus.Writing;
        await Repo.UpdateChapterAsync(chapter);
        await ReportRunningAsync(bookId, AgentRole.Writer, chapterId, ct);

        var (client, config) = await GetChatClientAsync(bookId);

        var bible = await Repo.GetStoryBibleAsync(bookId);
        var contextBlock = await BuildWriterContextAsync(bookId, chapter, bible, config!, ct);
        var synopsesBlock = await BuildChapterSynopsesAsync(bookId, chapter.Number, ct);
        var prevEnding = await GetPreviousChapterEndingAsync(bookId, chapter.Number, paragraphCount: 3);
        var sectionContext = await BuildSectionContextAsync(bookId, chapter);
        // The author's notes for this chapter: memos with the premise, rules and style with the system prompt, the
        // state right before the outline, and a closing reminder to keep the rules.
        var notes = await ChapterNotesAsync(book, chapter);

        var basePrompt = !string.IsNullOrWhiteSpace(book.WriterSystemPrompt)
            ? InterpolateSystemPrompt(book.WriterSystemPrompt, book, bible, notes: notes)
            : InterpolateSystemPrompt(DefaultPrompts.Writer, book, bible, notes: notes);
        // Where the story stands as this chapter begins (rolled forward by the summarizer), then the author's state notes,
        // the story's time with the characters' ages and, last before the plan, the brief agreed for the chapter.
        var (cast, _) = await ChapterCastAsync(bookId, chapter);
        var user = Prompts.Current.WriterUser(chapter, synopsesBlock, authorInstructions,
            sectionContext + await StoryStateBlockAsync(bookId, chapter) + Prompts.Current.StateBlock(notes) +
            await StoryTimeBlockAsync(bookId, chapter, cast) + Prompts.Current.BriefBlock(chapter));
        // What earlier chapters already said this way: each chapter is written in a prompt of its own.
        var (phrases, edges) = await RepetitionAsync(bookId, chapter, includeChapter: false);
        user = user.TrimEnd() + "\n" + Prompts.Current.RepetitionBlock(phrases, edges);
        if (notes.Rules.Count > 0) user = user.TrimEnd() + "\n" + Prompts.Current.KeepRulesReminder;
        var messages = new List<LlmMessage>
        {
            LlmMessage.System(Prompts.Current.WriterSystem(basePrompt, book, chapter,
                contextBlock + await SeriesBlockAsync(bookId, ct) + Prompts.Current.StyleBlock(notes) + Prompts.Current.VoiceBlock(notes) +
                Prompts.Current.RulesBlock(notes), prevEnding)),
            LlmMessage.User(user),
        };

        var content = await StreamResponseAsync(client, config, messages, bookId, chapterId, AgentRole.Writer, ct);
        content = StripLeadingChapterHeading(content, chapter.Number, chapter.Title);

        var version = CreateChapterVersion(chapter, content, ChapterStatus.Review, AgentCreatedBy.Writer);
        var savedVersion = await Repo.AddChapterVersionAsync(version);

        await Notifier.NotifyChapterUpdatedAsync(bookId, chapterId, ct);
        await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.Writer, RunStates.Done, chapterId, ct);

        try { await IndexChapterAsync(bookId, chapterId, savedVersion.Id, config!, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "[Book {BookId}] Failed to index chapter version for embeddings.", bookId);
        }
    }

    /// <summary>Loads the cards, threads and prior-chapter passages relevant to this chapter and formats them.</summary>
    private async Task<string> BuildWriterContextAsync(
        int bookId, Chapter chapter, StoryBible? bible, LlmConfiguration config, CancellationToken ct)
    {
        var (cards, threads) = await ChapterCastAsync(bookId, chapter);
        var rag = await GetChapterRagAsync(bookId, chapter, config, includeRepeatedPhrases: false, ct);
        var locations = await ChapterLocationsAsync(bookId, chapter);
        // How the chapter's characters and places have changed by now: the cards tell how they started.
        return Prompts.Current.WriterContext(bible, cards, threads, rag, locations) +
               await ChangesAtAsync(bookId, chapter, cards.Select(c => c.Name).Concat(locations.Select(l => l.Name)));
    }
}
