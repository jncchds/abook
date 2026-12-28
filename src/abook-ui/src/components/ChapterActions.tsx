import { useNavigate } from 'react-router-dom'
import type { Chapter } from '../api'
import { archiveChapter, clearChapterContent, restoreChapter, mergeChapter, inBookOrder } from '../api'
import { useBookContext } from '../contexts/BookContext'
import type { useChapterStructure } from '../hooks/useChapterStructure'
import ActionMenu from './ActionMenu'
import type { MenuGroups } from './ActionMenu'
import { WriteChapterButton } from './WriteButtons'
import { askBreakDown, isCheckable } from '../utils/chapterRuns'
import { useT } from '../i18n'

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
  const t = useT()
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
    if (!confirm(t('chapterMenu.clearConfirm', { n: chapter.number, title: chapter.title }))) return
    const r = await clearChapterContent(bookId, chapter)
    setBook(prev => prev ? { ...prev, chapters: (prev.chapters ?? []).map(c => c.id === r.data.id ? r.data : c) } : prev)
  }
  const archive = async () => {
    if (!confirm(t(single ? 'chapterMenu.archiveWithSectionConfirm' : 'chapterMenu.archiveConfirm', { n: chapter.number, title: chapter.title }))) return
    await structure.change(() => archiveChapter(bookId, chapter.id))
    onArchived?.()
  }
  const nextChapter = inBookOrder(book.chapters ?? []).find(c => !c.isArchived && c.sortOrder > chapter.sortOrder)
  const mergeWithNext = async () => {
    if (!nextChapter) return
    if (!confirm(t('chapterMenu.mergeConfirm', { title: chapter.title, nextTitle: nextChapter.title }))) return
    await structure.change(() => mergeChapter(bookId, chapter.id, nextChapter.id))
  }

  if (chapter.isArchived) {
    const groups: MenuGroups = [
      [{ label: `📜 ${t('chapterMenu.versionHistory')}`, onClick: () => onHistory ? onHistory() : navigate(`${page}?history=1`) }],
      canEdit ? [
        { label: `↑ ${t('chapterMenu.moveUp')}`, disabled: busy || !structure.canMoveChapter(chapter, -1), onClick: () => structure.handleMoveChapter(chapter, -1) },
        { label: `↓ ${t('chapterMenu.moveDown')}`, disabled: busy || !structure.canMoveChapter(chapter, 1), onClick: () => structure.handleMoveChapter(chapter, 1) },
      ] : [],
    ]
    return (
      <div className="item-actions">
        {canEdit && <button className="btn-sm" title={t('chapterMenu.restoreHint')} disabled={busy}
          onClick={() => structure.change(() => restoreChapter(bookId, chapter.id))}>♻ {t('common.restore')}</button>}
        <ActionMenu groups={groups} />
      </div>
    )
  }

  const groups: MenuGroups = [
    [
      idle && hasText && { label: `🖋 ${t('chapterMenu.editProse')}`, onClick: () => handleChapterRun('edit', chapter.id),
        title: book.mode === 'Interactive' ? t('chapterMenu.editProseHintInteractive') : t('chapterMenu.editProseHintAutonomous') },
      idle && isCheckable(book.mode, chapter) && { label: `🔍 ${t('chapterMenu.check')}`, onClick: () => handleChapterRun('check', chapter.id),
        title: book.mode === 'Interactive' ? t('chapterMenu.checkHintInteractive') : t('chapterMenu.checkHintAutonomous') },
      idle && hasText && book.mode === 'Interactive' && { label: `📝 ${t('chapterMenu.summarize')}`,
        onClick: () => handleChapterRun('summarize', chapter.id), title: t('chapterMenu.summarizeHint') },
      canEdit && single && section && structure.canBreakDown(section) && { label: `⋔ ${t('chapterMenu.breakDown')}`,
        title: t('chapterMenu.breakDownHint'),
        onClick: () => askBreakDown(section, n => handleSectionRun('breakdown', section.id, n), t) },
    ],
    [
      idle && hasText && { label: `🎨 ${t('chapterMenu.planIllustrations')}`, title: t('chapterMenu.planIllustrationsHint'),
        onClick: () => {
          if (scenes.some(i => !i.imageId) && !confirm(t('chapterMenu.replanConfirm'))) return
          handlePlanIllustrations('Chapter', chapter.id)
        } },
      idle && unrendered > 0 && { label: `▶ ${t('chapterMenu.renderIllustrations', { count: unrendered })}`,
        title: t('chapterMenu.renderIllustrationsHint'),
        onClick: () => handleRenderIllustrations('Chapter', chapter.id) },
    ],
    [
      canEdit && { label: `✎ ${t('chapterMenu.editTextOutline')}`, onClick: () => onEdit ? onEdit() : navigate(`${page}?edit=1`) },
      { label: `📜 ${t('chapterMenu.versionHistory')}`, onClick: () => onHistory ? onHistory() : navigate(`${page}?history=1`) },
      canEdit && { label: `✂ ${t('chapterMenu.split')}`, title: t('chapterMenu.splitHint'), onClick: () => navigate(`${page}?split=1`) },
      canEdit && nextChapter && { label: `⧉ ${t('chapterMenu.mergeWithNext')}`, title: t('chapterMenu.mergeWithNextHint'), onClick: mergeWithNext },
    ],
    canEdit ? [
      { label: `↑ ${t('chapterMenu.moveUp')}`, disabled: busy || !structure.canMoveChapter(chapter, -1), onClick: () => structure.handleMoveChapter(chapter, -1),
        title: single ? t('chapterMenu.moveUp') : t('chapterMenu.moveUpInSection') },
      { label: `↓ ${t('chapterMenu.moveDown')}`, disabled: busy || !structure.canMoveChapter(chapter, 1), onClick: () => structure.handleMoveChapter(chapter, 1),
        title: single ? t('chapterMenu.moveDown') : t('chapterMenu.moveDownInSection') },
      { label: `＋ ${t('chapterMenu.newSectionAfter')}`, title: t('chapterMenu.newSectionAfterHint'), onClick: () => add('after') },
      { label: `＋ ${t('chapterMenu.chapterInSection')}`, title: t('chapterMenu.chapterInSectionHint'), onClick: () => add('inSection') },
    ] : [],
    canEdit ? [
      hasText && { label: `↺ ${t('chapterMenu.clearText')}`, danger: true, title: t('chapterMenu.clearTextHint'), onClick: clear },
      idle && hasText && { label: `🧹 ${t('chapterMenu.cleanRewrite')}`, danger: true, title: t('chapterMenu.cleanRewriteHint'),
        onClick: () => { if (confirm(t('chapterMenu.cleanRewriteConfirm', { n: chapter.number, title: chapter.title }))) handleChapterRun('cleanrewrite', chapter.id) } },
      { label: `🗄 ${t('common.archive')}`, danger: true, disabled: busy, title: single ? t('chapterMenu.archiveWithSectionHint') : t('chapterMenu.archiveHint'), onClick: archive },
    ] : [],
  ]

  return (
    <div className="item-actions">
      <WriteChapterButton chapter={chapter} />
      <ActionMenu groups={groups} />
    </div>
  )
}
