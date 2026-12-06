namespace ABook.Core.Models;

/// <param name="LastMovedSection">The section the thread last moved in (or was introduced in); null when unknown.</param>
/// <param name="SectionsQuiet">How many sections have been written since — only for active threads; null when unknown.</param>
public sealed record ThreadPace(int? LastMovedSection, int? SectionsQuiet)
{
    /// <summary>An active thread quiet for this many sections is flagged as dormant.</summary>
    public const int DormantAfter = 3;
    public bool IsDormant => SectionsQuiet >= DormantAfter;
}

public static class PlotThreadPace
{
    /// <summary>
    /// How long a thread has been quiet: sections (by <see cref="Section.Number"/>) between the one it last moved in —
    /// <see cref="PlotThread.LastAdvancedChapterId"/>'s section, or the section it was introduced in — and the section of
    /// the last written chapter. Computed, never stored.
    /// </summary>
    public static ThreadPace Of(PlotThread thread, IReadOnlyList<Chapter> chapters, IReadOnlyList<Section> sections)
    {
        var sectionNumber = sections.Where(s => !s.IsArchived).ToDictionary(s => s.Id, s => s.Number);
        int? SectionOf(Chapter? c) => c?.SectionId is int id && sectionNumber.TryGetValue(id, out var n) ? n : null;

        var active = chapters.Where(c => !c.IsArchived).ToList();
        var moved = thread.LastAdvancedChapterId is int chapterId ? SectionOf(active.FirstOrDefault(c => c.Id == chapterId)) : null;
        moved ??= thread.IntroducedChapterNumber;
        var current = SectionOf(active.Where(ChapterOrdering.IsWritten).MaxBy(c => c.SortOrder));
        if (moved is null || current is null || thread.Status != PlotThreadStatus.Active) return new(moved, null);
        return new(moved, Math.Max(0, current.Value - moved.Value));
    }

    public static IReadOnlyDictionary<int, ThreadPace> Of(IEnumerable<PlotThread> threads, IReadOnlyList<Chapter> chapters, IReadOnlyList<Section> sections) =>
        threads.ToDictionary(t => t.Id, t => Of(t, chapters, sections));
}
