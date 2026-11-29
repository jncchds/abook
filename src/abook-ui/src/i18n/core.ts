// UI localisation. Each language is a TypeScript module in ./locales typed as `Messages` (the English module's
// shape), so a missing or misspelt key is a compile error. English is bundled; the others load on demand.
//
// t('chapters.title')                      → plain text
// t('chapters.count', { count: 3 })        → a plural: { one, few?, many?, other } picked by Intl.PluralRules
// t('book.created', { title: 'Fog' })      → "{title}" placeholders are filled in
//
// To add a language: add its module in ./locales (copy en.ts, keep the keys), an entry in UI_LANGUAGES and loaders
// below, and the backend's SupportedLanguages entry (prompts). Book languages come from GET /api/languages.

import { createContext, useContext } from 'react'
import en, { type Messages, type Plural } from './locales/en'

export interface UiLanguage { code: string; nativeName: string }

/** The UI languages, in the order the language picker lists them. */
export const UI_LANGUAGES: UiLanguage[] = [
  { code: 'en', nativeName: 'English' },
  { code: 'uk', nativeName: 'Українська' },
  { code: 'ru', nativeName: 'Русский' },
  { code: 'pl', nativeName: 'Polski' },
  { code: 'de', nativeName: 'Deutsch' },
]

/** Loads a non-English locale module. */
export const loaders: Record<string, () => Promise<{ default: Messages }>> = {
  uk: () => import('./locales/uk'),
  ru: () => import('./locales/ru'),
  pl: () => import('./locales/pl'),
  de: () => import('./locales/de'),
}

const STORAGE_KEY = 'abook.uiLanguage'

/** The supported UI language a code or browser tag means ("uk-UA" → "uk", "ua" → "uk"), or null. */
export function matchUiLanguage(tag: string | null | undefined): string | null {
  if (!tag) return null
  const base = tag.toLowerCase().split(/[-_]/)[0]
  const code = base === 'ua' ? 'uk' : base
  return UI_LANGUAGES.some(l => l.code === code) ? code : null
}

/** The browser's first supported language, or English. */
export function detectBrowserLanguage(): string {
  const tags = typeof navigator !== 'undefined' ? (navigator.languages?.length ? navigator.languages : [navigator.language]) : []
  for (const tag of tags) { const code = matchUiLanguage(tag); if (code) return code }
  return 'en'
}

/** The UI language last chosen on this device (used while nobody is signed in). */
export function storedLanguage(): string | null {
  try { return matchUiLanguage(localStorage.getItem(STORAGE_KEY)) } catch { return null }
}

export function rememberLanguage(code: string | null) {
  try { if (code) localStorage.setItem(STORAGE_KEY, code); else localStorage.removeItem(STORAGE_KEY) } catch { /* private mode */ }
}

// ── Key paths ────────────────────────────────────────────────────────────────

type Join<K, P> = K extends string ? (P extends string ? `${K}.${P}` : never) : never
type Paths<T> = { [K in keyof T]: T[K] extends string | Plural ? K : Join<K, Paths<T[K]>> }[keyof T]
export type TKey = Paths<Messages>
export type TParams = Record<string, string | number>
export type TFunction = (key: TKey, params?: TParams) => string

function lookup(messages: Messages, key: string): string | Plural | undefined {
  let node: unknown = messages
  for (const part of key.split('.')) {
    if (node == null || typeof node !== 'object') return undefined
    node = (node as Record<string, unknown>)[part]
  }
  return node as string | Plural | undefined
}

function format(template: string, params?: TParams): string {
  if (!params) return template
  return template.replace(/\{(\w+)\}/g, (m, name: string) => (name in params ? String(params[name]) : m))
}

/** The text of `key` in `messages` (English when the locale lacks it; the key itself when nobody has it). */
export function translate(messages: Messages, locale: string, key: string, params?: TParams): string {
  const value = lookup(messages, key) ?? lookup(en, key)
  if (value == null) return key
  if (typeof value === 'string') return format(value, params)
  const count = Number(params?.count ?? 0)
  const category = new Intl.PluralRules(locale).select(count) as keyof Plural
  return format(value[category] ?? value.other, params)
}

/** A server enum value's label (`enums.<group>.<value>`), or the value itself when it has none. */
export function enumLabel(t: TFunction, group: keyof Messages['enums'], value: string | null | undefined): string {
  if (!value) return ''
  const key = `enums.${group}.${value}`
  const text = t(key as TKey)
  return text === key ? value : text
}

// ── Context ──────────────────────────────────────────────────────────────────

export interface I18nCtx {
  /** The language the UI is shown in. */
  language: string
  /** The user's choice (null = follow the browser). */
  preference: string | null
  setPreference: (code: string | null) => void
  t: TFunction
}

export const I18nContext = createContext<I18nCtx>({
  language: 'en', preference: null, setPreference: () => {},
  t: (key, params) => translate(en, 'en', key, params),
})

export const useI18n = () => useContext(I18nContext)
/** The translate function of the current UI language. */
export const useT = () => useContext(I18nContext).t

// ── Outside components: dates, numbers and texts in the language the UI shows now ──

let activeLanguage = 'en'
let activeMessages: Messages = en

/** Called by the provider on every render, so the helpers below follow the UI language. */
export function setActiveLocale(language: string, messages: Messages) {
  activeLanguage = language
  activeMessages = messages
}

/** The language the UI shows now — sent to the server so its messages come back in it. */
export const currentLanguage = () => activeLanguage

/** Translates outside a component (API helpers, plain functions). */
export const translateNow: TFunction = (key, params) => translate(activeMessages, activeLanguage, key, params)

/** Date and time, e.g. "29.11.2026, 14:05". */
export const formatDateTime = (value: string | number | Date, options?: Intl.DateTimeFormatOptions) =>
  new Date(value).toLocaleString(activeLanguage, options)
/** Date only. */
export const formatDate = (value: string | number | Date, options?: Intl.DateTimeFormatOptions) =>
  new Date(value).toLocaleDateString(activeLanguage, options)
/** Time only. */
export const formatTime = (value: string | number | Date, options?: Intl.DateTimeFormatOptions) =>
  new Date(value).toLocaleTimeString(activeLanguage, options)
/** A number with the UI language's grouping. */
export const formatNumber = (value: number, options?: Intl.NumberFormatOptions) =>
  value.toLocaleString(activeLanguage, options)
