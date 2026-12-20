import type { ReactNode } from 'react'
import type { Chapter, CharacterCard, PlanBrief } from '../api'
import { ageAt, isStoryDate } from '../utils/storyDates'
import { useT } from '../i18n'

/** The brief's inputs: what the text must contain, the inner line, what stays out, and when it happens. */
export function BriefFields({ value, onChange }: { value: PlanBrief; onChange: (change: Partial<PlanBrief>) => void }) {
  const t = useT()
  return (
    <>
      <label>{t('brief.mustInclude')}
        <textarea rows={5} value={value.mustInclude} onChange={e => onChange({ mustInclude: e.target.value })} />
        <span className="hint">{t('brief.mustIncludeHint')}</span>
      </label>
      <label>{t('brief.innerLine')}
        <textarea rows={3} value={value.innerLine} onChange={e => onChange({ innerLine: e.target.value })} />
        <span className="hint">{t('brief.innerLineHint')}</span>
      </label>
      <label>{t('brief.keepOut')}
        <textarea rows={2} value={value.keepOut} onChange={e => onChange({ keepOut: e.target.value })} />
        <span className="hint">{t('brief.keepOutHint')}</span>
      </label>
      <label>{t('brief.storyDate')}
        <input value={value.storyDate} placeholder="2011-09" onChange={e => onChange({ storyDate: e.target.value })} />
        <span className="hint">{t(isStoryDate(value.storyDate) ? 'brief.storyDateHint' : 'brief.dateNotReadable')}</span>
      </label>
    </>
  )
}

const lines = (text?: string) => (text ?? '').split('\n').map(l => l.replace(/^\s*[-•*]\s+/, '').trim()).filter(Boolean)

/** A brief as read; nothing when it is empty. */
export function BriefView({ plan }: { plan: PlanBrief }) {
  const t = useT()
  const items = lines(plan.mustInclude)
  if (items.length === 0 && !plan.innerLine && !plan.keepOut) return null
  return (
    <details className="item-more" open>
      <summary>{t('brief.title')}</summary>
      {items.length > 0 && <><p><em>{t('brief.mustInclude')}:</em></p><ul>{items.map((l, i) => l.startsWith('~ ')
        ? <li key={i}>{l.slice(2)} <span className="hint">({t('brief.planned')})</span></li>
        : <li key={i}>{l}</li>)}</ul></>}
      {plan.innerLine && <p className="pre-line"><em>{t('brief.innerLine')}:</em> {plan.innerLine}</p>}
      {plan.keepOut && <p className="pre-line"><em>{t('brief.keepOut')}:</em> {plan.keepOut}</p>}
    </details>
  )
}

/** When the chapter happens, with the age of every character whose birth date is known. */
export function StoryTime({ chapter, characters }: { chapter: Chapter; characters: CharacterCard[] }) {
  const t = useT()
  if (!chapter.storyDate) return null
  const ages = characters.filter(c => !c.isArchived)
    .map(c => ({ name: c.name, age: ageAt(c.birthDate, chapter.storyDate) })).filter(a => a.age !== null)
  return (
    <span className="ch-meta-item"><strong>{t('brief.when')}:</strong> {chapter.storyDate}
      {ages.length > 0 && <> ({ages.map(a => `${a.name} ${a.age}`).join(', ')})</>}
    </span>
  )
}

/** What the next chapter starts from: the state after this one, what the characters carry inside, their relationships. */
export function StoryPoint({ chapter }: { chapter: Chapter }) {
  const t = useT()
  const part = (label: string, text?: string): ReactNode => {
    const items = lines(text)
    return items.length > 0 && <><p><em>{label}:</em></p><ul>{items.map((l, i) => <li key={i}>{l}</li>)}</ul></>
  }
  if (!chapter.stateAfter && !chapter.innerAfter && !chapter.relationshipsAfter) return null
  return (
    <details className="item-more">
      <summary>{t('brief.afterChapter')}</summary>
      {part(t('brief.inner'), chapter.innerAfter)}
      {part(t('brief.relationships'), chapter.relationshipsAfter)}
      {part(t('brief.state'), chapter.stateAfter)}
    </details>
  )
}

/**
 * One character through the book: what they carry inside and how they stand with others after each written chapter, with
 * their age. Lines are found by the name they start with (the full name or its first word).
 */
export function CharacterJourney({ character, chapters }: { character: CharacterCard; chapters: Chapter[] }) {
  const t = useT()
  const names = [character.name, character.name.split(/\s+/)[0]].map(n => n.toLowerCase())
  const isAbout = (line: string) => names.includes(line.split(/:|→|->/)[0].trim().toLowerCase())
  const steps = chapters.filter(c => !c.isArchived && c.content?.trim())
    .map(c => ({ c, age: ageAt(character.birthDate, c.storyDate), own: [...lines(c.innerAfter), ...lines(c.relationshipsAfter)].filter(isAbout) }))
    .filter(s => s.own.length > 0)
  if (steps.length === 0) return null
  return (
    <details className="item-more">
      <summary>{t('brief.journey')}</summary>
      {steps.map(({ c, age, own }) => (
        <div key={c.id}>
          <p><em>{t('chapter.short', { n: c.number })}{c.storyDate && ` · ${c.storyDate}`}{age && ` · ${t('brief.age', { age })}`}</em></p>
          <ul>{own.map((l, i) => <li key={i}>{l}</li>)}</ul>
        </div>
      ))}
    </details>
  )
}
