import { useState } from 'react'
import axios from 'axios'
import { archiveStoryChange, createStoryChange } from '../api'
import type { Chapter, StoryChange } from '../api'
import { useT } from '../i18n'

interface Props {
  bookId: number
  /** The book's chapters (archived ones are left out of the picker and the list). */
  chapters: Chapter[]
  /** All the book's changes; the panel shows the subject's own. */
  changes: StoryChange[]
  setChanges: React.Dispatch<React.SetStateAction<StoryChange[]>>
  characterCardId?: number
  locationCardId?: number
  editable: boolean
}

/**
 * "Changes over the book" on a character or location card: what is true of it from a chapter on. The card tells how it
 * starts; each change holds from its chapter, so earlier chapters showing the old state are not contradictions.
 */
export default function StoryChangesPanel({ bookId, chapters, changes, setChanges, characterCardId, locationCardId, editable }: Props) {
  const t = useT()
  const [adding, setAdding] = useState(false)
  const [fromChapterId, setFromChapterId] = useState<number | ''>('')
  const [description, setDescription] = useState('')
  const [saving, setSaving] = useState(false)

  const active = chapters.filter(c => !c.isArchived).sort((a, b) => a.sortOrder - b.sortOrder)
  const byId = new Map(active.map(c => [c.id, c]))
  const own = changes
    .filter(c => !c.isArchived && byId.has(c.fromChapterId)
      && (characterCardId != null ? c.characterCardId === characterCardId : c.locationCardId === locationCardId))
    .sort((a, b) => byId.get(a.fromChapterId)!.sortOrder - byId.get(b.fromChapterId)!.sortOrder || a.id - b.id)

  if (own.length === 0 && !editable) return null
  const fail = (err: unknown) => alert(axios.isAxiosError(err) ? (err.response?.data?.message ?? err.message) : String(err))

  const save = async () => {
    if (fromChapterId === '' || !description.trim()) return
    setSaving(true)
    try {
      const r = await createStoryChange(bookId, { characterCardId, locationCardId, fromChapterId, description })
      setChanges(prev => [...prev, r.data])
      setAdding(false); setDescription(''); setFromChapterId('')
    } catch (err) { fail(err) } finally { setSaving(false) }
  }

  return (
    <div className="story-changes" style={{ marginTop: '0.5rem' }}>
      {own.length > 0 && <p className="blc-premise" title={t('changes.hint')}><em>{t('changes.title')}:</em></p>}
      {own.map(c => (
        <div key={c.id} className="blc-premise" style={{ display: 'flex', gap: '0.5rem', alignItems: 'baseline' }}>
          <span style={{ flex: 1 }}>
            <strong>{t('changes.fromChapter', { n: byId.get(c.fromChapterId)!.number })}</strong> {c.description}
          </span>
          {editable && (
            <button className="btn-sm btn-ghost" title={t('changes.archive')} onClick={async () => {
              try { const r = await archiveStoryChange(bookId, c.id); setChanges(prev => prev.map(p => p.id === c.id ? r.data : p)) }
              catch (err) { fail(err) }
            }}>🗄</button>
          )}
        </div>
      ))}
      {editable && !adding && active.length > 0 && (
        <button className="btn-sm btn-ghost" title={t('changes.hint')} onClick={() => setAdding(true)}>+ {t('changes.add')}</button>
      )}
      {adding && (
        <div className="char-edit-form">
          <label>{t('changes.chapter')}
            <select value={fromChapterId} onChange={e => setFromChapterId(e.target.value ? Number(e.target.value) : '')}>
              <option value="">—</option>
              {active.map(c => <option key={c.id} value={c.id}>{c.number}. {c.title}</option>)}
            </select>
          </label>
          <label>{t('changes.description')}
            <textarea rows={2} placeholder={t('changes.placeholder')} value={description} onChange={e => setDescription(e.target.value)} />
          </label>
          <div className="actions">
            <button disabled={saving || fromChapterId === '' || !description.trim()} onClick={save}>{saving ? t('common.saving') : t('common.save')}</button>
            <button className="btn-ghost" onClick={() => setAdding(false)}>{t('common.cancel')}</button>
          </div>
        </div>
      )}
    </div>
  )
}
