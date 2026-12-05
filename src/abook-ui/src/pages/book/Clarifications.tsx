import { useState } from 'react'
import { useBookContext } from '../../contexts/BookContext'
import {
  createClarification, updateClarification, archiveClarification, unarchiveClarification,
  getClarificationHistory, restoreClarificationVersion,
} from '../../api'
import { CLARIFICATION_KINDS } from '../../api'
import type { Clarification, ClarificationKind, ClarificationVersion } from '../../api'
import PhaseActionBar from '../../components/PhaseActionBar'
import ActionMenu from '../../components/ActionMenu'
import { formatDateTime, useT } from '../../i18n'

type Draft = { question: string; answer: string; kind: ClarificationKind; fromChapterId: number | null; toChapterId: number | null }
const emptyDraft: Draft = { question: '', answer: '', kind: 'Memo', fromChapterId: null, toChapterId: null }

export default function Clarifications() {
  const { book, clarifications, setClarifications, refreshClarifications, refreshBook, runStatus } = useBookContext()
  const t = useT()

  const [editingId, setEditingId] = useState<number | 'new' | null>(null)
  const [draft, setDraft] = useState<Draft>(emptyDraft)
  const [answers, setAnswers] = useState<Record<number, string>>({})
  const [busyId, setBusyId] = useState<number | 'new' | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [showArchived, setShowArchived] = useState(false)
  const [historyId, setHistoryId] = useState<number | null>(null)
  const [versions, setVersions] = useState<ClarificationVersion[]>([])
  const [loadingHistory, setLoadingHistory] = useState(false)

  if (!book) return null
  const bookId = book.id

  const open = clarifications.filter(c => c.isOpen)
  const answered = clarifications.filter(c => !c.isOpen && !c.isArchived)
  const archived = clarifications.filter(c => c.isArchived)
  const plannerWaiting = runStatus?.state === 'WaitingForInput' && runStatus.role === 'Planner'
  const chapters = (book.chapters ?? []).filter(c => !c.isArchived).sort((a, b) => a.number - b.number)

  /** "Rule · Ch. 3–5": the kind (when not a plain memo) and the range (when not the whole book). */
  const scopeBadges = (c: Clarification) => {
    const a = c.fromChapterNumber ?? '?', b = c.toChapterNumber ?? '?'
    const range = c.fromChapterId == null && c.toChapterId == null ? null
      : c.fromChapterId != null && c.fromChapterId === c.toChapterId ? t('clarifications.rangeOnly', { a })
      : c.fromChapterId != null && c.toChapterId != null ? t('clarifications.rangeBetween', { a, b })
      : c.fromChapterId != null ? t('clarifications.rangeFrom', { a }) : t('clarifications.rangeUpTo', { b })
    if (c.kind === 'Memo' && !range) return null
    return (
      <span style={{ display: 'inline-flex', gap: '0.35rem', marginLeft: '0.5rem', verticalAlign: 'middle' }}>
        {c.kind !== 'Memo' && <span className="history-source-badge" title={t(`clarifications.kindHints.${c.kind}`)}>{t(`clarifications.kinds.${c.kind}`)}</span>}
        {range && <span className="history-source-badge" title={t('clarifications.rangeHint')}>{range}</span>}
      </span>
    )
  }

  const replace = (c: Clarification) => setClarifications(prev => prev.map(x => x.id === c.id ? c : x))

  // Closing the last open question completes the round on the server (and resumes a waiting run).
  const run = async (id: number | 'new', action: () => Promise<void>, closesOpen: boolean) => {
    setBusyId(id); setError(null)
    try {
      await action()
      if (closesOpen && open.length === 1) refreshBook().catch(() => {})
    } catch {
      setError(t('clarifications.saveFailed'))
      refreshClarifications()
    } finally { setBusyId(null) }
  }

  const submitAnswer = (c: Clarification) => {
    const answer = (answers[c.id] ?? '').trim()
    if (!answer) return
    return run(c.id, async () => {
      replace((await updateClarification(bookId, c.id, { question: c.question, answer })).data)
      setAnswers(prev => {
        const next = { ...prev }
        delete next[c.id]
        return next
      })
    }, true)
  }

  const setArchived = (c: Clarification, value: boolean) =>
    run(c.id, async () => {
      replace((value ? await archiveClarification(bookId, c.id) : await unarchiveClarification(bookId, c.id)).data)
    }, value && c.isOpen)

  const startEdit = (c: Clarification | null) => {
    setEditingId(c ? c.id : 'new')
    setDraft(c
      ? { question: c.question, answer: c.answer, kind: c.kind ?? 'Memo', fromChapterId: c.fromChapterId ?? null, toChapterId: c.toChapterId ?? null }
      : emptyDraft)
  }

  const saveEdit = () => {
    if (!draft.question.trim() || !draft.answer.trim() || editingId === null) return
    const id = editingId
    const data = {
      question: draft.question, answer: draft.answer, kind: draft.kind,
      range: { fromChapterId: draft.fromChapterId, toChapterId: draft.toChapterId },
    }
    return run(id, async () => {
      if (id === 'new') {
        const r = await createClarification(bookId, data)
        setClarifications(prev => [...prev, r.data])
      } else {
        replace((await updateClarification(bookId, id, data)).data)
      }
      setEditingId(null)
    }, false)
  }

  const toggleHistory = async (id: number) => {
    if (historyId === id) { setHistoryId(null); return }
    setHistoryId(id); setVersions([]); setLoadingHistory(true)
    try { setVersions((await getClarificationHistory(bookId, id)).data) }
    catch { setError(t('history.loadFailed')) }
    finally { setLoadingHistory(false) }
  }

  const restoreVersion = (c: Clarification, v: ClarificationVersion) => {
    if (!confirm(t('history.restoreVersionConfirm', { n: v.versionNumber }))) return
    return run(c.id, async () => {
      replace((await restoreClarificationVersion(bookId, c.id, v.id)).data)
      setHistoryId(null)
    }, false)
  }

  const history = (c: Clarification) => historyId === c.id && (
    <div className="item-history-panel">
      <div className="history-panel-header" style={{ marginTop: '0.75rem' }}>
        <strong>📜 {t('chapterMenu.versionHistory')}</strong>
        <button className="btn-sm btn-ghost" onClick={() => setHistoryId(null)}>✕</button>
      </div>
      {loadingHistory && <p className="empty">{t('common.loading')}</p>}
      {!loadingHistory && versions.length === 0 && <p className="empty">{t('history.noVersions')}</p>}
      <div className="history-list">
        {versions.map((v, i) => (
          <div key={v.id} className="history-item">
            <div className="history-item-meta">
              <span className="history-source-badge">v{v.versionNumber}</span>
              <span className="history-reason">{v.createdBy}</span>
              <span className="history-date">{formatDateTime(v.createdAt)}</span>
            </div>
            <div className="history-preview-card" style={{ marginTop: '0.25rem' }}>
              <strong>{v.question}</strong>
              {v.answer ? <p style={{ whiteSpace: 'pre-wrap' }}>{v.answer}</p> : <p className="empty">{t('clarifications.noAnswer')}</p>}
            </div>
            {(i > 0 || c.isArchived) && (
              <div className="history-item-actions">
                <button className="btn-sm" disabled={busyId !== null} onClick={() => restoreVersion(c, v)}>↩ {t('common.restore')}</button>
              </div>
            )}
          </div>
        ))}
      </div>
    </div>
  )

  const editor = (
    <div className="char-edit-form">
      <label>{t('clarifications.question')}<textarea autoFocus rows={2} value={draft.question} onChange={e => setDraft(d => ({ ...d, question: e.target.value }))} /></label>
      <label>{t('clarifications.answer')}<textarea rows={3} value={draft.answer} onChange={e => setDraft(d => ({ ...d, answer: e.target.value }))} /></label>
      <label>{t('clarifications.kind')}
        <select value={draft.kind} onChange={e => setDraft(d => ({ ...d, kind: e.target.value as ClarificationKind }))}>
          {CLARIFICATION_KINDS.map(k => <option key={k} value={k}>{t(`clarifications.kinds.${k}`)}</option>)}
        </select>
        <small className="empty">{t(`clarifications.kindHints.${draft.kind}`)}</small>
      </label>
      <div style={{ display: 'flex', gap: '0.75rem', flexWrap: 'wrap' }}>
        <label style={{ flex: '1 1 12rem' }}>{t('clarifications.fromChapter')}
          <select value={draft.fromChapterId ?? ''} onChange={e => setDraft(d => ({ ...d, fromChapterId: e.target.value ? Number(e.target.value) : null }))}>
            <option value="">— {t('clarifications.bookStart')}</option>
            {chapters.map(c => <option key={c.id} value={c.id}>{c.number}. {c.title}</option>)}
          </select>
        </label>
        <label style={{ flex: '1 1 12rem' }}>{t('clarifications.toChapter')}
          <select value={draft.toChapterId ?? ''} onChange={e => setDraft(d => ({ ...d, toChapterId: e.target.value ? Number(e.target.value) : null }))}>
            <option value="">— {t('clarifications.bookEnd')}</option>
            {chapters.map(c => <option key={c.id} value={c.id}>{c.number}. {c.title}</option>)}
          </select>
        </label>
      </div>
      <small className="empty">{t('clarifications.rangeHint')}</small>
      <div className="actions">
        <button disabled={busyId !== null || !draft.question.trim() || !draft.answer.trim()} onClick={saveEdit}>
          {busyId === editingId ? t('common.saving') : t('common.save')}
        </button>
        <button className="btn-ghost" onClick={() => setEditingId(null)}>{t('common.cancel')}</button>
      </div>
    </div>
  )

  return (
    <div>
      <div className="page-header">
        <h2>{t('bookNav.clarifications')} ({answered.length}{open.length > 0 ? ` + ${t('clarifications.openCount', { count: open.length })}` : ''}{archived.length > 0 ? ` + ${t('clarifications.archivedCount', { count: archived.length })}` : ''})</h2>
        <div className="page-header-actions">
          <button className="btn-sm" onClick={() => startEdit(null)}>+ {t('common.add')}</button>
          <PhaseActionBar phase="clarifications" clearLabel={`🗄 ${t('clarifications.archiveAll')}`} onClear={() => { refreshClarifications() }} />
        </div>
      </div>
      <p className="empty" style={{ marginBottom: '1rem' }}>
        {t('clarifications.intro')}
      </p>
      {error && <p className="error-msg" role="alert">{error}</p>}

      {open.length > 0 && (
        <section style={{ marginBottom: '1.5rem' }}>
          <p className="question-label">
            {plannerWaiting
              ? t('clarifications.plannerWaiting', { count: open.length })
              : t('clarifications.stillOpen', { count: open.length })}
          </p>
          <div className="book-list">
            {open.map(c => (
              <div key={c.id} className="book-list-card">
                <div className="book-list-card-left" style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }}>
                  <p className="question-text">{c.question}</p>
                  <textarea
                    rows={3}
                    value={answers[c.id] ?? ''}
                    onChange={e => setAnswers(a => ({ ...a, [c.id]: e.target.value }))}
                    onKeyDown={e => { if (e.key === 'Enter' && e.ctrlKey) { e.preventDefault(); submitAnswer(c) } }}
                    placeholder={t('messages.answerPlaceholder')}
                  />
                  <div style={{ display: 'flex', gap: '0.5rem' }}>
                    <button disabled={busyId !== null || !(answers[c.id] ?? '').trim()} onClick={() => submitAnswer(c)}>
                      {busyId === c.id ? t('messages.sending') : open.length === 1 ? t('clarifications.submitLast') : t('clarifications.submit')}
                    </button>
                    <button className="btn-sm btn-ghost" disabled={busyId !== null} title={t('clarifications.skipHint')}
                      onClick={() => setArchived(c, true)}>{t('messages.skip')}</button>
                  </div>
                </div>
              </div>
            ))}
          </div>
        </section>
      )}

      {editingId === 'new' && <div className="card" style={{ maxWidth: 640, marginBottom: '1rem' }}>{editor}</div>}

      {answered.length === 0 && open.length === 0 && editingId !== 'new' && (
        <p className="empty">{t('clarifications.empty')}</p>
      )}

      <div className="book-list">
        {answered.map(c => (
          <div key={c.id} className="book-list-card">
            <div className="book-list-card-left">
              {editingId === c.id ? editor : (
                <>
                  <h3>{c.question}{scopeBadges(c)}</h3>
                  <p className="blc-premise" style={{ whiteSpace: 'pre-wrap' }}>{c.answer}</p>
                  {c.origin && <p className="message-origin">✈️ {c.origin}</p>}
                  {history(c)}
                </>
              )}
            </div>
            {editingId !== c.id && (
              <div className="book-list-card-right item-actions">
                <button className="btn-sm btn-ghost" title={t('common.edit')} onClick={() => startEdit(c)}>✎ {t('common.edit')}</button>
                <ActionMenu groups={[
                  [{ label: `📜 ${t('chapterMenu.versionHistory')}`, onClick: () => toggleHistory(c.id) }],
                  [{ label: `🗄 ${t('common.archive')}`, danger: true, disabled: busyId !== null, onClick: () => setArchived(c, true) }],
                ]} />
              </div>
            )}
          </div>
        ))}
      </div>

      {archived.length > 0 && (
        <div style={{ marginTop: '1.5rem' }}>
          <button className="btn-sm btn-ghost" onClick={() => setShowArchived(v => !v)}>
            {showArchived ? `▲ ${t('archive.hide')}` : `▼ ${t('archive.show', { count: archived.length })}`}
          </button>
          {showArchived && (
            <div className="book-list" style={{ marginTop: '0.5rem', opacity: 0.6 }}>
              {archived.map(c => (
                <div key={c.id} className="book-list-card">
                  <div className="book-list-card-left">
                    <h3>{c.question} <span className="history-source-badge">{t('archive.badge')}</span></h3>
                    {c.answer
                      ? <p className="blc-premise" style={{ whiteSpace: 'pre-wrap' }}>{c.answer}</p>
                      : <p className="empty">{t('clarifications.skipped')}</p>}
                    {c.origin && <p className="message-origin">✈️ {c.origin}</p>}
                    {history(c)}
                  </div>
                  <div className="book-list-card-right item-actions">
                    <button className="btn-sm" title={t('common.restore')} disabled={busyId !== null} onClick={() => setArchived(c, false)}>♻ {t('common.restore')}</button>
                    <ActionMenu groups={[[{ label: `📜 ${t('chapterMenu.versionHistory')}`, onClick: () => toggleHistory(c.id) }]]} />
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}
    </div>
  )
}
