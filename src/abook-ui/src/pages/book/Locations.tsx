import { useEffect, useState } from 'react'
import axios from 'axios'
import { useBookContext } from '../../contexts/BookContext'
import { getLocations, createLocation, updateLocation, archiveLocation, restoreLocation } from '../../api'
import type { LocationCard, LocationInput } from '../../api'
import ActionMenu from '../../components/ActionMenu'
import StoryChangesPanel from '../../components/StoryChangesPanel'
import { useStoryChanges } from '../../hooks/useStoryChanges'
import { useT } from '../../i18n'

const EMPTY: LocationInput = { name: '', description: '', rules: '', notes: '' }

/** The book's places and their rules: what always holds there. The writer, editor and checker get the ones a chapter names. */
export default function Locations() {
  const { book, canEdit } = useBookContext()
  const tr = useT()
  const bookId = book?.id
  const [storyChanges, setStoryChanges] = useStoryChanges(bookId)

  const [locations, setLocations] = useState<LocationCard[]>([])
  const [loading, setLoading] = useState(true)
  const [editingId, setEditingId] = useState<number | 'new' | null>(null)
  const [form, setForm] = useState<LocationInput>(EMPTY)
  const [saving, setSaving] = useState(false)
  const [showArchived, setShowArchived] = useState(false)

  useEffect(() => {
    if (bookId == null) return
    const ctrl = new AbortController()
    getLocations(bookId, true, ctrl.signal)
      .then(r => setLocations(r.data))
      .catch(() => { /* aborted or failed: the list stays as it was */ })
      .finally(() => setLoading(false))
    return () => ctrl.abort()
  }, [bookId])

  if (!book || bookId == null) return null

  const active = locations.filter(l => !l.isArchived)
  const archived = locations.filter(l => l.isArchived)
  const replace = (l: LocationCard) => setLocations(prev => prev.some(p => p.id === l.id) ? prev.map(p => p.id === l.id ? l : p) : [...prev, l])
  const fail = (err: unknown) => alert(axios.isAxiosError(err) ? (err.response?.data?.message ?? err.message) : String(err))

  const startEdit = (l?: LocationCard) => {
    setForm(l ? { name: l.name, description: l.description, rules: l.rules, notes: l.notes } : EMPTY)
    setEditingId(l ? l.id : 'new')
  }

  const save = async () => {
    if (!form.name.trim()) return
    setSaving(true)
    try {
      const r = editingId === 'new' ? await createLocation(bookId, form) : await updateLocation(bookId, editingId as number, form)
      replace(r.data); setEditingId(null)
    } catch (err) { fail(err) } finally { setSaving(false) }
  }

  const editor = (
    <div className="char-edit-form">
      <label>{tr('locations.name')}<input autoFocus value={form.name} onChange={e => setForm(f => ({ ...f, name: e.target.value }))} /></label>
      <label>{tr('locations.description')}<textarea rows={3} value={form.description} onChange={e => setForm(f => ({ ...f, description: e.target.value }))} /></label>
      <label title={tr('locations.rulesHint')}>{tr('locations.rules')}<textarea rows={4} placeholder={tr('locations.rulesHint')} value={form.rules} onChange={e => setForm(f => ({ ...f, rules: e.target.value }))} /></label>
      <label>{tr('locations.notes')}<textarea rows={2} value={form.notes} onChange={e => setForm(f => ({ ...f, notes: e.target.value }))} /></label>
      <div className="actions">
        <button disabled={saving || !form.name.trim()} onClick={save}>{saving ? tr('common.saving') : tr('common.save')}</button>
        <button className="btn-ghost" onClick={() => setEditingId(null)}>{tr('common.cancel')}</button>
      </div>
    </div>
  )

  return (
    <div>
      <div className="page-header">
        <h2>{tr('bookNav.locations')} ({active.length}{archived.length > 0 ? ' + ' + tr('clarifications.archivedCount', { count: archived.length }) : ''})</h2>
        <div className="page-header-actions">
          <button className="btn-sm" onClick={() => startEdit()}>+ {tr('common.add')}</button>
        </div>
      </div>

      {editingId === 'new' && (
        <div className="card" style={{ maxWidth: 560, marginBottom: '1rem' }}>
          <h3>{tr('locations.add')}</h3>
          {editor}
        </div>
      )}

      {loading && <p className="empty">{tr('common.loading')}</p>}
      {!loading && active.length === 0 && editingId !== 'new' && <p className="empty">{tr('locations.empty')}</p>}

      <div className="book-list">
        {active.map(l => (
          <div key={l.id} className="book-list-card">
            <div className="book-list-card-left">
              {editingId === l.id ? editor : (
                <>
                  <h3>{l.name}</h3>
                  {l.description && <p className="blc-premise">{l.description}</p>}
                  {l.rules && <p className="blc-premise" style={{ whiteSpace: 'pre-wrap' }}><strong>{tr('locations.rules')}:</strong> {l.rules}</p>}
                  {l.notes && <p className="blc-premise" style={{ whiteSpace: 'pre-wrap', opacity: 0.8 }}>{l.notes}</p>}
                  <StoryChangesPanel bookId={bookId} chapters={book.chapters ?? []} changes={storyChanges} setChanges={setStoryChanges}
                    locationCardId={l.id} editable={canEdit} />
                </>
              )}
            </div>
            {editingId !== l.id && (
              <div className="book-list-card-right item-actions">
                <button className="btn-sm btn-ghost" title={tr('common.edit')} onClick={() => startEdit(l)}>✎ {tr('common.edit')}</button>
                <ActionMenu groups={[
                  [{ label: `🗄 ${tr('common.archive')}`, danger: true, title: tr('locations.archiveHint'), onClick: async () => {
                    try { replace((await archiveLocation(bookId, l.id)).data) } catch (err) { fail(err) }
                  } }],
                ]} />
              </div>
            )}
          </div>
        ))}
      </div>

      {archived.length > 0 && (
        <div style={{ marginTop: '1.5rem' }}>
          <button className="btn-sm btn-ghost" onClick={() => setShowArchived(v => !v)}>
            {showArchived ? `▲ ${tr('archive.hide')}` : `▼ ${tr('archive.show', { count: archived.length })}`}
          </button>
          {showArchived && (
            <div className="book-list" style={{ marginTop: '0.5rem', opacity: 0.6 }}>
              {archived.map(l => (
                <div key={l.id} className="book-list-card">
                  <div className="book-list-card-left">
                    <h3>{l.name} <span className="history-source-badge">{tr('archive.badge')}</span></h3>
                    {l.description && <p className="blc-premise">{l.description}</p>}
                  </div>
                  <div className="book-list-card-right item-actions">
                    <button className="btn-sm" title={tr('common.restore')} onClick={async () => {
                      try { replace((await restoreLocation(bookId, l.id)).data) } catch (err) { fail(err) }
                    }}>♻ {tr('common.restore')}</button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}
    </div>
  )
}
