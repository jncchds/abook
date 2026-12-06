import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import ReactMarkdown from 'react-markdown'
import axios from 'axios'
import { useBookContext } from '../../contexts/BookContext'
import ChangeDiff from '../../components/ChangeDiff'
import { partialJsonString } from '../../utils/streamParsers'
import { readChatCache, removeChatCache, writeChatCache } from '../../utils/chatCache'
import { agentCaption } from '../../utils/agentCaption'
import { useAuth } from '../../hooks/useAuth'
import {
  getBookChat, sendBookChat, reviseBookChat, retryBookChat, acceptBookChatConflict, kickoffBookChat, applyProposals, rejectProposals, undoProposal,
  lockStoryBible,
  type BookChatMessage, type BookChatState, type ChatProposal, type ChatConflict, type BookChatConflict,
} from '../../api'
import { Rich, enumLabel, useT } from '../../i18n'

/** Long actions run the Writer or the Editor: there is no preview to diff, only what they were asked. */
const LONG_ACTIONS = new Set(['write_chapter', 'revise_chapter'])

/** Steps re-run a check, summary or breakdown: they change nothing themselves, can be run again, and have nothing to undo. */
const STEP_ACTIONS = new Set(['check_outline', 'check_chapter', 'summarize_chapter', 'break_down_section'])

/** Writing a section only queues its chapters' writes (each undone on its own card); it previews the chapters it writes. */
const SECTION_WRITE = 'write_section'

/** Marks a load error, so a later successful load clears it (and only it). */
const LOAD_ERROR = '\u2063'

function errorText(err: unknown) {
  return axios.isAxiosError(err) ? (err.response?.data?.message ?? err.message) : String(err)
}

/** The 409 of an apply/undo whose target changed meanwhile; null for any other failure. */
function staleConflict(err: unknown): BookChatConflict | null {
  if (!axios.isAxiosError(err) || err.response?.status !== 409) return null
  const data = err.response.data as BookChatConflict
  return data?.result === 'Stale' ? data : null
}

function targetLink(bookId: number, target?: string | null): string | null {
  if (!target) return null
  const [kind, key] = target.includes(':') ? [target.slice(0, target.indexOf(':')), target.slice(target.indexOf(':') + 1)] : [target, '']
  switch (kind) {
    case 'premise': return `/books/${bookId}/overview`
    case 'bible': return `/books/${bookId}/story-bible`
    case 'character': return `/books/${bookId}/characters`
    case 'thread': return `/books/${bookId}/plot-threads`
    case 'chapter': case 'prose': return `/books/${bookId}/chapters/${key}`
    case 'section': return `/books/${bookId}/chapters`
    case 'note': return `/books/${bookId}/clarifications`
    case 'setting': return `/books/${bookId}/settings`
    default: return null
  }
}

function payloadInstructions(p: ChatProposal): string | null {
  try { return (JSON.parse(p.payloadJson) as { instructions?: string | null }).instructions ?? null } catch { return null }
}

function ProposalCard({ p, bookId, busy, locked, onApply, onReject, onUndo, selected, onToggle }: {
  p: ChatProposal; bookId: number; busy: boolean; locked: boolean
  onApply: (ids: number[]) => void; onReject: (ids: number[]) => void; onUndo: (id: number) => void
  /** Set when the card can be ticked for "Apply selected". */
  selected?: boolean; onToggle?: () => void
}) {
  const t = useT()
  const [open, setOpen] = useState(false)
  const instructions = LONG_ACTIONS.has(p.type) || p.type === SECTION_WRITE ? payloadInstructions(p) : null
  const hasDiff = !LONG_ACTIONS.has(p.type) && (p.previewBefore !== '' || p.previewAfter !== '')
  const link = p.status === 'Applied' ? targetLink(bookId, p.target) : null
  const actionable = p.status === 'Pending' || p.status === 'Failed'
  const step = STEP_ACTIONS.has(p.type)
  const status = step && (p.status === 'Applying' || p.status === 'Applied')
    ? t(p.status === 'Applying' ? 'chat.stepRunning' : 'chat.stepDone')
    : enumLabel(t, 'proposalStatus', p.status)
  return (
    <div className={`proposal-card proposal-${p.status.toLowerCase()}${selected ? ' proposal-selected' : ''}`}>
      <div className="proposal-head">
        {onToggle && actionable ? (
          <label className="proposal-pick">
            <input type="checkbox" checked={!!selected} disabled={busy} onChange={onToggle} />
            <span className="proposal-type">{enumLabel(t, 'proposalType', p.type)}</span>
          </label>
        ) : <span className="proposal-type">{enumLabel(t, 'proposalType', p.type)}</span>}
        <span className="proposal-status">{p.status === 'Applying' ? <><span className="spinner" /> {status}</> : status}</span>
      </div>
      <div className="proposal-label">{p.label}</div>
      {instructions && <div className="proposal-instructions">{instructions}</div>}
      {(p.type === 'write_chapter' || p.type === SECTION_WRITE) && !locked && actionable && (
        <div className="proposal-hint">{t('chat.locksHint')}</div>
      )}
      {hasDiff && (
        <button type="button" className="btn-link proposal-toggle" onClick={() => setOpen(v => !v)}>
          {open ? t('chat.hideChanges') : t('chat.showChanges')}
        </button>
      )}
      {open && hasDiff && <ChangeDiff before={p.previewBefore} after={p.previewAfter} />}
      {p.resultNote && <div className="proposal-note">{p.resultNote}</div>}
      <div className="proposal-actions">
        {actionable && <button className="btn-sm" disabled={busy} onClick={() => onApply([p.id])}>{step ? `▶ ${t('chat.run')}` : t('common.apply')}</button>}
        {actionable && <button className="btn-sm btn-ghost" disabled={busy} onClick={() => onReject([p.id])}>{step ? t('common.dismiss') : t('chat.reject')}</button>}
        {p.status === 'Queued' && <button className="btn-sm btn-ghost" disabled={busy} onClick={() => onApply([p.id])}>▶ {t('chat.startNow')}</button>}
        {p.status === 'Queued' && <button className="btn-sm btn-ghost" disabled={busy} onClick={() => onReject([p.id])}>{t('common.cancel')}</button>}
        {p.status === 'Applied' && (step
          ? <button className="btn-sm btn-ghost" disabled={busy} onClick={() => onApply([p.id])}>↻ {t('chat.runAgain')}</button>
          : p.type !== SECTION_WRITE && <button className="btn-sm btn-ghost" disabled={busy} onClick={() => onUndo(p.id)}>↩ {t('common.undo')}</button>)}
        {link && <Link className="proposal-open" to={link}>{t('common.open')} ↗</Link>}
      </div>
    </div>
  )
}

/** "Anything else?": the reply's suggestions and the note go back to the LLM, which answers with a corrected list. */
function ReviseBox({ busy, onRevise }: { busy: boolean; onRevise: (note: string) => Promise<boolean> }) {
  const t = useT()
  const [note, setNote] = useState('')
  const submit = async () => {
    if (busy) return
    if (await onRevise(note.trim())) setNote('')
  }
  return (
    <form className="proposal-revise" onSubmit={e => { e.preventDefault(); void submit() }}>
      <textarea rows={2} value={note} disabled={busy} placeholder={t('chat.revisePlaceholder')}
        onChange={e => setNote(e.target.value)}
        onKeyDown={e => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { e.preventDefault(); void submit() } }} />
      <button type="submit" className="btn-sm btn-ghost" disabled={busy}>↻ {t('chat.revise')}</button>
    </form>
  )
}

function Proposals({ message, onRevise, ...rest }: {
  message: BookChatMessage; bookId: number; busy: boolean; locked: boolean
  onApply: (ids: number[]) => void; onReject: (ids: number[]) => void; onUndo: (id: number) => void
  onRevise: (messageId: number, note: string) => Promise<boolean>
}) {
  const t = useT()
  const proposals = message.proposals
  const revisable = proposals.some(p => p.status === 'Pending' || p.status === 'Failed' || p.status === 'Queued')
  const pending = proposals.filter(p => p.status === 'Pending' || p.status === 'Failed')
  const plain = pending.filter(p => !p.optionGroup)
  const groups = [...new Set(proposals.map(p => p.optionGroup).filter((g): g is string => !!g))].sort()
  // Ticks are kept only while their card is still open; alternatives (options) are chosen as a whole instead.
  const [ticked, setTicked] = useState<Set<number>>(new Set())
  const selected = plain.filter(p => ticked.has(p.id)).map(p => p.id)
  const pickable = plain.length > 1
  const toggle = (id: number) => setTicked(prev => {
    const next = new Set(prev)
    if (!next.delete(id)) next.add(id)
    return next
  })
  const render = (list: ChatProposal[]) => list.map(p => (
    <ProposalCard key={p.id} p={p} {...rest}
      {...(pickable && !p.optionGroup ? { selected: ticked.has(p.id), onToggle: () => toggle(p.id) } : {})} />
  ))
  const applyIds = (ids: number[]) => { setTicked(new Set()); rest.onApply(ids) }
  const rejectIds = (ids: number[]) => { setTicked(new Set()); rest.onReject(ids) }
  return (
    <div className="proposals">
      {render(proposals.filter(p => !p.optionGroup))}
      {groups.map(g => {
        const inGroup = proposals.filter(p => p.optionGroup === g)
        const open = inGroup.filter(p => p.status === 'Pending' || p.status === 'Failed')
        return (
          <div key={g} className="proposal-option">
            <div className="proposal-option-head">
              <span>{t('chat.option', { g })}</span>
              {open.length > 0 && (
                <button className="btn-sm" disabled={rest.busy} onClick={() => rest.onApply(open.map(p => p.id))}>{t('chat.chooseOption', { g })}</button>
              )}
            </div>
            {render(inGroup)}
          </div>
        )
      })}
      {pickable && (
        <div className="proposal-bulk">
          {selected.length > 0 ? (
            <>
              <button className="btn-sm" disabled={rest.busy} onClick={() => applyIds(selected)}>{t('chat.applySelected', { count: selected.length })}</button>
              <button className="btn-sm btn-ghost" disabled={rest.busy} onClick={() => rejectIds(selected)}>{t('chat.rejectSelected')}</button>
              <button className="btn-sm btn-ghost" disabled={rest.busy} onClick={() => setTicked(new Set())}>{t('library.clear')}</button>
            </>
          ) : (
            <>
              <button className="btn-sm" disabled={rest.busy} onClick={() => applyIds(plain.map(p => p.id))}>{t('chat.applyAll', { count: plain.length })}</button>
              <button className="btn-sm btn-ghost" disabled={rest.busy} onClick={() => rejectIds(pending.map(p => p.id))}>{t('chat.rejectAll')}</button>
              <span className="proposal-bulk-hint">{t('chat.tickHint')}</span>
            </>
          )}
        </div>
      )}
      {revisable && <ReviseBox busy={rest.busy} onRevise={note => onRevise(message.id, note)} />}
    </div>
  )
}

/** Runs of messages that are all visible or all hidden by a rewind, in order. */
function segmentByHidden(messages: BookChatMessage[]): { hidden: boolean; items: BookChatMessage[] }[] {
  const segments: { hidden: boolean; items: BookChatMessage[] }[] = []
  for (const m of messages) {
    const hidden = !!m.hiddenAt
    const last = segments[segments.length - 1]
    if (last && last.hidden === hidden) last.items.push(m)
    else segments.push({ hidden, items: [m] })
  }
  return segments
}

function Conflicts({ json, onIntended, disabled }: { json: string; onIntended?: (index: number) => void; disabled?: boolean }) {
  const t = useT()
  const conflicts = useMemo(() => { try { return JSON.parse(json) as ChatConflict[] } catch { return [] } }, [json])
  if (conflicts.length === 0) return null
  return (
    <div className="chat-conflicts" role="note">
      <div className="chat-conflicts-title">⚠ {t('chat.conflicts')}</div>
      <ul>
        {conflicts.map((c, i) => (
          <li key={i}>
            {c.description}
            {(c.canon || c.chapter) && <span className="chat-conflict-canon"> — {c.chapter ? `${t('chapter.short', { n: c.chapter })}: ` : ''}{c.canon}</span>}
            {c.acceptedNoteId != null
              ? <span className="chat-conflict-canon"> ✓ {t('chat.intendedDone')}</span>
              : onIntended && <> <button className="btn-link" disabled={disabled} title={t('chat.intendedHint')} onClick={() => onIntended(i)}>✓ {t('chat.intended')}</button></>}
          </li>
        ))}
      </ul>
    </div>
  )
}

/**
 * The chat an Interactive book is written in. The author says what they want; the LLM replies, flags conflicts
 * with the book and proposes changes as cards, which do nothing until applied. Laid out as a single column so it
 * works on a phone: messages scroll, the input stays at the bottom.
 */
export default function BookChat() {
  const { book, bookChatStream, bookChatVersion, hubConnected, isRunning, runStatus, handleStop, refreshBook } = useBookContext()
  const bookId = book?.id ?? 0
  const userId = useAuth().user?.id
  const t = useT()
  const [chat, setChat] = useState<BookChatState | null>(() => readChatCache(userId, bookId))
  const [older, setOlder] = useState<BookChatMessage[]>([])
  const [text, setText] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [sending, setSending] = useState(false)
  const scrollRef = useRef<HTMLDivElement>(null)
  const stickToBottom = useRef(true)

  // Show the chat as it was last seen right away; the server's copy replaces it when it loads.
  const [chatFor, setChatFor] = useState(`${userId}:${bookId}`)
  if (chatFor !== `${userId}:${bookId}`) {
    setChatFor(`${userId}:${bookId}`)
    setChat(readChatCache(userId, bookId))
    setOlder([])
  }

  const requestSeq = useRef(0)
  // A failed load is retried (5 s, 10 s, 20 s … up to a minute) until one succeeds; its error then goes away.
  const [loadFailures, setLoadFailures] = useState(0)
  const load = useCallback(async () => {
    if (!bookId) return
    const seq = ++requestSeq.current
    try {
      const r = await getBookChat(bookId)
      if (seq !== requestSeq.current) return
      setChat(r.data)
      writeChatCache(userId, bookId, r.data)
      setLoadFailures(0)
      setError(e => e?.startsWith(LOAD_ERROR) ? null : e)
    } catch (err) {
      if (seq !== requestSeq.current) return
      // Gone or not ours (any more): the cached copy must not stay on screen, and retrying is pointless.
      if (axios.isAxiosError(err) && (err.response?.status === 403 || err.response?.status === 404)) {
        removeChatCache(userId, bookId)
        setChat(null)
        setError(`${LOAD_ERROR}${t('chat.loadFailed', { message: errorText(err) })}`)
        return
      }
      setLoadFailures(n => n + 1)
      setError(`${LOAD_ERROR}${t('chat.loadFailedRetrying', { message: errorText(err) })}`)
    }
  }, [userId, bookId, t])

  // load awaits the server before it sets any state.
  // eslint-disable-next-line react-hooks/set-state-in-effect
  useEffect(() => { void load() }, [load, bookChatVersion])
  // A run that ends (Stop, failure) without a chat event still changes "busy".
  // eslint-disable-next-line react-hooks/set-state-in-effect
  useEffect(() => { void load() }, [load, isRunning])
  useEffect(() => {
    if (loadFailures === 0) return
    const timer = setTimeout(() => { void load() }, Math.min(60_000, 5000 * 2 ** (loadFailures - 1)))
    return () => clearTimeout(timer)
  }, [load, loadFailures])
  // Live events normally keep the chat current; this re-read is the safety net — every 15 s while the live
  // connection is down, every minute while it is up — and at once when the tab is shown again.
  useEffect(() => {
    const timer = setInterval(() => { if (document.visibilityState === 'visible') void load() }, hubConnected ? 60_000 : 15_000)
    const onVisible = () => { if (document.visibilityState === 'visible') void load() }
    document.addEventListener('visibilitychange', onVisible)
    return () => { clearInterval(timer); document.removeEventListener('visibilitychange', onVisible) }
  }, [load, hubConnected])
  // Back online or back to the tab (timers sleep with the device): retry a failed load at once.
  useEffect(() => {
    if (loadFailures === 0) return
    const retry = () => { if (document.visibilityState === 'visible') void load() }
    window.addEventListener('online', retry)
    document.addEventListener('visibilitychange', retry)
    return () => {
      window.removeEventListener('online', retry)
      document.removeEventListener('visibilitychange', retry)
    }
  }, [load, loadFailures])

  const loadOlder = async () => {
    const first = (older[0] ?? chat?.messages[0])?.id
    if (!first) return
    try {
      const r = await getBookChat(bookId, first)
      stickToBottom.current = false
      setOlder(prev => [...r.data.messages, ...prev])
      setChat(prev => prev ? { ...prev, hasMore: r.data.hasMore } : prev)
    } catch (err) { setError(errorText(err)) }
  }

  const messages = useMemo(() => {
    const latest = chat?.messages ?? []
    const ids = new Set(latest.map(m => m.id))
    return [...older.filter(m => !ids.has(m.id)), ...latest]
  }, [older, chat])

  const busy = isRunning || !!chat?.busy || sending
  const chatRunning = isRunning && (runStatus?.role === 'BookChat')
  // Every step of an apply run (write, check, summarize, illustrations, breakdown…), with its chapter.
  const runChapter = runStatus?.chapterId ? (book?.chapters ?? []).find(c => c.id === runStatus.chapterId)?.number ?? null : null
  const studioRunCaption = agentCaption(t, runStatus?.role, runStatus?.state, runChapter)
  const streamed = partialJsonString(bookChatStream, 'message')
  const locked = !!(chat?.storyBibleLockedAt ?? book?.storyBibleLockedAt)
  const lastId = messages.reduce((max, m) => Math.max(max, m.id), 0)
  const lastIdRef = useRef(lastId)
  useEffect(() => { lastIdRef.current = lastId }, [lastId])

  // The author's message is shown as soon as it is sent, until the server's copy is loaded.
  const [pendingAuthor, setPendingAuthor] = useState<{ text: string; afterId: number } | null>(null)
  // The streamed reply stays on screen after the stream ends (while the server reads the proposals and saves
  // the reply) and is replaced in place once the saved reply is loaded.
  const [heldReply, setHeldReply] = useState<{ text: string; afterId: number } | null>(null)

  useEffect(() => {
    if (chatRunning && streamed) setHeldReply(prev => ({ text: streamed, afterId: prev?.afterId ?? lastIdRef.current }))
  }, [chatRunning, streamed])

  const authorArrived = !!pendingAuthor && messages.some(m => m.role === 'Author' && m.id > pendingAuthor.afterId)
  // The reply (or a failure) arrived, or the run is over and the reloaded chat has nothing more to come.
  const replyArrived = !!heldReply && (
    messages.some(m => m.id > heldReply.afterId && (m.role !== 'Author' || m.status === 'Failed')) ||
    (!isRunning && !!chat && !chat.busy))
  if (authorArrived) setPendingAuthor(null)
  if (replyArrived) setHeldReply(null)
  const showPendingAuthor = !!pendingAuthor && !authorArrived
  const showHeldReply = !!heldReply && !replyArrived

  const replyText = chatRunning && streamed ? streamed : showHeldReply ? heldReply.text : ''
  // The message part is complete and the LLM is still writing the proposed changes.
  const draftingChanges = !!replyText && /"actions"\s*:/.test(bookChatStream)

  useLayoutEffect(() => {
    const el = scrollRef.current
    if (el && stickToBottom.current) el.scrollTop = el.scrollHeight
  }, [messages.length, replyText, chat?.busy, pendingAuthor])

  const onScroll = () => {
    const el = scrollRef.current
    if (el) stickToBottom.current = el.scrollHeight - el.scrollTop - el.clientHeight < 80
  }

  const run = async (action: () => Promise<unknown>) => {
    setError(null)
    try { await action(); stickToBottom.current = true; await load() }
    catch (err) { setError(errorText(err)) }
  }

  const send = async () => {
    const message = text.trim()
    if (!message || busy) return
    setSending(true)
    setError(null)
    setPendingAuthor({ text: message, afterId: lastId })
    setText('')
    stickToBottom.current = true
    try {
      await sendBookChat(bookId, message)
      await load()
    } catch (err) {
      setPendingAuthor(null)
      setText(prev => prev || message)
      setError(t('chat.sendFailed', { message: errorText(err) }))
    } finally {
      setSending(false)
    }
  }

  /** Sends a revision request; true when it was accepted (the box can be cleared). */
  const revise = async (messageId: number, note: string) => {
    if (busy) return false
    setSending(true)
    setError(null)
    setPendingAuthor({ text: `↻ ${note || t('chat.reviseDefault')}`, afterId: lastId })
    stickToBottom.current = true
    try {
      await reviseBookChat(bookId, messageId, note)
      await load()
      return true
    } catch (err) {
      setPendingAuthor(null)
      setError(t('chat.reviseFailed', { message: errorText(err) }))
      return false
    } finally {
      setSending(false)
    }
  }

  const apply = async (ids: number[]) => {
    setError(null)
    try {
      await applyProposals(bookId, ids)
    } catch (err) {
      const stale = staleConflict(err)
      if (!stale) { setError(t('chat.applyFailed', { message: errorText(err) })); return }
      const names = (stale.stale ?? []).map(s => `• ${s.label}`).join('\n')
      if (!confirm(`${stale.message}\n\n${names}\n\n${t('chat.applyAnyway')}`)) return
      try { await applyProposals(bookId, ids, true) } catch (e) { setError(t('chat.applyFailed', { message: errorText(e) })); return }
    }
    stickToBottom.current = true
    await load()
  }

  const undo = async (id: number) => {
    setError(null)
    try {
      await undoProposal(bookId, id)
    } catch (err) {
      const stale = staleConflict(err)
      if (!stale) { setError(t('chat.undoFailed', { message: errorText(err) })); return }
      if (!confirm(`${stale.message}\n\n${t('chat.undoAnyway')}`)) return
      try { await undoProposal(bookId, id, true) } catch (e) { setError(t('chat.undoFailed', { message: errorText(e) })); return }
    }
    await load()
  }

  const lock = async () => {
    if (!confirm(t('chat.lockConfirm'))) return
    await run(() => lockStoryBible(bookId))
    await refreshBook()
  }

  if (!book) return null
  if (book.mode !== 'Interactive') {
    return (
      <div className="studio-empty">
        <p>{t('chat.notInteractive')}</p>
        <p><Rich k="chat.switchMode" tags={{ link: <Link to={`/books/${bookId}/settings`} /> }} /></p>
      </div>
    )
  }

  const cardProps = { bookId, busy, locked, onRevise: revise, onApply: apply, onReject: (ids: number[]) => void run(() => rejectProposals(bookId, ids)), onUndo: undo }

  return (
    <div className="studio">
      <header className="studio-header">
        <div className="studio-title">
          <span className="studio-book">{book.title}</span>
          <span className={`studio-stage${locked ? ' locked' : ''}`}>{locked ? `🔒 ${t('chat.stageWriting')}` : `🌱 ${t('chat.stageFoundation')}`}</span>
          {!hubConnected && <span className="studio-offline" title={t('chat.reconnectingHint')}>⚠ {t('chat.reconnecting')}</span>}
        </div>
        {!locked && (
          <button className="btn-sm" disabled={busy} onClick={() => void lock()} title={t('chat.lockHint')}>
            {t('chat.lock')}
          </button>
        )}
      </header>

      <div className="studio-messages" ref={scrollRef} onScroll={onScroll}>
        {chat?.hasMore && <button className="btn-sm btn-ghost studio-older" onClick={() => void loadOlder()}>{t('chat.loadOlder')}</button>}
        {chat && !chat.hasMore && messages.every(m => m.role === 'Event') && !busy && !showPendingAuthor && (
          <div className="studio-empty">
            <p><Rich k="chat.beforeStart" tags={{ premise: <Link to={`/books/${bookId}/overview`} />, settings: <Link to={`/books/${bookId}/settings`} /> }} /></p>
            <p>{t('chat.startHint')}</p>
            <button onClick={() => void run(() => kickoffBookChat(bookId))}>{t('chat.start')}</button>
          </div>
        )}
        {segmentByHidden(messages).map(seg => seg.hidden ? (
          // Rewound: kept for the record, read-only, never sent to the LLM again.
          <details key={`rewound-${seg.items[0].id}`} className="chat-rewound">
            <summary>⏪ {t('chat.rewound', { count: seg.items.length })}</summary>
            {seg.items.map(m => (
              <div key={m.id} className={m.role === 'Author' ? 'chat-msg from-author' : m.role === 'Event' ? 'chat-event' : 'chat-msg from-llm'}>
                {m.origin && <div className="message-origin">✈️ {m.origin}</div>}
                <ReactMarkdown>{m.content}</ReactMarkdown>
                {m.proposals.length > 0 && <p className="hint">{t('chat.rewoundSuggestions', { count: m.proposals.length })}</p>}
              </div>
            ))}
          </details>
        ) : seg.items.map(m => m.role === 'Event' ? (
          <div key={m.id} className="chat-event"><ReactMarkdown>{m.content}</ReactMarkdown></div>
        ) : m.role === 'Author' ? (
          <div key={m.id} className="chat-msg from-author">
            {m.origin && <div className="message-origin">✈️ {m.origin}</div>}
            {m.revisesMessageId && <div className="message-origin">↻ {t('chat.revisesAbove')}</div>}
            <p>{m.content}</p>
            {m.status === 'Failed' && (
              <div className="chat-msg-failed">
                {t('chat.noReply')} <button className="btn-link" disabled={busy} onClick={() => void run(() => retryBookChat(bookId, m.id))}>{t('common.retry')}</button>
              </div>
            )}
          </div>
        ) : (
          <div key={m.id} className="chat-msg from-llm">
            <ReactMarkdown>{m.content}</ReactMarkdown>
            <Conflicts json={m.conflictsJson} disabled={busy}
              onIntended={i => void run(() => acceptBookChatConflict(bookId, m.id, i))} />
            {m.proposals.length > 0 && <Proposals message={m} {...cardProps} />}
          </div>
        )))}
        {showPendingAuthor && (
          <div className="chat-msg from-author">
            <p>{pendingAuthor.text}</p>
          </div>
        )}
        {(chatRunning || showHeldReply || showPendingAuthor) && (
          <div className="chat-msg from-llm">
            {replyText
              ? <>
                  <ReactMarkdown>{replyText}</ReactMarkdown>
                  {draftingChanges && <p className="chat-typing"><span className="spinner" /> {t('chat.preparing')}</p>}
                </>
              : <p className="chat-typing"><span className="spinner" /> {t('chat.working')}</p>}
          </div>
        )}
        {isRunning && !chatRunning && (
          <p className="chat-typing studio-running"><span className="spinner" /> {studioRunCaption}</p>
        )}
      </div>

      <form className="studio-input" onSubmit={e => { e.preventDefault(); void send() }}>
        {error && <p className="error-msg" role="alert">{error}</p>}
        <div className="studio-input-row">
          <textarea
            rows={2}
            value={text}
            onChange={e => setText(e.target.value)}
            onKeyDown={e => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { e.preventDefault(); void send() } }}
            placeholder={locked ? t('chat.placeholderWriting') : t('chat.placeholderFoundation')}
            aria-label={t('chat.inputLabel')}
          />
          {isRunning
            ? <button type="button" className="btn-stop" onClick={() => void handleStop()}>{t('common.stop')}</button>
            : <button type="submit" disabled={busy || !text.trim()}>{t('chat.send')}</button>}
        </div>
      </form>
    </div>
  )
}
