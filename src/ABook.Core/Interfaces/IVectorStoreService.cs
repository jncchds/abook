namespace ABook.Core.Interfaces;

public interface IVectorStoreService
{
    Task EnsureCollectionAsync(int bookId, CancellationToken ct = default);
    Task UpsertChunkAsync(int bookId, int chapterId, int chapterNumber, int chunkIndex, string text, ReadOnlyMemory<float> embedding, CancellationToken ct = default, int? chapterVersionId = null);
    /// <param name="beforeSortOrder">
    /// Only passages of this book's chapters placed before it (<see cref="Models.Chapter.SortOrder"/>): what the story
    /// has told by then. Ancestor books' passages are always included. Null = the whole book.
    /// </param>
    Task<IEnumerable<ChunkResult>> SearchAsync(int bookId, ReadOnlyMemory<float> queryEmbedding, int topK = 5, IReadOnlyCollection<int>? scopeBookIds = null, CancellationToken ct = default,
        int? beforeSortOrder = null);
    Task<int> CountChunksAsync(int bookId, CancellationToken ct = default);
    Task DeleteChapterChunksAsync(int bookId, int chapterId, CancellationToken ct = default);
    Task DeleteVersionChunksAsync(int bookId, int chapterVersionId, CancellationToken ct = default);
    Task DeleteCollectionAsync(int bookId, CancellationToken ct = default);
}

/// <param name="BookId">The book the passage is from: an earlier book of the series, or the one searched.</param>
public record ChunkResult(int ChapterId, int ChapterNumber, int ChunkIndex, string Text, float Score, int BookId = 0);
