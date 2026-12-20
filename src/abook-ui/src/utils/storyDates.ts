/**
 * Dates inside the story ("2011", "2011-09", "2011-09-14") and the ages worked out from them — the same rules as the
 * server's StoryDates.cs. Anything else is shown as typed, but gives no age.
 */
const range = (text?: string | null): [number, number] | null => {
  const m = /^\s*(\d{1,4})(?:-(\d{1,2}))?(?:-(\d{1,2}))?\s*$/.exec(text ?? '')
  if (!m) return null
  const year = Number(m[1])
  const month = m[2] ? Number(m[2]) : null
  const day = m[3] ? Number(m[3]) : null
  if (year < 1 || (month !== null && (month < 1 || month > 12))) return null
  const leap = (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0
  const lastDay = (mo: number) => [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31][mo - 1]
  if (day !== null && (day < 1 || day > lastDay(month!))) return null
  // yyyymmdd numbers compare like dates, and whole years come out of a plain subtraction.
  const at = (mo: number, d: number) => year * 10000 + mo * 100 + d
  return [at(month ?? 1, day ?? 1), at(month ?? 12, day ?? lastDay(month ?? 12))]
}

/** Whether a typed date is empty or in a form ages can be worked out from. */
export const isStoryDate = (text?: string | null) => !text?.trim() || range(text) !== null

/** "16", or "15–16" when the dates are not precise enough to tell; null when it can't be known. */
export const ageAt = (birthDate?: string | null, storyDate?: string | null): string | null => {
  const born = range(birthDate)
  const then = range(storyDate)
  if (!born || !then || then[1] < born[0]) return null
  const youngest = Math.max(0, Math.floor((then[0] - born[1]) / 10000))
  const oldest = Math.floor((then[1] - born[0]) / 10000)
  return youngest === oldest ? `${oldest}` : `${youngest}–${oldest}`
}
