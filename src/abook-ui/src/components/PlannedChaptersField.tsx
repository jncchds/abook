import { useState } from 'react'
import { RECOMMENDED_MAX_SECTION_CHAPTERS, updateSection } from '../api'
import type { Section } from '../api'
import { useBookContext } from '../contexts/BookContext'
import { useT } from '../i18n'

/**
 * How many chapters a section is planned for, edited in place: saved on Enter or when the field loses focus. Any whole
 * number from 1 up; above the recommended maximum it warns. Read-only (shown only above 1) for viewers and archived
 * sections. `change` runs the save as a structure change (reloads sections and chapters).
 */
export default function PlannedChaptersField({ section, change, busy }: {
  section: Section
  change: (action: () => Promise<unknown>) => Promise<void>
  busy: boolean
}) {
  const { book, canEdit } = useBookContext()
  const t = useT()
  const [draft, setDraft] = useState<string | null>(null)
  const planned = section.plannedChapters ?? 1
  const editable = canEdit && !section.isArchived

  if (!editable)
    return planned > 1 ? <span className="blc-genre">{t('chapters.plannedFor', { count: planned })}</span> : null

  const value = draft ?? String(planned)
  const n = Number(value)
  const valid = Number.isInteger(n) && n >= 1
  const save = () => {
    if (draft === null) return
    setDraft(null)
    if (!valid || n === planned || !book) return
    void change(() => updateSection(book.id, section.id, { plannedChapters: n }))
  }

  return (
    <span className="planned-chapters" title={t('chapters.plannedChaptersHint')} onClick={e => e.stopPropagation()}>
      <label>
        {t('chapters.plannedChapters')}
        <input type="number" min={1} step={1} value={value} disabled={busy}
          aria-invalid={!valid}
          onChange={e => setDraft(e.target.value)}
          onBlur={save}
          onKeyDown={e => {
            if (e.key === 'Enter') (e.target as HTMLInputElement).blur()
            if (e.key === 'Escape') setDraft(null)
          }} />
      </label>
      {valid && n > RECOMMENDED_MAX_SECTION_CHAPTERS && (
        <span className="planned-chapters-warning" role="note">⚠ {t('chapters.plannedChaptersMany', { max: RECOMMENDED_MAX_SECTION_CHAPTERS })}</span>
      )}
    </span>
  )
}
