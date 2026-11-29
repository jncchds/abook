import type { Chapter, Section } from '../api'
import type { TFunction } from '../i18n'

/** A written chapter can be checked: with prose, and in an Autonomous book through with writing (Review or Done). */
export const isCheckable = (mode: string | undefined, c: Chapter) =>
  !!c.content?.trim() && (mode === 'Interactive' || c.status === 'Done' || c.status === 'Review')

/**
 * Asks how many chapters to break a section into, then calls `run` with it (undefined = the planner decides). Nothing
 * happens when cancelled or the number is wrong.
 */
export function askBreakDown(section: Section, run: (n: number | undefined) => void, t: TFunction) {
  const answer = prompt(t('breakDown.prompt', { n: section.number, title: section.title }), '')
  if (answer === null) return
  const n = answer.trim() ? Number(answer) : undefined
  if (n !== undefined && (!Number.isInteger(n) || n < 1 || n > 10)) { alert(t('breakDown.invalid')); return }
  run(n)
}
