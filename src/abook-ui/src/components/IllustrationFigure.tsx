import { useState } from 'react'
import type { CharacterCard, Illustration, IllustrationOrientation } from '../api'
import { bookImagePath, deleteIllustration, updateIllustration } from '../api'
import { useAuthedImage } from '../hooks/useAuthedImage'
import { useT } from '../i18n'

interface Props {
  bookId: number
  illustration: Illustration
  /** Read-only when false (public reader, or while a run holds the book). */
  editable?: boolean
  /** Rendering needs the image model; disabled while any run is active. */
  canRender?: boolean
  characters?: CharacterCard[]
  /** Paragraph count of the chapter, to bound Move up/down. Omit for covers and portraits. */
  paragraphCount?: number
  /** Image path relative to /api (defaults to the owner's image endpoint). */
  imagePath?: (imageId: number) => string
  onRender?: (illustration: Illustration, reroll: boolean) => void
  onChanged?: () => void
  compact?: boolean
}

const STATUSES = ['Planned', 'Rendered', 'Failed'] as const

/**
 * One illustration: the rendered image, or — before rendering — a card showing the planned prompt.
 * An edited illustration keeps its previous image, flagged, until it is re-rendered.
 */
export default function IllustrationFigure({
  bookId, illustration: ill, editable = false, canRender = false, characters = [], paragraphCount,
  imagePath, onRender, onChanged, compact = false,
}: Props) {
  const t = useT()
  const [editing, setEditing] = useState(false)
  const [showPrompt, setShowPrompt] = useState(false)
  const [saving, setSaving] = useState(false)
  const [form, setForm] = useState({
    caption: ill.caption, prompt: ill.prompt, negativePrompt: ill.negativePrompt,
    orientation: ill.orientation, focusCharacterId: ill.focusCharacterId ?? 0,
  })

  const hasImage = !!ill.imageId
  const src = useAuthedImage(ill.imageId ? (imagePath ?? (id => bookImagePath(bookId, id)))(ill.imageId) : null)
  const outdated = hasImage && ill.status !== 'Rendered'

  const startEdit = () => {
    setForm({
      caption: ill.caption, prompt: ill.prompt, negativePrompt: ill.negativePrompt,
      orientation: ill.orientation, focusCharacterId: ill.focusCharacterId ?? 0,
    })
    setEditing(true)
  }

  const save = async () => {
    setSaving(true)
    try {
      await updateIllustration(bookId, ill.id, form)
      setEditing(false)
      onChanged?.()
    } finally {
      setSaving(false)
    }
  }

  const move = async (delta: number) => {
    await updateIllustration(bookId, ill.id, { paragraphNumber: ill.paragraphIndex + 1 + delta })
    onChanged?.()
  }

  const remove = async () => {
    if (!confirm(t('illustration.deleteConfirm'))) return
    await deleteIllustration(bookId, ill.id)
    onChanged?.()
  }

  return (
    <figure className={`illustration-figure illustration-${ill.orientation.toLowerCase()}${compact ? ' compact' : ''}`}>
      {src ? (
        <a href={src} target="_blank" rel="noreferrer">
          <img src={src} alt={ill.caption || t('illustration.alt')} loading="lazy" className={outdated ? 'outdated' : undefined} />
        </a>
      ) : hasImage ? (
        <div className="illustration-placeholder" aria-busy="true" />
      ) : (
        <div className="illustration-placeholder" onClick={() => setShowPrompt(v => !v)}>
          <span className="illustration-placeholder-icon">🎨</span>
          <span className="illustration-placeholder-text">{ill.prompt || t('illustration.noPrompt')}</span>
        </div>
      )}
      {ill.caption && ill.kind !== 'Portrait' && <figcaption>{ill.caption}</figcaption>}

      {editable && (
        <div className="illustration-toolbar">
          <span className={`illustration-status status-${ill.status.toLowerCase()}`}
            title={ill.error ?? undefined}>
            {outdated ? t('illustration.changed') : STATUSES.find(s => s === ill.status) ? t(`illustration.status.${ill.status as typeof STATUSES[number]}`) : ill.status}
          </span>
          {!editing && <button className="btn-sm btn-ghost" onClick={startEdit} title={t('illustration.editHint')}>✎</button>}
          {hasImage && !editing && (
            <button className="btn-sm btn-ghost" onClick={() => setShowPrompt(v => !v)} title={t('illustration.showPrompt')}>ⓘ</button>
          )}
          {paragraphCount !== undefined && ill.kind === 'Scene' && (
            <>
              <button className="btn-sm btn-ghost" disabled={ill.paragraphIndex <= 0} onClick={() => move(-1)} title={t('illustration.moveUp')}>↑</button>
              <button className="btn-sm btn-ghost" disabled={ill.paragraphIndex >= paragraphCount - 1} onClick={() => move(1)} title={t('illustration.moveDown')}>↓</button>
            </>
          )}
          {onRender && (
            <>
              <button className="btn-sm btn-ghost" disabled={!canRender} onClick={() => onRender(ill, false)}
                title={t('illustration.renderHint')}>{hasImage ? `↻ ${t('illustration.rerender')}` : `▶ ${t('illustration.render')}`}</button>
              <button className="btn-sm btn-ghost" disabled={!canRender} onClick={() => onRender(ill, true)}
                title={ill.kind === 'Portrait'
                  ? t('illustration.rerollPortrait')
                  : t('illustration.reroll')}>🎲</button>
            </>
          )}
          {ill.kind !== 'Portrait' && (
            <button className="btn-sm btn-ghost" onClick={remove} title={t('illustration.delete')}>🗑</button>
          )}
        </div>
      )}
      {ill.status === 'Failed' && ill.error && editable && <p className="illustration-error">{ill.error}</p>}

      {showPrompt && !editing && (
        <div className="illustration-prompt">
          <p><strong>{t('illustration.prompt')}:</strong> {ill.prompt}</p>
          {ill.negativePrompt && <p><strong>{t('illustration.negative')}:</strong> {ill.negativePrompt}</p>}
          {ill.characters.length > 0 && <p><strong>{t('illustration.shows')}:</strong> {ill.characters.join(', ')}</p>}
        </div>
      )}

      {editing && (
        <div className="illustration-edit">
          {ill.kind !== 'Portrait' && (
            <label>{t('illustration.caption')}<input value={form.caption} onChange={e => setForm(f => ({ ...f, caption: e.target.value }))} /></label>
          )}
          <label>{t('illustration.prompt')}<textarea rows={5} value={form.prompt} onChange={e => setForm(f => ({ ...f, prompt: e.target.value }))} /></label>
          <label>
            {t('illustration.negativeOptional')}
            <textarea rows={2} value={form.negativePrompt} onChange={e => setForm(f => ({ ...f, negativePrompt: e.target.value }))} />
            <span className="hint">{t('illustration.negativeHint')}</span>
          </label>
          <div className="illustration-edit-row">
            <label>
              {t('illustration.orientation')}
              <select value={form.orientation} onChange={e => setForm(f => ({ ...f, orientation: e.target.value as IllustrationOrientation }))}>
                <option value="Portrait">{t('illustration.portrait')}</option>
                <option value="Landscape">{t('illustration.landscape')}</option>
                <option value="Square">{t('illustration.square')}</option>
              </select>
            </label>
            {ill.kind !== 'Portrait' && (
              <label>
                {t('illustration.focus')}
                <select value={form.focusCharacterId} onChange={e => setForm(f => ({ ...f, focusCharacterId: Number(e.target.value) }))}>
                  <option value={0}>— {t('common.none')} —</option>
                  {characters.filter(c => !c.isArchived).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
                </select>
              </label>
            )}
          </div>
          <div className="illustration-edit-actions">
            <button className="btn-sm" disabled={saving} onClick={save}>{saving ? t('common.saving') : t('common.save')}</button>
            <button className="btn-sm btn-ghost" disabled={saving} onClick={() => setEditing(false)}>{t('common.cancel')}</button>
          </div>
        </div>
      )}
    </figure>
  )
}
