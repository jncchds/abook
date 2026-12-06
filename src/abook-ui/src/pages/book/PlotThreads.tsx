import { useState } from 'react'
import { useBookContext } from '../../contexts/BookContext'
import {
  createPlotThread, updatePlotThread, archivePlotThread, unarchivePlotThread,
  getPlotThreadHistory, restorePlotThreadVersion,
  getPlotThreadsHistory, getPlotThreadsSnapshot, restorePlotThreadsSnapshot,
} from '../../api'
import type { PlotThread, PlotThreadVersion, PlotThreadsSnapshotMeta } from '../../api'
import { parsePlotThreadsStream } from '../../utils/streamParsers'
import PhaseActionBar from '../../components/PhaseActionBar'
import ActionMenu from '../../components/ActionMenu'
import { enumLabel, formatDateTime, useT } from '../../i18n'

const TYPES = ['MainPlot', 'Subplot', 'CharacterArc', 'Mystery', 'Foreshadowing', 'WorldBuilding', 'ThematicThread']
const STATUSES = ['Active', 'Resolved', 'Dormant']

export default function PlotThreads() {
  const {
    book, plotThreads, setPlotThreads, plotThreadsStream,
  } = useBookContext()
  const lastMoved = (t: PlotThread) => book?.chapters?.find(c => c.id === t.lastAdvancedChapterId && !c.isArchived)
  const tr = useT()

  const [editingId, setEditingId] = useState<number | null>(null)
  const [addingThread, setAddingThread] = useState(false)
  const [form, setForm] = useState<Partial<PlotThread>>({})
  const [saving, setSaving] = useState(false)
  const [showArchived, setShowArchived] = useState(false)

  const [showHistory, setShowHistory] = useState(false)
  const [snapshots, setSnapshots] = useState<PlotThreadsSnapshotMeta[]>([])
  const [previewData, setPreviewData] = useState<{ id: number; threads: PlotThread[] } | null>(null)
  const [loadingHistory, setLoadingHistory] = useState(false)
  const [restoring, setRestoring] = useState(false)

  const [itemHistoryId, setItemHistoryId] = useState<number | null>(null)
  const [itemVersions, setItemVersions] = useState<PlotThreadVersion[]>([])
  const [loadingItemHistory, setLoadingItemHistory] = useState(false)
  const [restoringVersion, setRestoringVersion] = useState(false)

  if (!book) return null

  const bookId = book.id
  const activeThreads = plotThreads.filter(t => !t.isArchived)
  const archivedThreads = plotThreads.filter(t => t.isArchived)

  const handleOpenHistory = async () => {
    setLoadingHistory(true)
    try { const r = await getPlotThreadsHistory(bookId); setSnapshots(r.data) }
    finally { setLoadingHistory(false) }
    setShowHistory(true); setPreviewData(null)
  }

  const handlePreview = async (snapshotId: number) => {
    if (previewData?.id === snapshotId) { setPreviewData(null); return }
    const r = await getPlotThreadsSnapshot(bookId, snapshotId)
    try { setPreviewData({ id: snapshotId, threads: JSON.parse(r.data.dataJson) as PlotThread[] }) }
    catch { setPreviewData({ id: snapshotId, threads: [] }) }
  }

  const handleRestore = async (snapshotId: number) => {
    if (!confirm(tr('plotThreads.restoreSnapshotConfirm'))) return
    setRestoring(true)
    try { const r = await restorePlotThreadsSnapshot(bookId, snapshotId); setPlotThreads(r.data); setShowHistory(false) }
    finally { setRestoring(false) }
  }

  const handleOpenItemHistory = async (threadId: number) => {
    if (itemHistoryId === threadId) { setItemHistoryId(null); return }
    setLoadingItemHistory(true)
    try { const r = await getPlotThreadHistory(bookId, threadId); setItemVersions(r.data) }
    finally { setLoadingItemHistory(false) }
    setItemHistoryId(threadId)
  }

  const handleRestoreVersion = async (threadId: number, versionId: number) => {
    if (!confirm(tr('history.restoreThisVersion'))) return
    setRestoringVersion(true)
    try {
      const r = await restorePlotThreadVersion(bookId, threadId, versionId)
      setPlotThreads(prev => prev.map(t => t.id === threadId ? r.data : t))
      setItemHistoryId(null)
    } finally { setRestoringVersion(false) }
  }

  if (showHistory) {
    return (
      <div>
        <div className="history-panel-header">
          <h3>📜 {tr('plotThreads.history')}</h3>
          <button className="btn-sm btn-ghost" onClick={() => setShowHistory(false)}>✕ {tr('common.close')}</button>
        </div>
        {loadingHistory && <p className="empty">{tr('common.loading')}</p>}
        {!loadingHistory && snapshots.length === 0 && <p className="empty">{tr('history.noSnapshots')}</p>}
        <div className="history-list">
          {snapshots.map(s => (
            <div key={s.id} className={"history-item" + (previewData?.id === s.id ? ' history-item-active' : '')}>
              <div className="history-item-meta">
                <span className="history-source-badge">{s.source}</span>
                <span className="history-reason">{s.reason || tr('history.snapshot')}</span>
                <span className="history-date">{formatDateTime(s.createdAt)}</span>
              </div>
              <div className="history-item-actions">
                <button className="btn-sm btn-ghost" onClick={() => handlePreview(s.id)}>{previewData?.id === s.id ? tr('common.hide') : tr('history.preview')}</button>
                <button className="btn-sm" disabled={restoring} onClick={() => handleRestore(s.id)}>{tr('common.restore')}</button>
              </div>
              {previewData?.id === s.id && (
                <div className="history-preview">
                  {previewData.threads.map((t, i) => (
                    <div key={i} className="history-preview-card">
                      <strong>{t.name}</strong>
                      <span className={"thread-type-badge"}>{enumLabel(tr, 'plotThreadType', t.type)}</span>
                      {t.description && <p>{t.description}</p>}
                    </div>
                  ))}
                  {previewData.threads.length === 0 && <p className="empty">{tr('history.emptySnapshot')}</p>}
                </div>
              )}
            </div>
          ))}
        </div>
      </div>
    )
  }

  return (
    <div>
      <div className="page-header">
        <h2>{tr('bookNav.plotThreads')} ({activeThreads.length}{archivedThreads.length > 0 ? ' + ' + tr('clarifications.archivedCount', { count: archivedThreads.length }) : ''})</h2>
        <div className="page-header-actions">
          <button className="btn-sm" onClick={() => { setForm({}); setAddingThread(true); setEditingId(null) }}>+ {tr('common.add')}</button>
          <PhaseActionBar phase="plotthreads" onClear={() => setPlotThreads([])} onHistory={handleOpenHistory} />
        </div>
      </div>

      {addingThread && (
        <div className="card" style={{ maxWidth: 560, marginBottom: '1rem' }}>
          <h3>{tr('plotThreads.add')}</h3>
          <label>{tr('characters.name')}<input autoFocus value={form.name ?? ''} onChange={e => setForm(f => ({ ...f, name: e.target.value }))} /></label>
          <label>{tr('plotThreads.type')}<select value={form.type ?? 'MainPlot'} onChange={e => setForm(f => ({ ...f, type: e.target.value }))}>{TYPES.map(v => <option key={v} value={v}>{enumLabel(tr, 'plotThreadType', v)}</option>)}</select></label>
          <label>{tr('plotThreads.description')}<textarea rows={3} value={form.description ?? ''} onChange={e => setForm(f => ({ ...f, description: e.target.value }))} /></label>
          <label title={tr('plotThreads.payoffHint')}>{tr('plotThreads.payoff')}<textarea rows={2} placeholder={tr('plotThreads.payoffHint')} value={form.payoff ?? ''} onChange={e => setForm(f => ({ ...f, payoff: e.target.value }))} /></label>
          <label>{tr('tokens.status')}<select value={form.status ?? 'Active'} onChange={e => setForm(f => ({ ...f, status: e.target.value }))}>{STATUSES.map(v => <option key={v} value={v}>{enumLabel(tr, 'plotThreadStatus', v)}</option>)}</select></label>
          <label>{tr('plotThreads.introducedIn')}<input type="number" value={form.introducedChapterNumber ?? ''} onChange={e => setForm(f => ({ ...f, introducedChapterNumber: e.target.value ? Number(e.target.value) : undefined }))} /></label>
          <div className="actions">
            <button disabled={saving} onClick={async () => {
              if (!form.name?.trim()) return
              setSaving(true)
              try {
                const r = await createPlotThread(bookId, form as PlotThread)
                setPlotThreads(prev => [...prev, r.data]); setAddingThread(false); setForm({})
              } finally { setSaving(false) }
            }}>{saving ? tr('common.saving') : tr('common.save')}</button>
            <button className="btn-ghost" onClick={() => { setAddingThread(false); setForm({}) }}>{tr('common.cancel')}</button>
          </div>
        </div>
      )}

      {plotThreadsStream && (() => {
        const preview = parsePlotThreadsStream(plotThreadsStream)
        return (
          <div className="book-list" style={{ marginBottom: '1rem' }}>
            {preview.map((t, i) => (
              <div key={i} className="book-list-card">
                <div className="book-list-card-left">
                  <h3>{t.name}</h3>
                  <div className="blc-meta">
                    {t.type && <span className="thread-type-badge">{enumLabel(tr, 'plotThreadType', t.type as string)}</span>}
                    {t.status && <span className={"thread-status-" + (t.status as string).toLowerCase()}>{enumLabel(tr, 'plotThreadStatus', t.status as string)}</span>}
                  </div>
                  {t.description && <p className="blc-premise">{t.description}</p>}
                </div>
              </div>
            ))}
          </div>
        )
      })()}

      {activeThreads.length === 0 && !addingThread && !plotThreadsStream && <p className="empty">{tr('plotThreads.empty')}</p>}

      {!plotThreadsStream && <div className="book-list">
        {activeThreads.map(t => (
          <div key={t.id} className="book-list-card">
            <div className="book-list-card-left">
              {editingId === t.id ? (
                <div className="char-edit-form">
                  <label>{tr('characters.name')}<input autoFocus value={form.name ?? t.name} onChange={e => setForm(f => ({ ...f, name: e.target.value }))} /></label>
                  <label>{tr('plotThreads.type')}<select value={form.type ?? t.type} onChange={e => setForm(f => ({ ...f, type: e.target.value }))}>{TYPES.map(v => <option key={v} value={v}>{enumLabel(tr, 'plotThreadType', v)}</option>)}</select></label>
                  <label>{tr('plotThreads.description')}<textarea rows={3} value={form.description ?? t.description ?? ''} onChange={e => setForm(f => ({ ...f, description: e.target.value }))} /></label>
                  <label title={tr('plotThreads.payoffHint')}>{tr('plotThreads.payoff')}<textarea rows={2} placeholder={tr('plotThreads.payoffHint')} value={form.payoff ?? t.payoff ?? ''} onChange={e => setForm(f => ({ ...f, payoff: e.target.value }))} /></label>
                  <label>{tr('tokens.status')}<select value={form.status ?? t.status} onChange={e => setForm(f => ({ ...f, status: e.target.value }))}>{STATUSES.map(v => <option key={v} value={v}>{enumLabel(tr, 'plotThreadStatus', v)}</option>)}</select></label>
                  <label>{tr('plotThreads.introducedIn')}<input type="number" value={form.introducedChapterNumber ?? t.introducedChapterNumber ?? ''} onChange={e => setForm(f => ({ ...f, introducedChapterNumber: e.target.value ? Number(e.target.value) : undefined }))} /></label>
                  <label>{tr('plotThreads.resolvedIn')}<input type="number" value={form.resolvedChapterNumber ?? t.resolvedChapterNumber ?? ''} onChange={e => setForm(f => ({ ...f, resolvedChapterNumber: e.target.value ? Number(e.target.value) : undefined }))} /></label>
                  <div className="actions">
                    <button disabled={saving} onClick={async () => {
                      setSaving(true)
                      try {
                        const r = await updatePlotThread(bookId, t.id, { ...t, ...form } as PlotThread)
                        setPlotThreads(prev => prev.map(p => p.id === t.id ? r.data : p))
                        setEditingId(null); setForm({})
                      } finally { setSaving(false) }
                    }}>{saving ? tr('common.saving') : tr('common.save')}</button>
                    <button className="btn-ghost" onClick={() => { setEditingId(null); setForm({}) }}>{tr('common.cancel')}</button>
                  </div>
                </div>
              ) : (
                <>
                  <h3>{t.name}</h3>
                  <div className="blc-meta">
                    <span className="thread-type-badge">{enumLabel(tr, 'plotThreadType', t.type)}</span>
                    <span className={"thread-status-" + t.status?.toLowerCase()}>{enumLabel(tr, 'plotThreadStatus', t.status)}</span>
                    {t.introducedChapterNumber != null && <span title={tr('plotThreads.introducedHint')}>§{t.introducedChapterNumber}{t.resolvedChapterNumber != null ? `–§${t.resolvedChapterNumber}` : ''}</span>}
                    {(() => { const c = lastMoved(t); return c && <span title={tr('plotThreads.lastAdvancedHint')}>↻ {tr('plotThreads.lastAdvanced', { n: c.number })}</span> })()}
                  </div>
                  {t.description && <p className="blc-premise">{t.description}</p>}
                  {t.payoff && <p className="blc-premise"><strong>→ {tr('plotThreads.payoff')}:</strong> {t.payoff}</p>}
                  {itemHistoryId === t.id && (
                    <div className="item-history-panel">
                      <div className="history-panel-header" style={{ marginTop: '0.75rem' }}>
                        <strong>📜 {tr('chapterMenu.versionHistory')}</strong>
                        <button className="btn-sm btn-ghost" onClick={() => setItemHistoryId(null)}>✕</button>
                      </div>
                      {loadingItemHistory && <p className="empty">{tr('common.loading')}</p>}
                      {!loadingItemHistory && itemVersions.length === 0 && <p className="empty">{tr('history.noVersions')}</p>}
                      <div className="history-list">
                        {itemVersions.map(v => (
                          <div key={v.id} className="history-item">
                            <div className="history-item-meta">
                              <span className="history-source-badge">v{v.versionNumber}</span>
                              <span className="history-reason">{v.createdBy}</span>
                              <span className="history-date">{formatDateTime(v.createdAt)}</span>
                            </div>
                            <div className="history-preview-card" style={{ marginTop: '0.25rem' }}>
                              <strong>{v.name}</strong>
                              <span className="thread-type-badge">{enumLabel(tr, 'plotThreadType', v.type)}</span>
                              <span className={"thread-status-" + v.status?.toLowerCase()}>{enumLabel(tr, 'plotThreadStatus', v.status)}</span>
                              {v.description && <p>{v.description}</p>}
                            </div>
                            <div className="history-item-actions">
                              <button className="btn-sm" disabled={restoringVersion}
                                onClick={() => handleRestoreVersion(t.id, v.id)}>↩ {tr('common.restore')}</button>
                            </div>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </>
              )}
            </div>
            {editingId !== t.id && (
              <div className="book-list-card-right item-actions">
                <button className="btn-sm btn-ghost" title={tr('common.edit')} onClick={() => { setForm({}); setEditingId(t.id); setAddingThread(false) }}>✎ {tr('common.edit')}</button>
                <ActionMenu groups={[
                  [{ label: `📜 ${tr('chapterMenu.versionHistory')}`, onClick: () => handleOpenItemHistory(t.id) }],
                  [{ label: `🗄 ${tr('common.archive')}`, danger: true, title: tr('plotThreads.archiveHint'), onClick: async () => {
                    await archivePlotThread(bookId, t.id)
                    setPlotThreads(prev => prev.map(p => p.id === t.id ? { ...p, isArchived: true } : p))
                  } }],
                ]} />
              </div>
            )}
          </div>
        ))}
      </div>}

      {archivedThreads.length > 0 && (
        <div style={{ marginTop: '1.5rem' }}>
          <button className="btn-sm btn-ghost" onClick={() => setShowArchived(v => !v)}>
            {showArchived ? `▲ ${tr('archive.hide')}` : `▼ ${tr('archive.show', { count: archivedThreads.length })}`}
          </button>
          {showArchived && (
            <div className="book-list" style={{ marginTop: '0.5rem', opacity: 0.6 }}>
              {archivedThreads.map(t => (
                <div key={t.id} className="book-list-card">
                  <div className="book-list-card-left">
                    <h3>{t.name} <span className="history-source-badge">{tr('archive.badge')}</span></h3>
                    <div className="blc-meta">
                      <span className="thread-type-badge">{enumLabel(tr, 'plotThreadType', t.type)}</span>
                      <span className={"thread-status-" + t.status?.toLowerCase()}>{enumLabel(tr, 'plotThreadStatus', t.status)}</span>
                    </div>
                    {t.description && <p className="blc-premise">{t.description}</p>}
                    {itemHistoryId === t.id && (
                      <div className="item-history-panel">
                        <div className="history-panel-header" style={{ marginTop: '0.75rem' }}>
                          <strong>📜 {tr('chapterMenu.versionHistory')}</strong>
                          <button className="btn-sm btn-ghost" onClick={() => setItemHistoryId(null)}>✕</button>
                        </div>
                        {loadingItemHistory && <p className="empty">{tr('common.loading')}</p>}
                        {!loadingItemHistory && itemVersions.length === 0 && <p className="empty">{tr('history.noVersions')}</p>}
                        <div className="history-list">
                          {itemVersions.map(v => (
                            <div key={v.id} className="history-item">
                              <div className="history-item-meta">
                                <span className="history-source-badge">v{v.versionNumber}</span>
                                <span className="history-reason">{v.createdBy}</span>
                                <span className="history-date">{formatDateTime(v.createdAt)}</span>
                              </div>
                              <div className="history-preview-card" style={{ marginTop: '0.25rem' }}>
                                <strong>{v.name}</strong>
                                <span className="thread-type-badge">{enumLabel(tr, 'plotThreadType', v.type)}</span>
                                <span className={"thread-status-" + v.status?.toLowerCase()}>{enumLabel(tr, 'plotThreadStatus', v.status)}</span>
                                {v.description && <p>{v.description}</p>}
                              </div>
                              <div className="history-item-actions">
                                <button className="btn-sm" disabled={restoringVersion}
                                  onClick={() => handleRestoreVersion(t.id, v.id)}>↩ {tr('common.restore')}</button>
                              </div>
                            </div>
                          ))}
                        </div>
                      </div>
                    )}
                  </div>
                  <div className="book-list-card-right item-actions">
                    <button className="btn-sm" title={tr('common.restore')} onClick={async () => {
                      const r = await unarchivePlotThread(bookId, t.id)
                      setPlotThreads(prev => prev.map(p => p.id === t.id ? r.data : p))
                    }}>♻ {tr('common.restore')}</button>
                    <ActionMenu groups={[[{ label: `📜 ${tr('chapterMenu.versionHistory')}`, onClick: () => handleOpenItemHistory(t.id) }]]} />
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
