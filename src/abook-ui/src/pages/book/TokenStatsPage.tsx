import { Fragment } from 'react'
import { useBookContext } from '../../contexts/BookContext'
import { enumLabel, formatNumber, useT } from '../../i18n'

export default function TokenStatsPage() {
  const { book, tokenStats, isRunning, clearTokenUsageForBook } = useBookContext()
  const t = useT()

  if (!book) return null

  // Cancellations are expected (user pressed Stop); anything else is a real error.
  const isCancelled = (reason?: string | null) => !!reason?.startsWith('Cancelled')

  const chapterLabel = (id: number | null) => {
    if (id === null) return '—'
    const ch = book.chapters?.find(c => c.id === id)
    return ch ? t('chapter.short', { n: ch.number }) : `#${id}`
  }

  return (
    <div>
      <div className="page-header">
        <h2>{t('bookNav.tokenStats')}</h2>
        {tokenStats.length > 0 && !isRunning && (
          <button className="btn-sm btn-archive" onClick={clearTokenUsageForBook}>{t('common.archive')}</button>
        )}
      </div>
      {tokenStats.length === 0 ? (
        <p className="empty">{t('tokens.empty')}</p>
      ) : (() => {
        const totalPrompt = tokenStats.reduce((a, s) => a + s.prompt, 0)
        const totalCompletion = tokenStats.reduce((a, s) => a + s.completion, 0)
        const totalAll = totalPrompt + totalCompletion

        // Group by endpoint+model for the summary rows
        const pairMap = new Map<string, { endpoint: string | null; model: string; prompt: number; completion: number }>()
        for (const s of tokenStats) {
          const model = s.modelName ?? t('tokens.others')
          const key = `${s.endpoint ?? ''}|||${model}`
          const existing = pairMap.get(key)
          if (existing) {
            existing.prompt += s.prompt
            existing.completion += s.completion
          } else {
            pairMap.set(key, { endpoint: s.endpoint ?? null, model, prompt: s.prompt, completion: s.completion })
          }
        }
        const pairs = [...pairMap.values()].sort((a, b) => (b.prompt + b.completion) - (a.prompt + a.completion))

        return (
          <div className="token-stats-list" style={{ maxHeight: 'none', overflowX: 'auto' }}>
            <table>
              <thead>
                <tr>
                  <th>{t('tokens.time')}</th>
                  <th>{t('tokens.agent')}</th>
                  <th>{t('tokens.chapter')}</th>
                  <th>{t('tokens.model')}</th>
                  <th>{t('tokens.endpoint')}</th>
                  <th>{t('tokens.status')}</th>
                  <th style={{ textAlign: 'right' }}>{t('tokens.prompt')}</th>
                  <th style={{ textAlign: 'right' }}>{t('tokens.completion')}</th>
                  <th style={{ textAlign: 'right' }}>{t('tokens.total')}</th>
                </tr>
              </thead>
              <tbody>
                {tokenStats.map(s => {
                  const cancelled = isCancelled(s.failureReason)
                  const reasonTitle = s.failureReason ?? t('tokens.partial')
                  return (
                    <Fragment key={s.id}>
                      <tr style={s.failed ? { color: 'var(--error)', opacity: 0.85 } : undefined}>
                        <td>{s.time}</td>
                        <td>{enumLabel(t, 'agentRole', s.role)}</td>
                        <td>{chapterLabel(s.chapterId)}</td>
                        <td>{s.modelName ?? '—'}</td>
                        <td style={{ fontFamily: 'monospace', fontSize: '0.8em' }}>{s.endpoint ?? '—'}</td>
                        <td title={s.failed ? reasonTitle : undefined}>
                          {s.failed ? (cancelled ? `⏹ ${t('tokens.cancelled')}` : `❌ ${t('tokens.failed')}`) : '—'}
                        </td>
                        <td style={{ textAlign: 'right' }}>{formatNumber(s.prompt)}</td>
                        <td style={{ textAlign: 'right' }} title={s.failed ? t('tokens.partialShort') : undefined}>
                          {s.failed ? '~' : ''}{formatNumber(s.completion)}
                        </td>
                        <td style={{ textAlign: 'right', fontWeight: 600 }}>
                          {s.failed ? '~' : ''}{formatNumber(s.prompt + s.completion)}
                        </td>
                      </tr>
                      {s.failed && s.failureReason && (
                        <tr style={{ color: 'var(--error)', opacity: 0.7 }}>
                          <td colSpan={9} title={s.failureReason} style={{
                            paddingLeft: '1.5em', fontSize: '0.85em',
                            whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis', maxWidth: 0,
                          }}>
                            ↳ {s.failureReason}
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  )
                })}
              </tbody>
              <tfoot>
                <tr style={{ borderTop: '2px solid var(--border)', fontWeight: 700 }}>
                  <td colSpan={6}>{t('tokens.totals', { count: tokenStats.length })}</td>
                  <td style={{ textAlign: 'right' }}>{formatNumber(totalPrompt)}</td>
                  <td style={{ textAlign: 'right' }}>{formatNumber(totalCompletion)}</td>
                  <td style={{ textAlign: 'right' }}>{formatNumber(totalAll)}</td>
                </tr>
                {pairs.map((p, i) => (
                  <tr key={i} style={{ opacity: 0.75, fontSize: '0.85em' }}>
                    <td colSpan={3} style={{ paddingLeft: '1.5em', color: 'var(--text-muted)' }}>
                      {p.model}
                    </td>
                    <td colSpan={3} style={{ fontFamily: 'monospace', fontSize: '0.9em', color: 'var(--text-muted)' }}>
                      {p.endpoint ?? '—'}
                    </td>
                    <td style={{ textAlign: 'right' }}>{formatNumber(p.prompt)}</td>
                    <td style={{ textAlign: 'right' }}>{formatNumber(p.completion)}</td>
                    <td style={{ textAlign: 'right', fontWeight: 600 }}>{formatNumber(p.prompt + p.completion)}</td>
                  </tr>
                ))}
              </tfoot>
            </table>
          </div>
        )
      })()}
    </div>
  )
}
