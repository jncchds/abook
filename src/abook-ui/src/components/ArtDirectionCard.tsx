import { useState } from 'react'
import type { Book } from '../api'
import { updateArtDirection } from '../api'
import { useT } from '../i18n'

interface Props {
  book: Book
  editable: boolean
  canPlan: boolean
  onRewrite: () => void
  onSaved: (book: Partial<Book>) => void
}

/**
 * The book's art direction: written once by the illustrator, then added word for word to every portrait,
 * scene and the cover so they all share one style.
 */
export default function ArtDirectionCard({ book, editable, canPlan, onRewrite, onSaved }: Props) {
  const t = useT()
  const [editing, setEditing] = useState(false)
  const [saving, setSaving] = useState(false)
  const [notice, setNotice] = useState('')
  const [form, setForm] = useState({ style: '', portraitFraming: '', negativePrompt: '' })

  const hasStyle = !!book.illustrationStyle?.trim()

  const startEdit = () => {
    setForm({
      style: book.illustrationStyle ?? '',
      portraitFraming: book.illustrationPortraitFraming ?? '',
      negativePrompt: book.illustrationNegativePrompt ?? '',
    })
    setNotice('')
    setEditing(true)
  }

  const save = async () => {
    setSaving(true)
    try {
      const r = await updateArtDirection(book.id, form)
      onSaved({
        illustrationStyle: r.data.style,
        illustrationPortraitFraming: r.data.portraitFraming,
        illustrationNegativePrompt: r.data.negativePrompt,
      })
      setNotice(r.data.markedForRerender > 0
        ? t('artDirection.marked', { count: r.data.markedForRerender })
        : '')
      setEditing(false)
    } finally {
      setSaving(false)
    }
  }

  return (
    <section className="illustrations-section">
      <div className="illustrations-section-header">
        <h3>1 · {t('artDirection.title')}</h3>
        {editable && !editing && (
          <div className="illustrations-section-actions">
            <button className="btn-sm btn-secondary" disabled={!canPlan} onClick={() => {
              if (hasStyle && !confirm(t('artDirection.rewriteConfirm'))) return
              onRewrite()
            }} title={t('artDirection.writeHint')}>
              🎨 {hasStyle ? t('write.rewrite') : t('write.write')}
            </button>
            {hasStyle && <button className="btn-sm btn-ghost" onClick={startEdit}>✎ {t('common.edit')}</button>}
          </div>
        )}
      </div>
      <p className="hint" style={{ marginBottom: '0.5rem' }}>
        {t('artDirection.hint')}
      </p>
      {editing ? (
        <div className="illustration-edit" style={{ marginTop: 0 }}>
          <label>{t('artDirection.style')}<textarea rows={3} value={form.style} onChange={e => setForm(f => ({ ...f, style: e.target.value }))} /></label>
          <label>{t('artDirection.portraitComposition')}
            <textarea rows={2} value={form.portraitFraming} onChange={e => setForm(f => ({ ...f, portraitFraming: e.target.value }))} />
          </label>
          <label>{t('artDirection.negativePrompt')}
            <textarea rows={2} value={form.negativePrompt} onChange={e => setForm(f => ({ ...f, negativePrompt: e.target.value }))} />
            <span className="hint">{t('artDirection.negativeHint')}</span>
          </label>
          <div className="illustration-edit-actions">
            <button className="btn-sm" disabled={saving} onClick={save}>{saving ? t('common.saving') : t('common.save')}</button>
            <button className="btn-sm btn-ghost" disabled={saving} onClick={() => setEditing(false)}>{t('common.cancel')}</button>
          </div>
        </div>
      ) : hasStyle ? (
        <div className="illustration-prompt" style={{ marginTop: 0 }}>
          <p><strong>{t('artDirection.style')}:</strong> {book.illustrationStyle}</p>
          {book.illustrationPortraitFraming && <p><strong>{t('artDirection.portraits')}:</strong> {book.illustrationPortraitFraming}</p>}
          {book.illustrationNegativePrompt && <p><strong>{t('artDirection.never')}:</strong> {book.illustrationNegativePrompt}</p>}
        </div>
      ) : (
        <p className="empty">{t('artDirection.notWritten')}</p>
      )}
      {notice && <p className="hint" style={{ marginTop: '0.4rem' }}>{notice}</p>}
    </section>
  )
}
