import { useState } from 'react'
import axios from 'axios'
import { useBookContext } from '../contexts/BookContext'
import { inBookOrder, moveChapter, moveChapterToSection, moveSection, sectionsInOrder } from '../api'
import type { Chapter, Section } from '../api'

/** One section with the chapters shown in it (a chapter not reloaded with its section yet stands alone). */
export interface ChapterGroup { section: Section | null; chapters: Chapter[] }

export const errorText = (err: unknown) =>
  axios.isAxiosError(err) ? (err.response?.data?.message ?? err.message) : String(err)

/**
 * The book's sections and chapters in order, and the moves both the Chapters page and the chapter page offer: one step
 * up or down, a chapter alone in its section moving its section, a chapter of a section of several moving within it
 * and past its ends into the neighbouring section. `showArchived` lists archived chapters in their places too.
 */
export function useChapterStructure(showArchived = false) {
  const { book, reloadStructure, isRunning } = useBookContext()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const bookId = book?.id ?? 0
  const chapters = inBookOrder(book?.chapters ?? [])
  const sections = sectionsInOrder(book?.sections ?? [])
  const visible = showArchived ? chapters : chapters.filter(c => !c.isArchived)

  const groups: ChapterGroup[] = []
  const sectionById = new Map(sections.map(s => [s.id, s]))
  for (const c of visible) {
    const s = c.sectionId != null ? sectionById.get(c.sectionId) ?? null : null
    const last = groups[groups.length - 1]
    if (last && s && last.section?.id === s.id) last.chapters.push(c)
    else groups.push({ section: s, chapters: [c] })
  }

  /** How many chapters a section holds at all (archived included): more than one makes it a box of its own. */
  const chapterCount = (s: Section | null) => s ? chapters.filter(c => c.sectionId === s.id).length : 1
  /**
   * A section of one chapter with a plan of its own (its title and plan set apart from its chapter's, e.g. a new section
   * given its own next to its first chapter's): shown as a box of its own too, so its plan can be seen and edited.
   */
  const hasOwnPlan = (s: Section | null) => {
    const own = s ? chapters.filter(c => c.sectionId === s.id) : []
    if (!s || own.length !== 1) return false
    const c = own[0]
    return s.title !== c.title || s.outline !== c.outline || s.povCharacter !== c.povCharacter
      || s.charactersInvolvedJson !== c.charactersInvolvedJson || s.plotThreadsJson !== c.plotThreadsJson
      || s.foreshadowingNotes !== c.foreshadowingNotes || s.payoffNotes !== c.payoffNotes
      || s.mustInclude !== c.mustInclude || s.innerLine !== c.innerLine || s.keepOut !== c.keepOut || s.storyDate !== c.storyDate
  }
  /** Whether a section is shown as a box around its chapters (several chapters, or a plan of its own). */
  const isBoxed = (s: Section | null) => chapterCount(s) > 1 || hasOwnPlan(s)
  const groupOf = (chapter: Chapter) => groups.find(g => g.chapters.some(c => c.id === chapter.id))
  const shownSections = groups.map(g => g.section).filter((s): s is Section => s !== null)

  /** Runs a structure change; numbers of other chapters and sections change too, so everything is reloaded. */
  const change = async (action: () => Promise<unknown>) => {
    setBusy(true)
    setError(null)
    try {
      await action()
      await reloadStructure()
    } catch (err) {
      setError(errorText(err))
    } finally {
      setBusy(false)
    }
  }

  /**
   * The place of the last written chapter: nothing may land before it (between written chapters), and written chapters
   * never move — the server refuses both.
   */
  const isWritten = (c: Chapter) => !c.isArchived && (c.content ?? '').trim().length > 0
  const frontier = Math.max(-Infinity, ...chapters.filter(isWritten).map(c => c.sortOrder))
  const first = (cs: Chapter[]) => Math.min(...cs.map(c => c.sortOrder))
  const last = (cs: Chapter[]) => Math.max(...cs.map(c => c.sortOrder))
  /** Whether moving `moving` past `passed` (up: to just before it; down: to just after it) keeps it after the frontier. */
  const staysAfterWritten = (moving: Chapter[], passed: Chapter[] | null, direction: -1 | 1) =>
    !moving.some(isWritten) && (
      passed === null ? first(moving) > frontier
        : direction < 0 ? first(passed) > frontier : last(passed) >= frontier || first(moving) > frontier)

  /** Whether a chapter can move one step that way (its section, when it is the section's only chapter). */
  const canMoveChapter = (chapter: Chapter, direction: -1 | 1) => {
    const group = groupOf(chapter)
    if (!group) return false
    const gi = groups.indexOf(group)
    const single = !group.section || chapterCount(group.section) <= 1
    if (single) {
      const passed = groups[gi + direction]
      return !!passed && staysAfterWritten(group.chapters, passed.chapters, direction)
    }
    const i = group.chapters.findIndex(c => c.id === chapter.id)
    const within = direction < 0 ? i > 0 : i < group.chapters.length - 1
    if (within) return staysAfterWritten([chapter], [group.chapters[i + direction]], direction)
    // Past the end of its section into the neighbouring one: its place in the book stays, its section changes.
    const possible = direction < 0 ? groups.slice(0, gi).some(g => g.section) : groups.slice(gi + 1).some(g => g.section)
    return possible && staysAfterWritten([chapter], null, direction)
  }

  const sectionChapters = (s: Section) => chapters.filter(c => c.sectionId === s.id)
  const canMoveSection = (section: Section, direction: -1 | 1) => {
    const i = shownSections.findIndex(s => s.id === section.id)
    const passed = direction < 0 ? (i > 0 ? shownSections[i - 1] : null) : (i >= 0 ? shownSections[i + 1] ?? null : null)
    return !!passed && staysAfterWritten(sectionChapters(section), sectionChapters(passed), direction)
  }

  /** Moves a whole section one step among the sections shown. */
  const handleMoveSection = (section: Section, direction: -1 | 1) => {
    const i = shownSections.findIndex(s => s.id === section.id)
    if (direction > 0 && i + 1 >= shownSections.length) return
    const after = direction < 0 ? (i >= 2 ? shownSections[i - 2].id : null) : shownSections[i + 1].id
    return change(() => moveSection(bookId, section.id, after))
  }

  const handleMoveChapter = (chapter: Chapter, direction: -1 | 1) => {
    const group = groupOf(chapter)
    if (!group) return
    if (!group.section) {
      // Not reloaded with its section yet: the server moves it (with its section) after the chapter two up / one down.
      const i = visible.findIndex(c => c.id === chapter.id)
      const after = direction < 0 ? (i >= 2 ? visible[i - 2].id : null) : visible[i + 1]?.id
      if (direction > 0 && after === undefined) return
      return change(() => moveChapter(bookId, chapter.id, after ?? null))
    }
    if (chapterCount(group.section) <= 1) return handleMoveSection(group.section, direction)
    const i = group.chapters.findIndex(c => c.id === chapter.id)
    const gi = groups.indexOf(group)
    const sid = group.section.id
    if (direction < 0) {
      if (i > 0) return change(() => moveChapterToSection(bookId, chapter.id, sid, i >= 2 ? group.chapters[i - 2].id : null))
      const prev = groups[gi - 1]
      if (!prev?.section) return
      const prevSid = prev.section.id
      return change(() => moveChapterToSection(bookId, chapter.id, prevSid, prev.chapters[prev.chapters.length - 1].id))
    }
    if (i < group.chapters.length - 1)
      return change(() => moveChapterToSection(bookId, chapter.id, sid, group.chapters[i + 1].id))
    const next = groups[gi + 1]
    if (!next?.section) return
    const nextSid = next.section.id
    return change(() => moveChapterToSection(bookId, chapter.id, nextSid, null))
  }

  /** A section can be broken down while none of its chapters is written. */
  const canBreakDown = (s: Section | null | undefined) => !!s && !s.isArchived && !isRunning
    && chapters.filter(c => c.sectionId === s.id && !c.isArchived).every(c => !c.content?.trim())

  const sectionOf = (chapter: Chapter) => chapter.sectionId != null ? sectionById.get(chapter.sectionId) ?? null : null

  return {
    chapters, sections, visible, groups, chapterCount, isBoxed, sectionOf,
    busy, error, setError, change,
    canMoveChapter, canMoveSection, handleMoveChapter, handleMoveSection, canBreakDown,
  }
}
