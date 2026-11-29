import type { BookMode } from '../api'
import { useT } from '../i18n'

const OPTIONS: { value: BookMode; icon: string; key: 'autonomous' | 'interactive' }[] = [
  { value: 'Autonomous', icon: '⚙', key: 'autonomous' },
  { value: 'Interactive', icon: '✍', key: 'interactive' },
]

/** How the book is written: in the book chat (Interactive) or by the automatic pipeline (Autonomous). */
export default function ModeField({ value, onChange, disabled }: { value: BookMode; onChange: (mode: BookMode) => void; disabled?: boolean }) {
  const t = useT()
  return (
    <fieldset className="mode-field" disabled={disabled}>
      <legend>{t('mode.question')}</legend>
      {OPTIONS.map(o => (
        <label key={o.value} className={`mode-option${value === o.value ? ' selected' : ''}`}>
          <input type="radio" name="book-mode" value={o.value} checked={value === o.value} onChange={() => onChange(o.value)} />
          <span className="mode-option-text">
            <span className="mode-option-label">{o.icon} {t(`mode.${o.key}`)}</span>
            <span className="hint">{t(`mode.${o.key}Hint`)}</span>
          </span>
        </label>
      ))}
    </fieldset>
  )
}
