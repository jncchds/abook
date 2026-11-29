import { useState } from 'react'
import type { CharacterCard, Illustration } from '../api'
import { updateCharacterVisual } from '../api'
import IllustrationFigure from './IllustrationFigure'
import { useT } from '../i18n'

interface Props {
  bookId: number
  character: CharacterCard
  portrait?: Illustration
  editable: boolean
  canRender: boolean
  onRender: (illustration: Illustration, reroll: boolean) => void
  onRenderScenes: (characterId: number) => void
  onChanged: () => void
}

/**
 * A character's reference portrait and the canonical visual description the illustrator repeats in every
 * prompt showing them. The portrait's seed is reused for every scene centred on the character.
 */
export default function CharacterVisualPanel({
  bookId, character, portrait, editable, canRender, onRender, onRenderScenes, onChanged,
}: Props) {
  const t = useT()
  const [editing, setEditing] = useState(false)
  const [text, setText] = useState(character.visualPrompt ?? '')
  const [saving, setSaving] = useState(false)
  const [notice, setNotice] = useState('')

  if (!character.visualPrompt && !portrait) return null

  const save = async () => {
    setSaving(true)
    try {
      const r = await updateCharacterVisual(bookId, character.id, text)
      setEditing(false)
      setNotice(r.data.updatedIllustrations > 0
        ? t('visual.updatedPrompts', { count: r.data.updatedIllustrations })
        : '')
      onChanged()
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="character-visual">
      <div>
        {portrait && (
          <IllustrationFigure
            bookId={bookId}
            illustration={portrait}
            editable={editable}
            canRender={canRender}
            onRender={onRender}
            onChanged={onChanged}
            compact
          />
        )}
      </div>
      <div>
        <p className="blc-premise"><em>{t('visual.description')}</em> {t('visual.descriptionHint')}</p>
        {editing ? (
          <>
            <textarea rows={4} value={text} onChange={e => setText(e.target.value)} />
            <div className="actions" style={{ marginTop: '0.4rem' }}>
              <button className="btn-sm" disabled={saving || !text.trim()} onClick={save}>{saving ? t('common.saving') : t('common.save')}</button>
              <button className="btn-sm btn-ghost" disabled={saving} onClick={() => setEditing(false)}>{t('common.cancel')}</button>
            </div>
          </>
        ) : (
          <p className="blc-premise">{character.visualPrompt || <span className="hint">{t('visual.notDescribed')}</span>}</p>
        )}
        {notice && <p className="hint">{notice}</p>}
        {editable && !editing && (
          <div className="actions" style={{ marginTop: '0.4rem', display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
            <button className="btn-sm btn-ghost" onClick={() => { setText(character.visualPrompt ?? ''); setEditing(true) }}>✎ {t('visual.editDescription')}</button>
            <button className="btn-sm btn-ghost" disabled={!canRender} onClick={() => onRenderScenes(character.id)}
              title={t('visual.rerenderHint')}>
              ↻ {t('visual.rerender')}
            </button>
          </div>
        )}
      </div>
    </div>
  )
}
