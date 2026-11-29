import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import en, { type Messages } from './locales/en'
import {
  I18nContext, detectBrowserLanguage, loaders, matchUiLanguage, rememberLanguage, setActiveLocale, storedLanguage,
  translate, type TFunction,
} from './core'

const resolve = (p: string | null | undefined) => p === undefined ? storedLanguage() : matchUiLanguage(p)

/**
 * Shows the UI in `preference` — the signed-in user's choice (null: follow the browser; undefined: nobody signed in,
 * so the choice last made on this device) — else the browser's language, else English.
 */
export default function I18nProvider({ preference, onPreferenceChange, children }: {
  preference: string | null | undefined
  onPreferenceChange?: (code: string | null) => void
  children: ReactNode
}) {
  const [localPreference, setLocalPreference] = useState<string | null>(() => resolve(preference))
  // A new preference from the account (signed in, changed elsewhere) replaces the local one.
  const [preferenceFor, setPreferenceFor] = useState(preference)
  if (preference !== preferenceFor) {
    setPreferenceFor(preference)
    setLocalPreference(resolve(preference))
  }
  useEffect(() => { if (preference !== undefined) rememberLanguage(matchUiLanguage(preference)) }, [preference])

  const language = localPreference ?? detectBrowserLanguage()
  const [loaded, setLoaded] = useState<Record<string, Messages>>({ en })

  useEffect(() => {
    document.documentElement.lang = language
    if (loaded[language] || !loaders[language]) return
    let cancelled = false
    loaders[language]().then(m => { if (!cancelled) setLoaded(l => ({ ...l, [language]: m.default })) })
    return () => { cancelled = true }
  }, [language, loaded])

  const messages = loaded[language] ?? en
  setActiveLocale(language, messages)
  const t = useCallback<TFunction>((key, params) => translate(messages, language, key, params), [messages, language])
  const setPreference = useCallback((code: string | null) => {
    setLocalPreference(code)
    rememberLanguage(code)
    onPreferenceChange?.(code)
  }, [onPreferenceChange])

  const value = useMemo(() => ({ language, preference: localPreference, setPreference, t }), [language, localPreference, setPreference, t])
  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>
}
