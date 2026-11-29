import type { Chapter, Section } from '../api'
import { useBookContext } from '../contexts/BookContext'

/**
 * The one ✍️ Write / Rewrite of a chapter, wherever it shows (Chapters page, chapter page). What it does follows the
 * book's mode (the server decides): Interactive books write in the book chat, Autonomous books run Write Book's cycle
 * — pre-check, write, check, fixes. Asks before rewriting, and (in `handleChapterRun`) before skipping unwritten
 * chapters. Hidden while a run is active and for archived chapters.
 */
export function WriteChapterButton({ chapter, className = 'btn-sm' }: { chapter: Chapter; className?: string }) {
  const { book, isRunning, handleChapterRun } = useBookContext()
  if (!book || isRunning || chapter.isArchived) return null
  const hasText = !!chapter.content?.trim()
  return (
    <button className={className} onClick={() => {
      if (hasText && !confirm(`Write Chapter ${chapter.number} again from its outline? The current text stays in its version history.`)) return
      handleChapterRun('write', chapter.id)
    }} title={book.mode === 'Interactive'
      ? 'Write this chapter in the book chat from its outline; it is checked and the fixes are offered as suggestions'
      : 'Write this chapter from its outline as Write Book does: pre-check, write, check and fixes'}>
      {hasText ? '✍️ Rewrite' : '✍️ Write'}
    </button>
  )
}

/**
 * The one ✍️ Write section: its chapters not written yet, one after another, each checked before the next. Only for a
 * section of several chapters — a one-chapter section is written with its chapter's ✍️ Write.
 */
export function WriteSectionButton({ section, chapters }: { section: Section; chapters: Chapter[] }) {
  const { book, isRunning, handleSectionRun } = useBookContext()
  if (!book || isRunning || section.isArchived) return null
  const own = chapters.filter(c => c.sectionId === section.id && !c.isArchived)
  const interactive = book.mode === 'Interactive'
  const toWrite = own.filter(c => interactive ? !c.content?.trim() : c.status !== 'Done').length
  if (own.length < 2 || toWrite === 0) return null
  return (
    <button className="btn-sm" onClick={() => handleSectionRun('write', section.id)}
      title={`Write the section's ${toWrite} unwritten chapter${toWrite === 1 ? '' : 's'} one after another, each checked before the next` +
        (interactive ? ' — in the book chat' : ', as Write Book does')}>
      ✍️ Write section
    </button>
  )
}
