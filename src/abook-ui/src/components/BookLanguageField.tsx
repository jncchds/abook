import { useEffect, useState } from 'react'
import type { SupportedLanguage } from '../api'
import { useI18n } from '../i18n'
import { findLanguage, loadLanguages } from '../utils/languages'

/**
 * A book's language: free text with every supported language suggested under each of its names (the language named in
 * the UI language first), and a warning when the text is not one abook has prompts in — the book is then still
 * written in it, but the agents get English instructions.
 */
export default function BookLanguageField({ value, onChange, disabled }: {
  value: string
  onChange: (value: string) => void
  disabled?: boolean
}) {
  const { t, language } = useI18n()
  const [languages, setLanguages] = useState<SupportedLanguage[]>([])
  useEffect(() => { void loadLanguages().then(setLanguages) }, [])

  const options = languages.flatMap(l => {
    const own = l.names[language] ?? l.englishName
    return [own, ...Object.values(l.names).filter(n => n !== own)].map(name => ({ name, label: l.names[language] ?? l.englishName }))
  })
  const unsupported = languages.length > 0 && value.trim() !== '' && !findLanguage(languages, value)
  const supported = languages.map(l => l.names[language] ?? l.englishName).join(', ')

  return (
    <label>
      {t('language.bookLanguage')}
      <input value={value} onChange={e => onChange(e.target.value)} list="book-language-options" disabled={disabled}
        placeholder={languages.find(l => l.code === language)?.names[language] ?? 'English'} />
      <datalist id="book-language-options">
        {options.map(o => <option key={o.name} value={o.name} label={o.label !== o.name ? o.label : undefined} />)}
      </datalist>
      <span className="hint">{t('language.bookLanguageHint')}</span>
      {unsupported && <span className="hint warning-hint" role="status">⚠️ {t('language.unsupported', { language: value.trim(), supported })}</span>}
    </label>
  )
}
