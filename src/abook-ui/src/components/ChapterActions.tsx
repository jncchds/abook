import { useNavigate } from 'react-router-dom'
import type { Chapter } from '../api'
import { archiveChapter, clearChapterContent, restoreChapter } from '../api'
import { useBookContext } from '../contexts/BookContext'
import type { useChapterStructure } from '../hooks/useChapterStructure'
import ActionMenu from './ActionMenu'
import type { MenuGroups } from './ActionMenu'
import { WriteChapterButton } from './WriteButtons'
import { askBreakDown, isCheckable } from '../utils/chapterRuns'

type Structure = ReturnType<typeof useChapterStructure>

/** Where a new chapter goes: a section of its own after this chapter's, or this chapter's section, right after it. */
export type AddKind = 'after' | 'inSection'

/**
 * The actions of one chapter — the same on the Chapters page and on the chapter page, in both modes: ✍️ Write /
 * Rewrite on screen, everything else in the ⋯ menu (runs, editing, order, clearing and archiving). The pages differ
 * only in how they open an editor or a form: `onEdit` / `onHistory` / `onAdd` when the page has it in place,
 * otherwise the menu goes to the page that does.
 */
export default function ChapterActions({ chapter, structure, onEdit, onHistory, onAdd, onArchived }: {
  chapter: Chapter
  structure: Structure
  onEdit?: () => void
  onHistory?: () => void
  onAdd?: (kind: AddKind) => void
  onArchived?: () => void
}) {
  const navigate = useNavigate()
  const {
    book, setBook, canEdit, isRunning, illustrations,
    handleChapterRun, handleSectionRun, handlePlanIllustrations, handleRenderIllustrations,
  } = useBookContext()
  if (!book) return null
  const bookId = book.id
  const page = `/books/${bookId}/chapters/${chapter.id}`
  const hasText = !!chapter.content?.trim()
  const section = structure.sectionOf(chapter)
  const single = structure.chapterCount(section) <= 1
  const scenes = illustrations.filter(i => i.kind === 'Scene' && i.chapterId === chapter.id)
  const unrendered = scenes.filter(i => i.status !== 'Rendered').length
  const idle = !isRunning && !chapter.isArchived
  const { busy } = structure

  const add = (kind: AddKind) => onAdd ? onAdd(kind) : navigate(`/books/${bookId}/chapters?add=${kind}&chapter=${chapter.id}`)

  const clear = async () => {
    if (!confirm(`Clear the text of Chapter ${chapter.number}: "${chapter.title}" and set it back to Outlined? The outline is kept.`)) return
    const r = await clearChapterContent(bookId, chapter)
    setBook(prev => prev ? { ...prev, chapters: (prev.chapters ?? []).map(c => c.id === r.data.id ? r.data : c) } : prev)
  }
  const archive = async () => {
    if (!confirm(`Archive Chapter ${chapter.number}: "${chapter.title}"${single ? ' with its section' : ''}? It keeps its place and can be restored from the Chapters page; the chapters after it are renumbered.`)) return
    await structure.change(() => archiveChapter(bookId, chapter.id))
    onArchived?.()
  }

  if (chapter.isArchived) {
    const groups: MenuGroups = [
      [{ label: '📜 Version history', onClick: () => onHistory ? onHistory() : navigate(`${page}?history=1`) }],
      canEdit ? [
        { label: '↑ Move up', disabled: busy || !structure.canMoveChapter(chapter, -1), onClick: () => structure.handleMoveChapter(chapter, -1) },
        { label: '↓ Move down', disabled: busy || !structure.canMoveChapter(chapter, 1), onClick: () => structure.handleMoveChapter(chapter, 1) },
      ] : [],
    ]
    return (
      <div className="item-actions">
        {canEdit && <button className="btn-sm" title="Bring the chapter back here" disabled={busy}
          onClick={() => structure.change(() => restoreChapter(bookId, chapter.id))}>♻ Restore</button>}
        <ActionMenu groups={groups} />
      </div>
    )
  }

  const groups: MenuGroups = [
    [
      idle && hasText && { label: '🖋 Edit prose', onClick: () => handleChapterRun('edit', chapter.id),
        title: book.mode === 'Interactive'
          ? 'Revise the prose in the book chat (a polish); it is checked afterwards and can be undone'
          : "Have the Editor polish this chapter's prose" },
      idle && isCheckable(book.mode, chapter) && { label: '🔍 Check', onClick: () => handleChapterRun('check', chapter.id),
        title: book.mode === 'Interactive'
          ? 'Check this chapter against the Story Bible, characters and the chapters before it; the fixes come as suggestions in the book chat'
          : 'Check this chapter against the Story Bible, characters and the chapters before it; findings arrive in Agent Messages' },
      canEdit && single && section && structure.canBreakDown(section) && { label: '⋔ Break down',
        title: 'Have the planner divide this section into several chapters',
        onClick: () => askBreakDown(section, n => handleSectionRun('breakdown', section.id, n)) },
    ],
    [
      idle && hasText && { label: '🎨 Plan illustrations', title: "Have the LLM plan this chapter's illustrations (prompts and positions)",
        onClick: () => {
          if (scenes.some(i => !i.imageId) && !confirm("Re-plan this chapter's illustrations? Planned ones that were never rendered are replaced.")) return
          handlePlanIllustrations('Chapter', chapter.id)
        } },
      idle && unrendered > 0 && { label: `▶ Render ${unrendered} illustration${unrendered === 1 ? '' : 's'}`,
        title: "Render this chapter's illustrations with the image model (unload the LLM first if VRAM is short)",
        onClick: () => handleRenderIllustrations('Chapter', chapter.id) },
    ],
    [
      canEdit && { label: '✎ Edit text and outline', onClick: () => onEdit ? onEdit() : navigate(`${page}?edit=1`) },
      { label: '📜 Version history', onClick: () => onHistory ? onHistory() : navigate(`${page}?history=1`) },
      canEdit && { label: '✂ Split in two', title: 'Split this chapter in two by its outline', onClick: () => navigate(`${page}?split=1`) },
    ],
    canEdit ? [
      { label: '↑ Move up', disabled: busy || !structure.canMoveChapter(chapter, -1), onClick: () => structure.handleMoveChapter(chapter, -1),
        title: single ? 'Move up' : 'Move up (past the first chapter: into the section before)' },
      { label: '↓ Move down', disabled: busy || !structure.canMoveChapter(chapter, 1), onClick: () => structure.handleMoveChapter(chapter, 1),
        title: single ? 'Move down' : 'Move down (past the last chapter: into the section after)' },
      { label: '＋ New section after', title: 'Add a new section (with one chapter) after this one', onClick: () => add('after') },
      { label: '＋ Chapter in this section', title: 'Add another chapter to this section, right after this chapter', onClick: () => add('inSection') },
    ] : [],
    canEdit ? [
      hasText && { label: '↺ Clear text', danger: true, title: 'Clear the text and set the chapter back to Outlined (the outline is kept)', onClick: clear },
      { label: '🗄 Archive', danger: true, disabled: busy, title: single ? 'Archive (with its section; it keeps its place)' : 'Archive chapter (it keeps its place)', onClick: archive },
    ] : [],
  ]

  return (
    <div className="item-actions">
      <WriteChapterButton chapter={chapter} />
      <ActionMenu groups={groups} />
    </div>
  )
}
