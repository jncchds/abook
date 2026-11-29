import { useState } from 'react'
import { useBookContext } from '../../contexts/BookContext'
import { updateStoryBible, getStoryBibleHistory, restoreStoryBibleSnapshot } from '../../api'
import type { StoryBible, StoryBibleSnapshotMeta } from '../../api'
import { parseStoryBibleStream } from '../../utils/streamParsers'
import PhaseActionBar from '../../components/PhaseActionBar'
import { formatDateTime, useT } from '../../i18n'

export default function StoryBiblePage() {
  const {
    book, storyBible, setStoryBible, storyBibleStream,
  } = useBookContext()
  const t = useT()

  const [editingBible, setEditingBible] = useState(false)
  const [bibleForm, setBibleForm] = useState<Partial<StoryBible>>({})
  const [showHistory, setShowHistory] = useState(false)
  const [snapshots, setSnapshots] = useState<StoryBibleSnapshotMeta[]>([])
  const [previewSnapshot, setPreviewSnapshot] = useState<StoryBibleSnapshotMeta | null>(null)
  const [loadingHistory, setLoadingHistory] = useState(false)
  const [restoring, setRestoring] = useState(false)

  if (!book) return null

  const bookId = book.id
  // Interactive books lock the premise and Story Bible once writing starts; only Book Settings unlocks them.
  const locked = book.mode === 'Interactive' && !!book.storyBibleLockedAt

  const handleOpenHistory = async () => {
    setLoadingHistory(true)
    try {
      const r = await getStoryBibleHistory(bookId)
      setSnapshots(r.data)
    } finally {
      setLoadingHistory(false)
    }
    setShowHistory(true)
    setPreviewSnapshot(null)
  }

  const handleRestore = async (snapshotId: number) => {
    if (!confirm(t('bible.restoreConfirm'))) return
    setRestoring(true)
    try {
      const r = await restoreStoryBibleSnapshot(bookId, snapshotId)
      setStoryBible(r.data)
      setShowHistory(false)
    } finally {
      setRestoring(false)
    }
  }

  return (
    <div>
      {showHistory ? (
        <div className="history-panel">
          <div className="history-panel-header">
            <h3>📜 {t('bible.history')}</h3>
            <button className="btn-sm btn-ghost" onClick={() => setShowHistory(false)}>✕ {t('common.close')}</button>
          </div>
          {loadingHistory && <p className="empty">{t('common.loading')}</p>}
          {!loadingHistory && snapshots.length === 0 && <p className="empty">{t('history.noSnapshots')}</p>}
          <div className="history-list">
            {snapshots.map(s => (
              <div key={s.id} className={`history-item ${previewSnapshot?.id === s.id ? 'history-item-active' : ''}`}>
                <div className="history-item-meta">
                  <span className="history-reason">{s.reason || t('history.snapshot')}</span>
                  <span className="history-date">{formatDateTime(s.createdAt)}</span>
                </div>
                <div className="history-item-actions">
                  <button className="btn-sm btn-ghost" onClick={() => setPreviewSnapshot(previewSnapshot?.id === s.id ? null : s)}>
                    {previewSnapshot?.id === s.id ? t('common.hide') : t('history.preview')}
                  </button>
                  {!locked && <button className="btn-sm" disabled={restoring} onClick={() => handleRestore(s.id)}>{t('common.restore')}</button>}
                </div>
                {previewSnapshot?.id === s.id && (
                  <div className="history-preview">
                    {s.settingDescription && <p><strong>{t('bible.settingDescription')}:</strong> {s.settingDescription}</p>}
                    {s.timePeriod && <p><strong>{t('bible.timePeriod')}:</strong> {s.timePeriod}</p>}
                    {s.themes && <p><strong>{t('bible.themes')}:</strong> {s.themes}</p>}
                    {s.toneAndStyle && <p><strong>{t('bible.toneAndStyle')}:</strong> {s.toneAndStyle}</p>}
                    {s.worldRules && <p><strong>{t('bible.worldRules')}:</strong> {s.worldRules}</p>}
                    {s.notes && <p><strong>{t('bible.notes')}:</strong> {s.notes}</p>}
                  </div>
                )}
              </div>
            ))}
          </div>
        </div>
      ) : editingBible ? (
        <div className="bible-edit-form">
          <h3>{t('bookNav.storyBible')}</h3>
          {(['settingDescription', 'timePeriod', 'themes', 'toneAndStyle', 'worldRules', 'notes'] as const).map(field => (
            <label key={field}>
              {t(`bible.${field}`)}
              <textarea rows={3} value={(bibleForm[field] as string) ?? ''} onChange={e => setBibleForm(f => ({ ...f, [field]: e.target.value }))} />
            </label>
          ))}
          <div className="bible-edit-actions">
            <button onClick={async () => {
              const updated = { ...(storyBible ?? {}), ...bibleForm, bookId } as StoryBible
              const r = await updateStoryBible(bookId, updated)
              setStoryBible(r.data)
              setEditingBible(false)
            }}>{t('common.save')}</button>
            <button className="btn-ghost" onClick={() => setEditingBible(false)}>{t('common.cancel')}</button>
          </div>
        </div>
      ) : (
        <div className="bible-view">
          <div className="page-header">
            <h2>{t('bookNav.storyBible')}</h2>
            <div className="page-header-actions">
              {!locked && <button className="btn-edit-book" onClick={() => { setBibleForm(storyBible ?? {}); setEditingBible(true) }}>✎ {t('common.edit')}</button>}
              {/* The phase bar has its own History; Interactive books have no phase bar. */}
              {book.mode !== 'Interactive'
                ? <PhaseActionBar phase="storybible" onClear={() => setStoryBible(null)} onHistory={handleOpenHistory} />
                : locked && <button className="btn-sm btn-ghost" onClick={handleOpenHistory}>📜 {t('phase.history')}</button>}
            </div>
          </div>
          {locked && (
            <div className="locked-banner">
              🔒 {t('bible.locked')}
            </div>
          )}
          {(() => {
            const preview = storyBibleStream ? parseStoryBibleStream(storyBibleStream) : null
            const data: Partial<StoryBible> = storyBible ?? preview ?? {}
            return (
              <>
                {data.settingDescription && <p><strong>{t('bible.settingDescription')}:</strong> {data.settingDescription}</p>}
                {data.timePeriod && <p><strong>{t('bible.timePeriod')}:</strong> {data.timePeriod}</p>}
                {data.themes && <p><strong>{t('bible.themes')}:</strong> {data.themes}</p>}
                {data.toneAndStyle && <p><strong>{t('bible.toneAndStyle')}:</strong> {data.toneAndStyle}</p>}
                {data.worldRules && <><strong>{t('bible.worldRules')}:</strong><pre className="bible-pre">{data.worldRules}</pre></>}
                {data.notes && <><strong>{t('bible.notes')}:</strong><pre className="bible-pre">{data.notes}</pre></>}
                {!storyBibleStream && !data.settingDescription && !data.timePeriod && !data.themes && (
                  <p className="empty">{t('bible.empty')}</p>
                )}
              </>
            )
          })()}
        </div>
      )}
    </div>
  )
}
