import type { SupportedLanguage } from '../api'
import { getLanguages } from '../api'

let cache: Promise<SupportedLanguage[]> | null = null

/** The languages abook has prompts in, each with its name in every supported language (fetched once per page load). */
export function loadLanguages(): Promise<SupportedLanguage[]> {
  cache ??= getLanguages().then(r => r.data).catch(() => { cache = null; return [] })
  return cache
}

/** The supported language a book's free-form language means (any of its names in any supported language, or a code). */
export function findLanguage(languages: SupportedLanguage[], value: string): SupportedLanguage | undefined {
  const key = value.trim().toLowerCase()
  if (!key) return undefined
  return languages.find(l => l.code === key
    || Object.values(l.names).some(n => n.toLowerCase() === key)
    || l.aliases.some(a => a.toLowerCase() === key))
}
