import { UI_LANGUAGES, detectBrowserLanguage, useI18n } from '../i18n'

/**
 * Picks the UI language: Automatic (the browser's) or one of the supported ones. Signed in, the choice is saved
 * to the account; signed out (login page), it is remembered on this device.
 */
export default function LanguagePicker({ compact }: { compact?: boolean }) {
  const { preference, setPreference, t } = useI18n()
  const browser = UI_LANGUAGES.find(l => l.code === detectBrowserLanguage())?.nativeName ?? 'English'
  const select = (
    <select
      value={preference ?? ''}
      onChange={e => setPreference(e.target.value || null)}
      aria-label={t('language.uiLanguage')}
    >
      <option value="">{t('language.auto', { language: browser })}</option>
      {UI_LANGUAGES.map(l => <option key={l.code} value={l.code}>{l.nativeName}</option>)}
    </select>
  )
  if (compact) return <div className="language-picker-compact">🌐 {select}</div>
  return (
    <label>
      {t('language.uiLanguage')}
      {select}
      <span className="hint">{t('language.hint')}</span>
    </label>
  )
}
