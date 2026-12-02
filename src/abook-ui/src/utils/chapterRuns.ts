import { RECOMMENDED_MAX_SECTION_CHAPTERS } from '../api'
import type { Chapter, Section } from '../api'
import type { TFunction } from '../i18n'

/** A written chapter can be checked: with prose, and in an Autonomous book through with writing (Review or Done). */
export const isCheckable = (mode: string | undefined, c: Chapter) =>
  !!c.content?.trim() && (mode === 'Interactive' || c.status === 'Done' || c.status === 'Review')

/**
 * Asks how many chapters to break a section into (offering its planned count when above 1), then calls `run` with it
 * (undefined = the server's default: the planned count when above 1, else the planner decides). Any whole number from
 * 1 up; above the recommended maximum it asks to confirm. Nothing happens when cancelled or the number is wrong.
 */
export function askBreakDown(section: Section, run: (n: number | undefined) => void, t: TFunction) {
  const max = RECOMMENDED_MAX_SECTION_CHAPTERS
  const planned = section.plannedChapters > 1 ? String(section.plannedChapters) : ''
  const question = t('breakDown.prompt', { n: section.number, title: section.title, max })
    + (planned ? '' : '\n' + t('breakDown.promptEmpty'))
  const answer = prompt(question, planned)
  if (answer === null) return
  const n = answer.trim() ? Number(answer) : undefined
  if (n !== undefined && (!Number.isInteger(n) || n < 1)) { alert(t('breakDown.invalid')); return }
  if (n !== undefined && n > max && !confirm(t('breakDown.many', { max, count: n }))) return
  run(n)
}
