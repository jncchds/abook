import { useCallback, useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import type { RewindPlan, RewindPoint } from '../../api'
import { getRewindPoints, previewRewind, rewindBook } from '../../api'
import { useBookContext } from '../../contexts/BookContext'
import { Rich, formatDateTime, useT } from '../../i18n'

const KIND_ICONS: Record<string, string> = {
  'chat-before': '✍️', 'chat-after': '🤖', 'chapter-version': '📄', 'run-before': '▶️', 'run-after': '⏹',
}

const CHANGE_KINDS = ['Restore', 'Archive', 'Recreate'] as const

function errorText(err: unknown, fallback: string): string {
  const data = (err as { response?: { data?: { message?: string } } })?.response?.data
  return data?.message ?? fallback
}

const when = (iso: string) => formatDateTime(iso, {
  day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', second: '2-digit',
})

/**
 * Rewind the whole book (and its chat) to an earlier moment: pick a moment, check the preview, confirm. Each part gets
 * the state it had then as a new version — the versions in between stay in its history — and later chat messages are
 * hidden for good. There is no fast-forward.
 */
export default function Rewind() {
  const { bookId } = useParams<{ bookId: string }>()
  const id = Number(bookId)
  const { isRunning } = useBookContext()
  const t = useT()

  const [points, setPoints] = useState<RewindPoint[]>([])
  const [earliest, setEarliest] = useState<string | null>(null)
  const [hasMore, setHasMore] = useState(false)
  const [plan, setPlan] = useState<RewindPlan | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState('')

  const load = useCallback((before?: string) => {
    getRewindPoints(id, before)
      .then(r => {
        setEarliest(r.data.earliest)
        setPoints(prev => before ? [...prev, ...r.data.points] : r.data.points)
        setHasMore(r.data.points.length >= 30)
      })
      .catch(err => setError(errorText(err, t('rewind.loadFailed'))))
  }, [id, t])

  useEffect(() => { load() }, [load])

  const preview = async (at: string) => {
    setError('')
    setDone('')
    try {
      setPlan((await previewRewind(id, at)).data)
    } catch (err) {
      setError(errorText(err, t('rewind.previewFailed')))
    }
  }

  const confirmRewind = async () => {
    if (!plan) return
    if (!confirm(t('rewind.confirm', { when: when(plan.at) }))) return
    setBusy(true)
    setError('')
    try {
      await rewindBook(id, plan.at, plan.fingerprint)
      setDone(t('rewind.rewinding', { when: when(plan.at) }))
      setPlan(null)
      setTimeout(() => load(), 3000)
    } catch (err) {
      setError(errorText(err, t('rewind.failed')))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="rewind-page">
      <div className="page-header">
        <h2>⏪ {t('bookNav.rewind')}</h2>
      </div>
      <p className="hint">
        <Rich k="rewind.intro" />
        {earliest && <> {t('rewind.historyStarts', { when: when(earliest) })}</>}
      </p>
      {error && <p className="error-msg" role="alert">{error}</p>}
      {done && <p className="saved-msg">{done}</p>}

      {plan && (
        <div className="card rewind-preview">
          <h3>{t('rewind.previewTitle', { when: when(plan.at) })}</h3>
          {plan.isEmpty ? (
            <p className="hint">{t('rewind.nothing')}</p>
          ) : (
            <>
              <ul className="rewind-changes">
                {plan.changes.map(c => (
                  <li key={`${c.entityType}-${c.entityId}`}>
                    <span className={`rewind-kind rewind-${c.kind.toLowerCase()}`}>{CHANGE_KINDS.find(k => k === c.kind) ? t(`rewind.kind.${c.kind as typeof CHANGE_KINDS[number]}`) : c.kind}</span> {c.label}
                    {c.fields.length > 0 && <span className="hint"> — {c.fields.join(', ')}</span>}
                  </li>
                ))}
                {plan.hiddenChatMessages > 0 && (
                  <li><span className="rewind-kind rewind-archive">{t('rewind.hidden')}</span> {t('rewind.hiddenMessages', { count: plan.hiddenChatMessages })}</li>
                )}
              </ul>
              {isRunning && <p className="hint">{t('rewind.running')}</p>}
            </>
          )}
          <div className="actions">
            {!plan.isEmpty && (
              <button type="button" className="delete-btn" disabled={busy || isRunning} onClick={() => void confirmRewind()}>
                ⏪ {t('bookNav.rewind')}
              </button>
            )}
            <button type="button" className="btn-secondary" onClick={() => setPlan(null)}>{t('common.cancel')}</button>
          </div>
        </div>
      )}

      {points.length === 0
        ? <p className="empty">{t('rewind.empty')}</p>
        : (
          <div className="book-list">
            {points.map(p => (
              <div key={`${p.at}-${p.kind}`} className="book-list-card rewind-point">
                <div className="book-list-card-left">
                  <span className="hint">{when(p.at)}</span>
                  <p className="blc-premise">{KIND_ICONS[p.kind] ?? '•'} {p.label}</p>
                </div>
                <div className="book-list-card-right">
                  <button type="button" className="btn-sm" onClick={() => void preview(p.at)}>{t('history.preview')}</button>
                </div>
              </div>
            ))}
          </div>
        )}
      {hasMore && points.length > 0 && (
        <button type="button" className="btn-sm btn-ghost" onClick={() => load(points[points.length - 1].at)}>{t('rewind.older')}</button>
      )}
    </div>
  )
}
