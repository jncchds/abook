import type { Chapter, Section } from '../api'

/** A written chapter can be checked: with prose, and in an Autonomous book through with writing (Review or Done). */
export const isCheckable = (mode: string | undefined, c: Chapter) =>
  !!c.content?.trim() && (mode === 'Interactive' || c.status === 'Done' || c.status === 'Review')

/**
 * Asks how many chapters to break a section into, then calls `run` with it (undefined = the planner decides). Nothing
 * happens when cancelled or the number is wrong.
 */
export function askBreakDown(section: Section, run: (n: number | undefined) => void) {
  const answer = prompt(`Break Section ${section.number} "${section.title}" into how many chapters?\nLeave empty to let the planner decide (2–4).`, '')
  if (answer === null) return
  const n = answer.trim() ? Number(answer) : undefined
  if (n !== undefined && (!Number.isInteger(n) || n < 1 || n > 10)) { alert('Enter a whole number from 1 to 10.'); return }
  run(n)
}
