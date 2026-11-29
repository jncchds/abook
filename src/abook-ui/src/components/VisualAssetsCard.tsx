import { useCallback, useEffect, useState } from 'react'
import type { VisualAsset, VisualAssetInput, VisualAssetKind } from '../api'
import { createVisualAsset, deleteVisualAsset, getVisualAssets, updateVisualAsset } from '../api'
import { useT } from '../i18n'

const KINDS: VisualAssetKind[] = ['Outfit', 'Object', 'Location', 'Creature', 'Vehicle', 'Other']
const KIND_ICONS: Record<VisualAssetKind, string> = {
  Outfit: '👗', Object: '🗝', Location: '🏠', Creature: '🐾', Vehicle: '🚂', Other: '✦',
}

interface Props {
  bookId: number
  editable: boolean
  /** Changes whenever the illustrations do — a plan may have registered new assets. */
  refreshKey: unknown
  onChanged: () => void
}

const EMPTY: Required<VisualAssetInput> = { name: '', kind: 'Object', description: '' }

/**
 * The book's recurring visual assets — props, outfits, places … The illustrator registers each one the first
 * time an image shows it and repeats its description word for word in every later prompt, which is what keeps
 * them looking the same from image to image.
 */
export default function VisualAssetsCard({ bookId, editable, refreshKey, onChanged }: Props) {
  const t = useT()
  const kindLabel = (k: VisualAssetKind) => `${KIND_ICONS[k]} ${t(`assets.kind.${k}`)}`
  const [assets, setAssets] = useState<VisualAsset[]>([])
  const [editingId, setEditingId] = useState<number | 'new' | null>(null)
  const [form, setForm] = useState(EMPTY)
  const [saving, setSaving] = useState(false)
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')

  const load = useCallback(() => {
    getVisualAssets(bookId).then(r => setAssets(r.data)).catch(() => {})
  }, [bookId])

  useEffect(load, [load, refreshKey])

  const startEdit = (asset: VisualAsset | null) => {
    setForm(asset ? { name: asset.name, kind: asset.kind, description: asset.description } : EMPTY)
    setEditingId(asset ? asset.id : 'new')
    setNotice('')
    setError('')
  }

  const save = async () => {
    setSaving(true)
    setError('')
    try {
      if (editingId === 'new') {
        await createVisualAsset(bookId, form)
        setNotice('')
      } else if (editingId !== null) {
        const r = await updateVisualAsset(bookId, editingId, form)
        const n = r.data.updatedIllustrations
        setNotice(n > 0 ? t('assets.updatedPrompts', { count: n }) : '')
      }
      setEditingId(null)
      load()
      onChanged()
    } catch (e: unknown) {
      const message = (e as { response?: { data?: { message?: string } } }).response?.data?.message
      setError(message ?? t('assets.saveFailed'))
    } finally {
      setSaving(false)
    }
  }

  const remove = async (asset: VisualAsset) => {
    if (!confirm(t('assets.removeConfirm', { name: asset.name }))) return
    await deleteVisualAsset(bookId, asset.id)
    load()
    onChanged()
  }

  const editor = (
    <div className="illustration-edit" style={{ marginTop: '0.5rem' }}>
      <label>{t('characters.name')}<input value={form.name} onChange={e => setForm(f => ({ ...f, name: e.target.value }))} /></label>
      <label>{t('assets.kindLabel')}
        <select value={form.kind} onChange={e => setForm(f => ({ ...f, kind: e.target.value as VisualAssetKind }))}>
          {KINDS.map(k => <option key={k} value={k}>{kindLabel(k)}</option>)}
        </select>
      </label>
      <label>{t('plotThreads.description')}
        <textarea rows={3} value={form.description} onChange={e => setForm(f => ({ ...f, description: e.target.value }))} />
        <span className="hint">
          {t('assets.descriptionHint')}
        </span>
      </label>
      {error && <p className="hint" style={{ color: 'var(--danger, red)' }}>{error}</p>}
      <div className="illustration-edit-actions">
        <button className="btn-sm" disabled={saving || !form.name.trim()} onClick={save}>{saving ? t('common.saving') : t('common.save')}</button>
        <button className="btn-sm btn-ghost" disabled={saving} onClick={() => setEditingId(null)}>{t('common.cancel')}</button>
      </div>
    </div>
  )

  return (
    <section className="illustrations-section">
      <div className="illustrations-section-header">
        <h3>3 · {t('assets.title')}</h3>
        {editable && editingId === null && (
          <div className="illustrations-section-actions">
            <button className="btn-sm btn-ghost" onClick={() => startEdit(null)}>＋ {t('common.add')}</button>
          </div>
        )}
      </div>
      <p className="hint" style={{ marginBottom: '0.5rem' }}>
        {t('assets.intro')}
      </p>
      {editingId === 'new' && editor}
      {assets.length === 0 && editingId !== 'new' ? (
        <p className="empty">{t('assets.empty')}</p>
      ) : (
        KINDS.filter(k => assets.some(a => a.kind === k)).map(kind => (
          <div key={kind} className="visual-assets-group">
            <h4>{kindLabel(kind)}</h4>
            <ul className="visual-assets-list">
              {assets.filter(a => a.kind === kind).map(a => (
                <li key={a.id}>
                  {editingId === a.id ? editor : (
                    <>
                      <div className="visual-asset-header">
                        <strong>{a.name}</strong>
                        {a.firstChapterNumber && <span className="hint">{t('assets.fromChapter', { n: a.firstChapterNumber })}</span>}
                        {editable && editingId === null && (
                          <span className="visual-asset-actions">
                            <button className="btn-sm btn-ghost" onClick={() => startEdit(a)} title={t('common.edit')}>✎</button>
                            <button className="btn-sm btn-ghost" onClick={() => remove(a)} title={t('common.remove')}>🗑</button>
                          </span>
                        )}
                      </div>
                      <p className="visual-asset-description">{a.description || <em>{t('assets.noDescription')}</em>}</p>
                    </>
                  )}
                </li>
              ))}
            </ul>
          </div>
        ))
      )}
      {notice && <p className="hint" style={{ marginTop: '0.4rem' }}>{notice}</p>}
    </section>
  )
}
