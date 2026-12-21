import axios from 'axios'
import { clearChatCaches } from './utils/chatCache'
import { currentLanguage, translateNow } from './i18n'

const api = axios.create({ baseURL: '/api' })

// ── Session ───────────────────────────────────────────────────────────────────
// Sign-in uses a short-lived JWT access token kept only in memory (never in storage), sent as
// `Authorization: Bearer`. It is renewed with POST /auth/refresh, which reads an httpOnly cookie the
// browser sends only to /api/auth — so a reload or a new tab signs in silently while that cookie lives.

export interface Session {
  user: AppUser
  accessToken: string
  accessTokenExpiresAt: string
  /** Deployment problems only an admin can fix (empty for everyone else). */
  serverWarnings: string[]
}

let accessToken: string | null = null
let accessTokenExpiresAt = 0
let refreshInFlight: Promise<Session | null> | null = null
const sessionListeners = new Set<(session: Session | null) => void>()

function applySession(session: Session | null) {
  accessToken = session?.accessToken ?? null
  accessTokenExpiresAt = session ? Date.parse(session.accessTokenExpiresAt) : 0
  sessionListeners.forEach(l => l(session))
}

/** Notified on every sign-in, refresh and sign-out (null = signed out). Returns an unsubscribe. */
export function onSessionChange(listener: (session: Session | null) => void): () => void {
  sessionListeners.add(listener)
  return () => { sessionListeners.delete(listener) }
}

/** Renews the access token from the refresh cookie; concurrent callers share one request. */
export function refreshSession(): Promise<Session | null> {
  refreshInFlight ??= axios.post<Session>('/api/auth/refresh')
    .then(r => { applySession(r.data); return r.data })
    .catch(err => {
      // Only a rejected cookie ends the session; a network error leaves it for the next attempt.
      if (axios.isAxiosError(err) && err.response?.status === 401) applySession(null)
      return null
    })
    .finally(() => { refreshInFlight = null })
  return refreshInFlight
}

/** A usable access token (refreshed first when it expires within a minute), or null when signed out. */
export async function getAccessToken(): Promise<string | null> {
  if (accessToken && accessTokenExpiresAt - Date.now() > 60_000) return accessToken
  return (await refreshSession())?.accessToken ?? null
}

/** Endpoints that work without an access token; a 401 there means "wrong password", not "session expired". */
const PUBLIC_AUTH_ENDPOINTS = new Set(['/auth/setup', '/auth/login', '/auth/register', '/auth/logout', '/auth/refresh'])

api.interceptors.request.use(async config => {
  config.headers['Accept-Language'] = currentLanguage()
  if (!PUBLIC_AUTH_ENDPOINTS.has(config.url ?? '')) {
    const token = await getAccessToken()
    if (token) config.headers.Authorization = `Bearer ${token}`
  }
  return config
})

// A 401 outside the auth endpoints means the access token was rejected (e.g. the server's signing key
// changed): refresh once and retry; if that fails too, the session is over and listeners see null.
api.interceptors.response.use(undefined, async error => {
  const config = axios.isAxiosError(error) ? error.config as (typeof error.config & { _retried?: boolean }) : undefined
  if (axios.isAxiosError(error) && error.response?.status === 401 && config && !config._retried && !PUBLIC_AUTH_ENDPOINTS.has(config.url ?? '')) {
    config._retried = true
    accessToken = null
    if (await refreshSession()) return api.request(config)
  }
  return Promise.reject(error)
})

/** `fetch` with the current access token, for streaming responses axios cannot read incrementally. */
export async function authFetch(url: string, init: RequestInit = {}): Promise<Response> {
  const token = await getAccessToken()
  const headers = new Headers(init.headers)
  if (token) headers.set('Authorization', `Bearer ${token}`)
  return fetch(url, { ...init, headers })
}

/** Downloads an authenticated file (a plain link cannot carry the access token). `url` is relative to /api. */
export async function downloadFile(url: string): Promise<void> {
  const r = await api.get<Blob>(url, { responseType: 'blob' })
  const disposition = String(r.headers['content-disposition'] ?? '')
  const match = /filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i.exec(disposition)
  const name = match ? decodeURIComponent(match[1] ?? match[2]) : url.split('/').pop() ?? 'download'
  const href = URL.createObjectURL(r.data)
  const a = document.createElement('a')
  a.href = href
  a.download = name
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(href), 60_000)
}

/** Loads an authenticated image as a blob URL for `<img src>`; the caller revokes it. `url` is relative to /api. */
export const fetchImageObjectUrl = (url: string, signal?: AbortSignal) =>
  api.get<Blob>(url, { responseType: 'blob', signal }).then(r => URL.createObjectURL(r.data))

export interface Book {
  id: number
  baseBookId?: number | null
  settingsCopiedAt?: string | null
  title: string
  premise: string
  genre: string
  targetChapterCount: number
  status: string
  language: string
  storyBibleSystemPrompt?: string
  charactersSystemPrompt?: string
  plotThreadsSystemPrompt?: string
  chapterOutlinesSystemPrompt?: string
  writerSystemPrompt?: string
  editorSystemPrompt?: string
  continuityCheckerSystemPrompt?: string
  illustratorSystemPrompt?: string
  illustrationsEnabled?: boolean
  /** Downloads and the reader show each section as a part heading ("I. Title"). */
  showSectionsInOutput?: boolean
  /** Interactive books: the book chat may first ask for the parts of the book it needs in full, then answer. */
  chatPartRequestsEnabled?: boolean
  /** Autonomous books: one LLM call reviews the whole plan before the first chapter is written. */
  planReviewEnabled?: boolean
  /** Art direction, added word for word to every image so they share one style. */
  illustrationStyle?: string | null
  illustrationPortraitFraming?: string | null
  illustrationNegativePrompt?: string | null
  clarificationsStatus?: string
  storyBibleStatus?: string
  charactersStatus?: string
  plotThreadsStatus?: string
  chaptersStatus?: string
  mode?: BookMode
  /** Interactive books: set once writing started — the premise and Story Bible are then fixed. */
  storyBibleLockedAt?: string | null
  createdAt: string
  updatedAt: string
  chapters?: Chapter[]
  /** The plan's sections in order (archived ones included). */
  sections?: Section[]
}

/** The brief of a chapter or section: what was agreed for it, which the writer must follow and the checker checks. */
export interface PlanBrief {
  /** Details the text has to contain, one per line. */
  mustInclude: string
  /** What the POV character wants, fears, tells themselves and decides. */
  innerLine: string
  keepOut: string
  /** When it begins in the story: "2011", "2011-09" or "2011-09-14". */
  storyDate: string
}

/**
 * A part of the plan spanning one or more chapters (by default one). Same plan fields as a chapter, no prose. A
 * section starts with its chapter's plan; editing it changes its single chapter's plan too while the two match, and a
 * chapter's edits never change its section. With several chapters, its plan is the overall one.
 */
export interface Section extends PlanBrief {
  id: number
  bookId: number
  /** Counts active sections in order; an archived section keeps its last number. */
  number: number
  sortOrder: number
  title: string
  outline: string
  povCharacter: string
  charactersInvolvedJson: string
  plotThreadsJson: string
  foreshadowingNotes: string
  payoffNotes: string
  /**
   * How many chapters the section is planned for (1 by default). A section planned for more chapters than it has is
   * broken down before it is written. Any number from 1 up; more than RECOMMENDED_MAX_SECTION_CHAPTERS is not
   * recommended.
   */
  plannedChapters: number
  /** True when none of its chapters is active. */
  isArchived: boolean
  createdAt: string
  updatedAt: string
}

export interface CreateBookRequest {
  title: string
  premise: string
  genre: string
  /** Required for Autonomous books; 0 = open-ended. */
  targetChapterCount?: number
  language?: string
  mode?: BookMode
  baseBookId?: number
  /** With a base book: its characters, locations and open plot threads come along (default true). */
  carryOver?: boolean
}

export interface Chapter extends PlanBrief {
  id: number
  bookId: number
  /** Display number: counts active chapters in book order. An archived chapter keeps the number it last had. */
  number: number
  /** Place in the book, archived chapters included. */
  sortOrder: number
  /** The section the chapter belongs to. */
  sectionId?: number | null
  title: string
  outline: string
  content: string
  status: string
  povCharacter: string
  charactersInvolvedJson: string
  plotThreadsJson: string
  foreshadowingNotes: string
  payoffNotes: string
  isArchived?: boolean
  /** What the written prose tells, with the facts it establishes (Interactive books). */
  summary?: string
  /** Where things stand after the written chapter; the next chapter starts from it. */
  stateAfter?: string
  /** What each character carries inside after it, one line each ("- Name: …"). */
  innerAfter?: string
  /** How the relationships stand after it ("- Name → Name: …"). */
  relationshipsAfter?: string
  createdAt: string
  updatedAt: string
}

export interface AgentMessage {
  id: number
  bookId: number
  chapterId?: number
  agentRole: string
  messageType: string
  content: string
  isResolved: boolean
  isOptional?: boolean
  /** On an Answer: the question it answers. */
  questionMessageId?: number | null
  /** Where it came from when not the web UI, e.g. "Telegram · @anna · Writers' room". */
  origin?: string | null
  createdAt: string
}

export type BookMode = 'Autonomous' | 'Interactive'

/** Queued: a chapter write/revision of a batch waiting for the chapter before it to be written, checked and reviewed. */
export type ChatProposalStatus = 'Pending' | 'Applying' | 'Applied' | 'Rejected' | 'Superseded' | 'Failed' | 'Undone' | 'Queued'

/** A change the book chat LLM proposed; nothing happens to the book until it is applied. */
export interface ChatProposal {
  id: number
  messageId: number
  ordinal: number
  /** upsert_character, write_chapter, … */
  type: string
  label: string
  payloadJson: string
  /** premise, bible, character:Name, thread:Name, chapter:Id, prose:Id, section:Id, note:Id */
  target?: string | null
  dependsOnProposalId?: number | null
  /** A queued write/revision: the one whose full cycle it waits for. */
  queuedAfterProposalId?: number | null
  /** Alternatives offered for a conflict ("A", "B"); applying one rejects the others. */
  optionGroup?: string | null
  status: ChatProposalStatus
  previewBefore: string
  previewAfter: string
  resultNote?: string | null
  appliedAt?: string | null
}

export interface ChatConflict {
  description: string
  canon: string
  chapter: number | null
  /** Set once the author marked it as intended: the note that records it. */
  acceptedNoteId?: number | null
}

export interface BookChatMessage {
  id: number
  role: 'Author' | 'Assistant' | 'Event'
  content: string
  /** JSON array of ChatConflict. */
  conflictsJson: string
  status: 'Pending' | 'Done' | 'Failed'
  /** Author messages not typed in the web UI, e.g. "Telegram · @anna · Writers' room". */
  origin?: string | null
  /** An author message asking to revise the suggestions of that earlier reply ("Anything else?"). */
  revisesMessageId?: number | null
  /** Set when the book was rewound to before this message: shown collapsed, never sent to the LLM again. */
  hiddenAt?: string | null
  createdAt: string
  proposals: ChatProposal[]
}

export interface BookChatState {
  mode: BookMode
  storyBibleLockedAt: string | null
  /** A reply or change is in progress (any run of the book). */
  busy: boolean
  busyRole: string | null
  hasMore: boolean
  messages: BookChatMessage[]
}

/** A 409 from apply/undo when a target changed: confirm, then send again with force. */
export interface BookChatConflict {
  message: string
  result: string
  stale?: { id: number; label: string }[] | null
}

export interface LlmSettings {
  provider: string
  modelName: string
  endpoint: string
  apiKey?: string | null
  embeddingModelName?: string | null
  temperature?: number | null
  timeoutMs?: number | null
  reasoningEffort?: string | null
  maxTokens?: number | null
  // Image generation (Z-Image or Unsloth Studio) — part of the configuration and of presets
  imageProvider?: string | null
  imageEndpoint?: string | null
  imageApiKey?: string | null
  /** Unsloth Studio: the model to load when none is loaded — `owner/repo` or `owner/repo:file.gguf`. */
  imageModel?: string | null
  imageSteps?: number | null
  imageCfg?: number | null
  imagePortraitWidth?: number | null
  imagePortraitHeight?: number | null
  imageLandscapeWidth?: number | null
  imageLandscapeHeight?: number | null
  imageTimeoutMs?: number | null
  imageVisualStyle?: string | null
  /** Base number of illustrations per chapter; the planner may go over it when a chapter needs more. */
  imagesPerChapter?: number | null
  unloadLlmBeforeRender?: boolean
}
export interface LlmConfig extends LlmSettings {
  id?: number
  bookId?: number
}

export interface AgentRunStatus {
  role: string
  state: string
  chapterId?: number
  /** Latest progress message of an active run. */
  step?: string | null
  /** The call streaming to the UI and the content it has sent so far (active runs only). */
  stream?: { agentRole: string; chapterId: number | null; content: string } | null
}

export interface ProviderModel {
  name: string
  size: number
}

export interface AppUser {
  id: number
  username: string
  displayName?: string
  isAdmin: boolean
  createdAt?: string
  /** UI language code; null/absent = follow the browser. */
  language?: string | null
}

// Auth
export const authSetup = () => api.get<{ needsSetup: boolean }>('/auth/setup')
export const authLogin = (username: string, password: string) =>
  api.post<Session>('/auth/login', { username, password }).then(r => { applySession(r.data); return r.data })
export const authRegister = (username: string, password: string) =>
  api.post<Session>('/auth/register', { username, password }).then(r => { applySession(r.data); return r.data })
/** Revokes this browser's refresh cookie; the in-memory access token is dropped either way. */
export const authLogout = () => api.post('/auth/logout').finally(() => { clearChatCaches(); applySession(null) })
export const authMe = () => api.get<AppUser>('/auth/me')
export const updateLanguage = (language: string | null) => api.put<{ language: string | null }>('/auth/language', { language })

/** A language abook supports (UI and prompts), with its name in every supported language. */
export interface SupportedLanguage {
  code: string
  englishName: string
  nativeName: string
  names: Record<string, string>
  aliases: string[]
}
export const getLanguages = () => api.get<SupportedLanguage[]>('/languages')
export const getApiToken = () => api.get<{ token: string | null }>('/auth/api-token')
export const regenerateApiToken = () => api.post<{ token: string }>('/auth/api-token/regenerate')

// Users (admin)
export const getUsers = () => api.get<AppUser[]>('/users')
export const createUser = (username: string, password: string, isAdmin: boolean) =>
  api.post<AppUser>('/users', { username, password, isAdmin })
export const changePassword = (userId: number, newPassword: string) =>
  api.put(`/users/${userId}/password`, { newPassword })
export const changeRole = (userId: number, isAdmin: boolean) =>
  api.put(`/users/${userId}/role`, { isAdmin })

// Books
export const getBooks = () => api.get<Book[]>('/books')
export const getBook = (id: number) => api.get<Book>(`/books/${id}`)
export const createBook = (data: CreateBookRequest) =>
  api.post<Book>('/books', data)
export const updateBook = (id: number, data: Partial<Book>) => api.put<Book>(`/books/${id}`, data)
export const deleteBook = (id: number) => api.delete(`/books/${id}`)

export interface DefaultPrompts {
  /** The language the default prompts are written in (a UI language code). */
  promptLanguage?: string
  storyBibleSystemPrompt: string
  charactersSystemPrompt: string
  plotThreadsSystemPrompt: string
  chapterOutlinesSystemPrompt: string
  writerSystemPrompt: string
  editorSystemPrompt: string
  continuityCheckerSystemPrompt: string
  illustratorSystemPrompt: string
}
export const getDefaultPrompts = (bookId: number) =>
  api.get<DefaultPrompts>(`/books/${bookId}/default-prompts`)

// Chapters
/** All the book's chapters in book order, archived ones included (the UI shows them in their place). */
export const getChapters = (bookId: number) =>
  api.get<Chapter[]>(`/books/${bookId}/chapters`, { params: { includeArchived: true } })
/** A wording the written chapters keep using: how often, and in how many chapters. */
export interface RepeatedPhrase { phrase: string; count: number; chapters: number }
export const getRepeatedPhrases = (bookId: number) =>
  api.get<RepeatedPhrase[]>(`/books/${bookId}/chapters/repeated-phrases`)
export const getChapter = (bookId: number, chapterId: number) =>
  api.get<Chapter>(`/books/${bookId}/chapters/${chapterId}`)
/**
 * Adds a chapter at the end, or right after `afterChapterId`, or first (`atStart`); later chapters are renumbered.
 * It gets a section of its own unless `sameSection` (join the anchor's section) or `sectionId` (into that section).
 */
export const createChapter = (bookId: number, data: {
  title: string; outline: string; afterChapterId?: number | null; atStart?: boolean; sameSection?: boolean; sectionId?: number | null
}) => api.post<Chapter>(`/books/${bookId}/chapters`, { number: 0, ...data })
/** What a structure change returns: the book's sections and chapters, renumbered. */
export interface StructureResult { note: string; sections: Section[]; chapters: Chapter[] }
/**
 * Moves a chapter to right after `afterChapterId` (null = to the start). A chapter alone in its section moves its
 * section; otherwise it joins the anchor's section.
 */
export const moveChapter = (bookId: number, chapterId: number, afterChapterId: number | null) =>
  api.post<StructureResult>(`/books/${bookId}/chapters/${chapterId}/move`,
    { afterChapterId, atStart: afterChapterId === null })
/** Moves a chapter into a section, after one of its chapters (null = first in it). */
export const moveChapterToSection = (bookId: number, chapterId: number, sectionId: number, afterChapterId: number | null) =>
  api.post<StructureResult>(`/books/${bookId}/chapters/${chapterId}/move-to-section`, { sectionId, afterChapterId })

// Sections
export const getSections = (bookId: number) =>
  api.get<Section[]>(`/books/${bookId}/sections`, { params: { includeArchived: true } })
/** The most chapters a section is recommended to have; more is allowed. */
export const RECOMMENDED_MAX_SECTION_CHAPTERS = 10
/**
 * Lists are comma-separated names. A section with one chapter sharing its plan saves that chapter's outline too. Fields left out keep their
 * values; `plannedChapters` alone changes only how many chapters the section is planned for.
 */
export const updateSection = (bookId: number, sectionId: number, data: Partial<{
  title: string; outline: string; povCharacter: string; charactersInvolved: string; plotThreads: string
  foreshadowingNotes: string; payoffNotes: string; plannedChapters: number
} & PlanBrief>) => api.put<StructureResult>(`/books/${bookId}/sections/${sectionId}`, data)
/** Moves a section with its chapters after `afterSectionId` (null = to the start). */
export const moveSection = (bookId: number, sectionId: number, afterSectionId: number | null) =>
  api.post<StructureResult>(`/books/${bookId}/sections/${sectionId}/move`, { afterSectionId, atStart: afterSectionId === null })
export const archiveSection = (bookId: number, sectionId: number) =>
  api.post<StructureResult>(`/books/${bookId}/sections/${sectionId}/archive`)
export const restoreSection = (bookId: number, sectionId: number) =>
  api.post<StructureResult>(`/books/${bookId}/sections/${sectionId}/restore`)
/** Sections in order. */
export const sectionsInOrder = (sections: Section[]) =>
  [...sections].sort((a, b) => a.sortOrder - b.sortOrder || a.id - b.id)
/**
 * Short navigation labels for the active chapters, by chapter id: the section number, plus ".k" (the chapter's place
 * in its section) when the section has several active chapters — "3" or "3.2".
 */
export const chapterNavLabels = (chapters: Chapter[], sections: Section[]) => {
  const sectionNumber = new Map(sections.map(s => [s.id, s.number]))
  const active = inBookOrder(chapters).filter(c => !c.isArchived)
  const perSection = new Map<number, number>()
  for (const c of active) if (c.sectionId != null) perSection.set(c.sectionId, (perSection.get(c.sectionId) ?? 0) + 1)
  const seen = new Map<number, number>()
  const labels = new Map<number, string>()
  for (const c of active) {
    const sn = c.sectionId != null ? sectionNumber.get(c.sectionId) : undefined
    if (sn === undefined) { labels.set(c.id, String(c.number)); continue }
    const k = (seen.get(c.sectionId!) ?? 0) + 1
    seen.set(c.sectionId!, k)
    labels.set(c.id, (perSection.get(c.sectionId!) ?? 1) > 1 ? `${sn}.${k}` : String(sn))
  }
  return labels
}

/** A JSON name list (as stored) as comma-separated text. */
export const nameList = (json: string) => {
  try { return (JSON.parse(json || '[]') as string[]).join(', ') } catch { return '' }
}
/** Splits a chapter by its outline; both halves go back to Outlined to be written again. */
export const splitChapter = (bookId: number, chapterId: number, data: { firstOutline: string; secondTitle: string; secondOutline: string }) =>
  api.post<{ first: Chapter; second: Chapter }>(`/books/${bookId}/chapters/${chapterId}/split`, data)
/** Applies exact-match prose replacements to a chapter and saves a normal version. */
export const patchChapter = (bookId: number, chapterId: number, patches: { old: string; replacement: string }[]) =>
  api.post<{ chapter: Chapter; applied: number }>(`/books/${bookId}/chapters/${chapterId}/patch`, { patches })
/** Appends the adjacent second chapter into the first and archives the second. */
export const mergeChapter = (bookId: number, chapterId: number, secondChapterId: number) =>
  api.post<{ first: Chapter; second: Chapter }>(`/books/${bookId}/chapters/${chapterId}/merge`, { secondChapterId })
/** Chapters in book order (place, then id). */
export const inBookOrder = (chapters: Chapter[]) =>
  [...chapters].sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0) || a.id - b.id)
export const updateChapter = (bookId: number, chapterId: number, data: Partial<Chapter>) =>
  api.put<Chapter>(`/books/${bookId}/chapters/${chapterId}`, data)
/**
 * 🧹 Clears a written chapter back to its outline (a new empty version — the text stays in its history — with its
 * summary and RAG passages dropped), then returns the chapter as it is now.
 */
export const clearChapterContent = async (bookId: number, chapter: Chapter) => {
  await api.post(`/books/${bookId}/agent/clear/${chapter.id}`)
  return getChapter(bookId, chapter.id)
}
/** 🧹✍️ Clears the chapter, then writes it again from its outline — the writer never sees the old text. */
export const startCleanRewrite = (bookId: number, chapterId: number) =>
  api.post(`/books/${bookId}/agent/cleanrewrite/${chapterId}`)
export const archiveChapter = (bookId: number, chapterId: number) =>
  api.post(`/books/${bookId}/chapters/${chapterId}/archive`)
export const restoreChapter = (bookId: number, chapterId: number) =>
  api.post<Chapter>(`/books/${bookId}/chapters/${chapterId}/restore`)

// Messages
export const getMessages = (bookId: number, signal?: AbortSignal, chapterId?: number) =>
  api.get<AgentMessage[]>(`/books/${bookId}/messages`, { params: { chapterId }, signal })
export const clearMessages = (bookId: number) =>
  api.delete(`/books/${bookId}/messages`)
export const postAnswer = (bookId: number, messageId: number, answer: string) =>
  api.post(`/books/${bookId}/messages/answer`, { messageId, answer })

// Book chat (Interactive books). Replies and applied changes arrive over SignalR (BookChatUpdated).
export const getBookChat = (bookId: number, before?: number, limit = 50) =>
  api.get<BookChatState>(`/books/${bookId}/book-chat`, { params: { before, limit } })
export const sendBookChat = (bookId: number, message: string) =>
  api.post<{ messageId: number }>(`/books/${bookId}/book-chat`, { message })
/** "Anything else?" on a reply's suggestions: a revised list covering the note replaces the open ones. */
export const reviseBookChat = (bookId: number, messageId: number, message: string) =>
  api.post<{ messageId: number }>(`/books/${bookId}/book-chat/revise/${messageId}`, { message })
/** The author means it: conflict `index` of a reply becomes a note, and the chat stops raising it. */
export const acceptBookChatConflict = (bookId: number, messageId: number, index: number) =>
  api.post<{ message?: string }>(`/books/${bookId}/book-chat/messages/${messageId}/conflicts/${index}/accept`)
export const retryBookChat = (bookId: number, messageId: number) =>
  api.post(`/books/${bookId}/book-chat/retry/${messageId}`)
export const kickoffBookChat = (bookId: number) =>
  api.post(`/books/${bookId}/book-chat/kickoff`)
export const applyProposals = (bookId: number, ids: number[], force = false) =>
  api.post(`/books/${bookId}/book-chat/proposals/apply`, { ids, force })
export const rejectProposals = (bookId: number, ids: number[]) =>
  api.post(`/books/${bookId}/book-chat/proposals/reject`, { ids })
export const undoProposal = (bookId: number, proposalId: number, force = false) =>
  api.post(`/books/${bookId}/book-chat/proposals/${proposalId}/undo`, { force })
export const lockStoryBible = (bookId: number) => api.post(`/books/${bookId}/book-chat/lock-bible`)
export const unlockStoryBible = (bookId: number) => api.post(`/books/${bookId}/book-chat/unlock-bible`)

// Agent actions
export const startPlanning = (bookId: number) => api.post(`/books/${bookId}/agent/plan`)

// Planning phases
export const completePlanningPhase = (bookId: number, phase: string) =>
  api.post(`/books/${bookId}/planning-phases/${phase}/complete`)
export const reopenPlanningPhase = (bookId: number, phase: string) =>
  api.post(`/books/${bookId}/planning-phases/${phase}/reopen`)
export const clearPlanningPhase = (bookId: number, phase: string) =>
  api.delete(`/books/${bookId}/planning-phases/${phase}`)
/**
 * ✍️ Write (or rewrite from its outline) one chapter — the server picks how by the book's mode: Interactive books in
 * the book chat, Autonomous books through Write Book's cycle (pre-check, write, check, fixes).
 */
export const startWriting = (bookId: number, chapterId: number) =>
  api.post(`/books/${bookId}/agent/write/${chapterId}`)
/** Divides a section into chapters (a run); `chapters` omitted = the section's planned count when above 1, else the planner decides (2-4). */
export const breakDownSection = (bookId: number, sectionId: number, chapters?: number) =>
  api.post(`/books/${bookId}/agent/breakdown/${sectionId}`, null, { params: chapters ? { chapters } : {} })
/** 🖋 Edit prose of a written chapter — the Editor (Autonomous) or a revision in the book chat (Interactive). */
export const startEditing = (bookId: number, chapterId: number) =>
  api.post(`/books/${bookId}/agent/edit/${chapterId}`)
/** 📝 Summarizes a written chapter again in the book chat (Interactive books only). */
export const startSummarizing = (bookId: number, chapterId: number) =>
  api.post(`/books/${bookId}/agent/summarize/${chapterId}`)
/** The whole manuscript, one chapter, or each written chapter of one section. */
export const startContinuityCheck = (bookId: number, target?: { chapterId?: number; sectionId?: number }) =>
  api.post(`/books/${bookId}/agent/continuity`, null, { params: target ?? {} })
/** ✍️ Writes a section's unwritten chapters, one after another — the book chat (Interactive) or Write Book's cycle. */
export const startSectionWriting = (bookId: number, sectionId: number) =>
  api.post(`/books/${bookId}/agent/write-section/${sectionId}`)
export const startWorkflow = (bookId: number) => api.post(`/books/${bookId}/agent/workflow/start`)
export const stopWorkflow = (bookId: number) => api.post(`/books/${bookId}/agent/workflow/stop`)
export const getAgentStatus = (bookId: number) =>
  api.get<AgentRunStatus>(`/books/${bookId}/agent/status`)

// Token usage
export interface TokenUsageRecord {
  id: number
  chapterId: number | null
  agentRole: string
  promptTokens: number
  completionTokens: number
  stepLabel?: string | null   // non-null = workflow step row (not token usage)
  endpoint?: string | null
  modelName?: string | null
  failed?: boolean
  failureReason?: string | null
  createdAt: string
}
export const getTokenUsage = (bookId: number, signal?: AbortSignal) =>
  api.get<TokenUsageRecord[]>(`/books/${bookId}/token-usage`, { signal })
export const clearTokenUsage = (bookId: number) =>
  api.delete(`/books/${bookId}/token-usage`)


// LLM Config
/** A book's own LLM settings (null when it has none) — there is no user-level or global configuration. */
export const getLlmConfig = (bookId: number) =>
  api.get<LlmConfig | null>('/configuration', { params: { bookId } })
export const updateLlmConfig = (data: LlmConfig & { bookId: number }) => api.put<LlmConfig>('/configuration', data)
export interface ImageGenHealth { ready: boolean; status: string; detail?: string | null }
/** A POST so the image API key stays out of the URL. */
export const getImageHealth = (endpoint: string, provider?: string | null, apiKey?: string | null, model?: string | null) =>
  api.post<ImageGenHealth>('/configuration/image-health', {
    endpoint,
    provider: provider ?? undefined,
    apiKey: apiKey || undefined,
    model: model || undefined,
  })

// Models
// The key travels in a header, never the URL, so it can't end up in access logs.
export const getModels = (endpoint?: string | null, provider?: string | null, apiKey?: string | null) =>
  api.get<ProviderModel[]>('/models', {
    params: { endpoint: endpoint ?? undefined, provider: provider ?? undefined },
    headers: apiKey ? { 'X-Api-Key': apiKey } : undefined,
  })
/** The server's explanation of a failed model list request, for showing next to the model picker. */
export const modelsErrorMessage = (err: unknown) =>
  (axios.isAxiosError(err) && err.response?.data?.message) || translateNow('llm.modelsFailed')

// Story Bible
export interface StoryBible {
  id?: number
  bookId: number
  settingDescription: string
  timePeriod: string
  themes: string
  toneAndStyle: string
  worldRules: string
  notes: string
  createdAt?: string
  updatedAt?: string
}
export const getStoryBible = (bookId: number, signal?: AbortSignal) =>
  api.get<StoryBible>(`/books/${bookId}/story-bible`, { signal })
export const updateStoryBible = (bookId: number, data: Omit<StoryBible, 'id' | 'bookId' | 'createdAt' | 'updatedAt'>) =>
  api.put<StoryBible>(`/books/${bookId}/story-bible`, data)

// Character Cards
export interface CharacterCard {
  id: number
  bookId: number
  name: string
  role: string
  /** In the story: "1995", "1995-04" or "1995-04-12". */
  birthDate: string
  physicalDescription: string
  personality: string
  backstory: string
  goalMotivation: string
  arc: string
  firstAppearanceChapterNumber?: number | null
  notes: string
  isArchived?: boolean
  /** Canonical appearance wording the illustrator repeats in every image prompt. */
  visualPrompt?: string
  imageSeed?: number | null
  createdAt?: string
  updatedAt?: string
}
export interface CharacterCardVersion {
  id: number
  characterCardId: number
  bookId: number
  versionNumber: number
  name: string
  role: string
  /** In the story: "1995", "1995-04" or "1995-04-12". */
  birthDate: string
  physicalDescription: string
  personality: string
  backstory: string
  goalMotivation: string
  arc: string
  firstAppearanceChapterNumber?: number | null
  notes: string
  createdBy: string
  createdAt: string
}
export type CharacterCardInput = Omit<CharacterCard, 'id' | 'bookId' | 'createdAt' | 'updatedAt' | 'visualPrompt' | 'imageSeed'>
export const getCharacters = (bookId: number, includeArchived = false, signal?: AbortSignal) =>
  api.get<CharacterCard[]>(`/books/${bookId}/characters`, { params: includeArchived ? { includeArchived: true } : undefined, signal })
export const createCharacter = (bookId: number, data: CharacterCardInput) =>
  api.post<CharacterCard>(`/books/${bookId}/characters`, data)
export const updateCharacter = (bookId: number, cardId: number, data: CharacterCardInput) =>
  api.put<CharacterCard>(`/books/${bookId}/characters/${cardId}`, data)
export const archiveCharacter = (bookId: number, cardId: number) =>
  api.post(`/books/${bookId}/characters/${cardId}/archive`)
export const unarchiveCharacter = (bookId: number, cardId: number) =>
  api.post<CharacterCard>(`/books/${bookId}/characters/${cardId}/unarchive`)
export const deleteCharacter = (bookId: number, cardId: number) =>
  api.delete(`/books/${bookId}/characters/${cardId}`)
export const getCharacterHistory = (bookId: number, cardId: number) =>
  api.get<CharacterCardVersion[]>(`/books/${bookId}/characters/${cardId}/history`)
export const restoreCharacterVersion = (bookId: number, cardId: number, versionId: number) =>
  api.post<CharacterCard>(`/books/${bookId}/characters/${cardId}/history/${versionId}/restore`)

// Clarifications — answered planning questions and author notes, appended to the premise in every prompt
export interface Clarification {
  id: number
  bookId: number
  question: string
  /** Empty while the planner's question awaits an answer. */
  answer: string
  isArchived: boolean
  /** Awaiting an answer (active and unanswered); a waiting planning run resumes once none are left. */
  isOpen: boolean
  /** Who answered (or added) it when not in the web UI, e.g. "Telegram · @anna · Writers' room". */
  origin?: string | null
  /** Where it reaches the prompts: with the premise (Memo), as a rule never to break, as the current state, as style, as a voice sample. */
  kind: ClarificationKind
  /** First / last chapter it applies to (ids; null = from the start / to the end). Both null = the whole book. */
  fromChapterId?: number | null
  toChapterId?: number | null
  /** Display numbers of those chapters as loaded. */
  fromChapterNumber?: number | null
  toChapterNumber?: number | null
  createdAt: string
  updatedAt: string
}
export type ClarificationKind = 'Memo' | 'Rule' | 'State' | 'Style' | 'Voice'
export const CLARIFICATION_KINDS: ClarificationKind[] = ['Memo', 'Rule', 'State', 'Style', 'Voice']
/** What a create or edit sends: the kind and range are kept when left out. */
export interface ClarificationInput {
  question: string
  answer: string
  kind?: ClarificationKind
  range?: { fromChapterId: number | null; toChapterId: number | null }
}
export const getClarifications = (bookId: number, includeArchived = false, signal?: AbortSignal) =>
  api.get<Clarification[]>(`/books/${bookId}/clarifications`, { params: includeArchived ? { includeArchived: true } : undefined, signal })
export const createClarification = (bookId: number, data: ClarificationInput) =>
  api.post<Clarification>(`/books/${bookId}/clarifications`, data)
export const updateClarification = (bookId: number, id: number, data: ClarificationInput) =>
  api.put<Clarification>(`/books/${bookId}/clarifications/${id}`, data)
/** Notes whose range ends right before / starts right after a just-inserted chapter — to offer extending them. */
export const getAdjacentClarifications = (bookId: number, chapterId: number) =>
  api.get<{ clarification: Clarification; extendEnd: boolean }[]>(`/books/${bookId}/clarifications/adjacent/${chapterId}`)
export const archiveClarification = (bookId: number, id: number) =>
  api.post<Clarification>(`/books/${bookId}/clarifications/${id}/archive`)
export const unarchiveClarification = (bookId: number, id: number) =>
  api.post<Clarification>(`/books/${bookId}/clarifications/${id}/unarchive`)

/** One saved state of a clarification's question and answer (newest first from the API). */
export interface ClarificationVersion {
  id: number
  clarificationId: number
  versionNumber: number
  question: string
  answer: string
  createdBy: string
  createdAt: string
}
export const getClarificationHistory = (bookId: number, id: number) =>
  api.get<ClarificationVersion[]>(`/books/${bookId}/clarifications/${id}/history`)
export const restoreClarificationVersion = (bookId: number, id: number, versionId: number) =>
  api.post<Clarification>(`/books/${bookId}/clarifications/${id}/history/${versionId}/restore`)

// Plot Threads
export interface PlotThread {
  id: number
  bookId: number
  name: string
  description: string
  type: string
  introducedChapterNumber?: number | null
  resolvedChapterNumber?: number | null
  status: string
  /** Where the thread is heading: its end state, with no fixed section. */
  payoff?: string
  /** The chapter that last moved the thread (set by the chapter summarizer). */
  lastAdvancedChapterId?: number | null
  isArchived?: boolean
  createdAt?: string
  updatedAt?: string
}
export interface PlotThreadVersion {
  id: number
  plotThreadId: number
  bookId: number
  versionNumber: number
  name: string
  description: string
  type: string
  introducedChapterNumber?: number | null
  resolvedChapterNumber?: number | null
  status: string
  payoff?: string
  createdBy: string
  createdAt: string
}
export const getPlotThreads = (bookId: number, includeArchived = false, signal?: AbortSignal) =>
  api.get<PlotThread[]>(`/books/${bookId}/plot-threads`, { params: includeArchived ? { includeArchived: true } : undefined, signal })
export const createPlotThread = (bookId: number, data: Omit<PlotThread, 'id' | 'bookId' | 'createdAt' | 'updatedAt'>) =>
  api.post<PlotThread>(`/books/${bookId}/plot-threads`, data)
export const updatePlotThread = (bookId: number, threadId: number, data: Omit<PlotThread, 'id' | 'bookId' | 'createdAt' | 'updatedAt'>) =>
  api.put<PlotThread>(`/books/${bookId}/plot-threads/${threadId}`, data)
export const archivePlotThread = (bookId: number, threadId: number) =>
  api.post(`/books/${bookId}/plot-threads/${threadId}/archive`)
export const unarchivePlotThread = (bookId: number, threadId: number) =>
  api.post<PlotThread>(`/books/${bookId}/plot-threads/${threadId}/unarchive`)
export const deletePlotThread = (bookId: number, threadId: number) =>
  api.delete(`/books/${bookId}/plot-threads/${threadId}`)
export const getPlotThreadHistory = (bookId: number, threadId: number) =>
  api.get<PlotThreadVersion[]>(`/books/${bookId}/plot-threads/${threadId}/history`)
export const restorePlotThreadVersion = (bookId: number, threadId: number, versionId: number) =>
  api.post<PlotThread>(`/books/${bookId}/plot-threads/${threadId}/history/${versionId}/restore`)

// Locations
export interface LocationCard {
  id: number
  bookId: number
  name: string
  description: string
  rules: string
  notes: string
  isArchived?: boolean
  createdAt?: string
  updatedAt?: string
}
export type LocationInput = Pick<LocationCard, 'name' | 'description' | 'rules' | 'notes'>
export const getLocations = (bookId: number, includeArchived = false, signal?: AbortSignal) =>
  api.get<LocationCard[]>(`/books/${bookId}/locations`, { params: includeArchived ? { includeArchived: true } : undefined, signal })
export const createLocation = (bookId: number, data: LocationInput) =>
  api.post<LocationCard>(`/books/${bookId}/locations`, data)
export const updateLocation = (bookId: number, locationId: number, data: LocationInput) =>
  api.put<LocationCard>(`/books/${bookId}/locations/${locationId}`, data)
export const archiveLocation = (bookId: number, locationId: number) =>
  api.post<LocationCard>(`/books/${bookId}/locations/${locationId}/archive`)
export const restoreLocation = (bookId: number, locationId: number) =>
  api.post<LocationCard>(`/books/${bookId}/locations/${locationId}/restore`)

// Changes of characters and locations over the book: what is true of one from a chapter on
export interface StoryChange {
  id: number
  bookId: number
  characterCardId?: number | null
  locationCardId?: number | null
  fromChapterId: number
  description: string
  isArchived?: boolean
  createdAt?: string
  updatedAt?: string
}
export type StoryChangeInput = Pick<StoryChange, 'characterCardId' | 'locationCardId' | 'fromChapterId' | 'description'>
export const getStoryChanges = (bookId: number, signal?: AbortSignal) =>
  api.get<StoryChange[]>(`/books/${bookId}/changes`, { signal })
export const createStoryChange = (bookId: number, data: StoryChangeInput) =>
  api.post<StoryChange>(`/books/${bookId}/changes`, data)
export const updateStoryChange = (bookId: number, changeId: number, data: StoryChangeInput) =>
  api.put<StoryChange>(`/books/${bookId}/changes/${changeId}`, data)
export const archiveStoryChange = (bookId: number, changeId: number) =>
  api.post<StoryChange>(`/books/${bookId}/changes/${changeId}/archive`)

// LLM Presets
export interface LlmPreset extends LlmSettings {
  id: number
  /** Null for a shared preset: usable by everyone, changed only by admins. */
  userId?: number | null
  name: string
  createdAt?: string
  updatedAt?: string
}
/** `shared` (admins only) makes a new preset — or an admin's own one — shared; sharing cannot be undone. */
export type PresetInput = Omit<LlmPreset, 'id' | 'userId' | 'createdAt' | 'updatedAt'> & { shared?: boolean }
export const getPresets = () => api.get<LlmPreset[]>('/presets')
export const createPreset = (data: PresetInput) =>
  api.post<LlmPreset>('/presets', data)
export const updatePreset = (id: number, data: PresetInput) =>
  api.put<LlmPreset>(`/presets/${id}`, data)
export const deletePreset = (id: number) => api.delete(`/presets/${id}`)
/** The preset copied into every new book (null when the user has none). */
export const getDefaultPreset = () => api.get<{ presetId: number | null }>('/presets/default')
export const setDefaultPreset = (id: number) => api.put<{ presetId: number }>(`/presets/${id}/default`)

// Story Bible history / snapshots
export interface StoryBibleSnapshotMeta {
  id: number
  bookId: number
  settingDescription: string
  timePeriod: string
  themes: string
  toneAndStyle: string
  worldRules: string
  notes: string
  reason: string
  createdAt: string
}
export const getStoryBibleHistory = (bookId: number) =>
  api.get<StoryBibleSnapshotMeta[]>(`/books/${bookId}/story-bible/history`)
export const getStoryBibleSnapshot = (bookId: number, snapshotId: number) =>
  api.get<StoryBibleSnapshotMeta>(`/books/${bookId}/story-bible/history/${snapshotId}`)
export const restoreStoryBibleSnapshot = (bookId: number, snapshotId: number) =>
  api.post<StoryBible>(`/books/${bookId}/story-bible/history/${snapshotId}/restore`)

// Shared metadata type for Characters and Plot Threads snapshots (no DataJson)
export interface ContentSnapshotMeta {
  id: number
  bookId: number
  reason: string
  source: string
  createdAt: string
}
/** @deprecated Use ContentSnapshotMeta */
export type CharactersSnapshotMeta = ContentSnapshotMeta
/** @deprecated Use ContentSnapshotMeta */
export type PlotThreadsSnapshotMeta = ContentSnapshotMeta

export const getCharactersHistory = (bookId: number) =>
  api.get<ContentSnapshotMeta[]>(`/books/${bookId}/characters/history`)
export const getCharactersSnapshot = (bookId: number, snapshotId: number) =>
  api.get<{ id: number; bookId: number; dataJson: string; reason: string; source: string; createdAt: string }>(`/books/${bookId}/characters/history/${snapshotId}`)
export const restoreCharactersSnapshot = (bookId: number, snapshotId: number) =>
  api.post<CharacterCard[]>(`/books/${bookId}/characters/history/${snapshotId}/restore`)

export const getPlotThreadsHistory = (bookId: number) =>
  api.get<ContentSnapshotMeta[]>(`/books/${bookId}/plot-threads/history`)
export const getPlotThreadsSnapshot = (bookId: number, snapshotId: number) =>
  api.get<{ id: number; bookId: number; dataJson: string; reason: string; source: string; createdAt: string }>(`/books/${bookId}/plot-threads/history/${snapshotId}`)
export const restorePlotThreadsSnapshot = (bookId: number, snapshotId: number) =>
  api.post<PlotThread[]>(`/books/${bookId}/plot-threads/history/${snapshotId}/restore`)

// Chapter version history
export interface ChapterVersionMeta {
  id: number
  versionNumber: number
  createdBy: string
  isActive: boolean
  hasEmbeddings: boolean
  wordCount: number
  createdAt: string
}
export interface ChapterVersionFull extends PlanBrief {
  id: number
  chapterId: number
  bookId: number
  versionNumber: number
  title: string
  outline: string
  content: string
  status: string
  povCharacter: string
  foreshadowingNotes: string
  payoffNotes: string
  createdBy: string
  isActive: boolean
  hasEmbeddings: boolean
  createdAt: string
}
export const getChapterVersions = (bookId: number, chapterId: number) =>
  api.get<ChapterVersionMeta[]>(`/books/${bookId}/chapters/${chapterId}/versions`)
export const getChapterVersion = (bookId: number, chapterId: number, versionId: number) =>
  api.get<ChapterVersionFull>(`/books/${bookId}/chapters/${chapterId}/versions/${versionId}`)
export const activateChapterVersion = (bookId: number, chapterId: number, versionId: number) =>
  api.post<{ chapter: Chapter; version: ChapterVersionMeta }>(`/books/${bookId}/chapters/${chapterId}/versions/${versionId}/activate`)

// Profile
export const updateProfile = (displayName: string) =>
  api.patch<{ displayName: string }>('/auth/profile', { displayName })

// Public library
export interface PublicBookItem {
  id: number
  title: string
  genre: string
  targetChapterCount: number
  writtenChapterCount: number
  status: string
  language: string
  authorDisplayName: string
  createdAt: string
  updatedAt: string
}

export interface PublicBooksResponse {
  items: PublicBookItem[]
  totalCount: number
  page: number
  pageSize: number
  totalPages: number
}

export interface PublicChapter {
  id: number
  number: number
  title: string
  outline: string
  content: string
  status: string
  /** The part heading ("I. Title") this chapter starts, when the book shows its sections; otherwise null. */
  part?: string | null
  /** Sidebar label: "3" / "3.2" (section.chapter) when the book shows its sections, else the chapter number. */
  navLabel?: string
}

export interface PublicBookDetail {
  id: number
  title: string
  genre: string
  language: string
  premise: string
  status: string
  targetChapterCount: number
  writtenChapterCount: number
  createdAt: string
  updatedAt: string
  chapters: PublicChapter[]
  illustrations?: Illustration[]
}

export const getPublicConfig = () =>
  api.get<{ isPublicMode: boolean }>('/public/config')

export const getPublicGenres = () =>
  api.get<string[]>('/public/genres')

export interface PublicBooksParams {
  page?: number
  pageSize?: number
  author?: string
  genre?: string
  chapterCount?: number
}

export const getPublicBooks = (params: PublicBooksParams = {}) =>
  api.get<PublicBooksResponse>('/public/books', { params })

export const getPublicBook = (id: number) =>
  api.get<PublicBookDetail>(`/public/books/${id}`)

// Illustrations
export type IllustrationKind = 'Scene' | 'Cover' | 'Portrait'
export type IllustrationOrientation = 'Portrait' | 'Landscape' | 'Square'
export type IllustrationStatus = 'Planned' | 'Rendered' | 'Failed'
export interface Illustration {
  id: number
  chapterId: number | null
  kind: IllustrationKind
  characterCardId: number | null
  paragraphNumber: number
  /** 0-based paragraph the image follows in the current chapter text; -1 for covers and portraits. */
  paragraphIndex: number
  anchorText: string
  caption: string
  prompt: string
  negativePrompt: string
  orientation: IllustrationOrientation
  focusCharacterId: number | null
  characters: string[]
  seed: number | null
  /** Planned = needs rendering (an edited illustration keeps its previous image until then). */
  status: IllustrationStatus
  error: string | null
  imageId: number | null
  updatedAt: string
}
export interface IllustrationInput {
  kind?: IllustrationKind
  chapterId?: number | null
  paragraphNumber?: number
  caption?: string
  prompt?: string
  negativePrompt?: string
  orientation?: IllustrationOrientation
  /** 0 clears the focus character. */
  focusCharacterId?: number
  characters?: string[]
}
export type IllustrationPlanScope = 'Missing' | 'Chapter' | 'Cover' | 'Characters' | 'Style'
export type RenderScope = 'All' | 'Portraits' | 'Chapter' | 'Character' | 'Single'

export const getIllustrations = (bookId: number, params?: { chapterId?: number; kind?: IllustrationKind }, signal?: AbortSignal) =>
  api.get<Illustration[]>(`/books/${bookId}/illustrations`, { params, signal })
export const createIllustration = (bookId: number, data: IllustrationInput) =>
  api.post<Illustration>(`/books/${bookId}/illustrations`, data)
export const updateIllustration = (bookId: number, id: number, data: IllustrationInput) =>
  api.put<Illustration>(`/books/${bookId}/illustrations/${id}`, data)
export const deleteIllustration = (bookId: number, id: number) =>
  api.delete(`/books/${bookId}/illustrations/${id}`)
export const updateCharacterVisual = (bookId: number, cardId: number, visualPrompt: string) =>
  api.put<{ id: number; visualPrompt: string; imageSeed: number | null; updatedIllustrations: number }>(
    `/books/${bookId}/illustrations/characters/${cardId}/visual`, { visualPrompt })
export interface ArtDirection { style: string; portraitFraming: string; negativePrompt: string }
export const updateArtDirection = (bookId: number, data: ArtDirection) =>
  api.put<ArtDirection & { markedForRerender: number }>(`/books/${bookId}/illustrations/style`, data)
export type VisualAssetKind = 'Object' | 'Outfit' | 'Location' | 'Creature' | 'Vehicle' | 'Other'
/** A recurring prop, outfit, place … whose description every prompt showing it repeats word for word. */
export interface VisualAsset {
  id: number
  name: string
  kind: VisualAssetKind
  description: string
  /** Set for a character's usual outfit. */
  characterCardId: number | null
  firstChapterNumber: number | null
}
export interface VisualAssetInput { name?: string; kind?: VisualAssetKind; description?: string }
export const getVisualAssets = (bookId: number) =>
  api.get<VisualAsset[]>(`/books/${bookId}/illustrations/assets`)
export const createVisualAsset = (bookId: number, data: VisualAssetInput) =>
  api.post<VisualAsset>(`/books/${bookId}/illustrations/assets`, data)
export const updateVisualAsset = (bookId: number, id: number, data: VisualAssetInput) =>
  api.put<{ asset: VisualAsset; updatedIllustrations: number }>(`/books/${bookId}/illustrations/assets/${id}`, data)
export const deleteVisualAsset = (bookId: number, id: number) =>
  api.delete(`/books/${bookId}/illustrations/assets/${id}`)
export const planIllustrations = (bookId: number, scope: IllustrationPlanScope, targetId?: number) =>
  api.post(`/books/${bookId}/illustrations/plan`, { scope, targetId })
export const renderIllustrations = (bookId: number, scope: RenderScope, targetId?: number, reroll = false) =>
  api.post(`/books/${bookId}/illustrations/render`, { scope, targetId, reroll })
/**
 * Image paths relative to /api, loaded with `useAuthedImage` (they need the access token).
 * They are immutable: a re-render produces a new image id.
 */
export const bookImagePath = (bookId: number, imageId: number) => `/books/${bookId}/images/${imageId}`
export const publicBookImagePath = (bookId: number, imageId: number) => `/public/books/${bookId}/images/${imageId}`


// ── Telegram ──────────────────────────────────────────────────────────────────
// Chats and topics bound to the book: whoever can post there uses the book at the binding's level.

export type TelegramAccessLevel = 'Read' | 'Participate' | 'Control'
export type TelegramFileFormat = 'epub' | 'fb2' | 'html'

export interface TelegramBinding {
  id: number
  chatType: 'private' | 'group' | 'supergroup' | 'channel'
  chatTitle: string
  isTopic: boolean
  level: TelegramAccessLevel
  /** Starting, stopping and applying need Telegram admin rights in the chat. */
  controlAdminsOnly: boolean
  fileFormat: TelegramFileFormat
  /** Private chats: show the text being written as a live draft. */
  liveDrafts: boolean
  createdAt: string
}

export interface TelegramState {
  /** TELEGRAM_BOT_TOKEN is set. */
  enabled: boolean
  ready: boolean
  problem: string | null
  botUsername: string | null
  /** Topic mode in private chats is on: each book gets its own topic. */
  privateTopics: boolean
  webhook: boolean
  /** What the signed-in user's new chats get unless another format is picked. */
  defaultFileFormat: TelegramFileFormat
  bindings: TelegramBinding[]
}

export interface TelegramCode {
  code: string
  expiresAt: string
  privateLink: string | null
  groupLink: string | null
  bindCommand: string
}

export const getTelegram = (bookId: number) => api.get<TelegramState>(`/books/${bookId}/telegram`)
export const createTelegramCode = (bookId: number, level: TelegramAccessLevel, fileFormat: TelegramFileFormat) =>
  api.post<TelegramCode>(`/books/${bookId}/telegram/codes`, { level, fileFormat })
export const updateTelegramBinding = (bookId: number, id: number,
  data: Partial<Pick<TelegramBinding, 'level' | 'controlAdminsOnly' | 'fileFormat' | 'liveDrafts'>>) =>
  api.put<TelegramBinding>(`/books/${bookId}/telegram/bindings/${id}`, data)
export const revokeTelegramBinding = (bookId: number, id: number) =>
  api.delete(`/books/${bookId}/telegram/bindings/${id}`)

// ── Rewind ────────────────────────────────────────────────────────────────────
// Restores the whole book (and its chat) to an earlier moment as a new state.

export interface RewindPoint {
  at: string
  /** chat-before, chat-after, chapter-version, run-before, run-after */
  kind: string
  label: string
}

export type RewindChangeKind = 'Restore' | 'Archive' | 'Recreate'

export interface RewindChange {
  entityType: string
  entityId: number
  kind: RewindChangeKind
  label: string
  fields: string[]
}

export interface RewindPlan {
  bookId: number
  at: string
  changes: RewindChange[]
  hiddenChatMessages: number
  fingerprint: string
  isEmpty: boolean
}

export const getRewindPoints = (bookId: number, before?: string) =>
  api.get<{ earliest: string | null; points: RewindPoint[] }>(`/books/${bookId}/rewind/points`, { params: before ? { before } : undefined })
export const previewRewind = (bookId: number, at: string) =>
  api.get<RewindPlan>(`/books/${bookId}/rewind/preview`, { params: { at } })
export const rewindBook = (bookId: number, at: string, fingerprint: string) =>
  api.post(`/books/${bookId}/rewind`, { at, fingerprint })

// ── Telegram account ──────────────────────────────────────────────────────────
// Linking the signed-in user to a Telegram account: books can then be created and managed in the private chat with the bot.

export interface TelegramAccountState {
  enabled: boolean
  ready: boolean
  problem: string | null
  botUsername: string | null
  linked: { username: string | null; linkedAt: string | null } | null
  /** What new chats get (HTML unless the user chose another). */
  fileFormat: TelegramFileFormat
}

export const getTelegramAccount = () => api.get<TelegramAccountState>('/telegram/account')
export const createTelegramAccountCode = () =>
  api.post<{ link: string | null; command: string; expiresAt: string }>('/telegram/account/code')
/** The file format chats connected from now on start with. */
export const setTelegramFileFormat = (fileFormat: TelegramFileFormat) =>
  api.put<{ fileFormat: TelegramFileFormat }>('/telegram/account/format', { fileFormat })
export const unlinkTelegramAccount = () => api.delete('/telegram/account')
