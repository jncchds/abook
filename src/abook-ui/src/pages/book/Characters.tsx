import { useState } from 'react'
import { useBookContext } from '../../contexts/BookContext'
import {
  createCharacter, updateCharacter, archiveCharacter, unarchiveCharacter,
  getCharacterHistory, restoreCharacterVersion,
  getCharactersHistory, getCharactersSnapshot, restoreCharactersSnapshot, getCharacters,
} from '../../api'
import type { CharacterCard, CharacterCardVersion, CharactersSnapshotMeta } from '../../api'
import { parseCharactersStream } from '../../utils/streamParsers'
import PhaseActionBar from '../../components/PhaseActionBar'
import ActionMenu from '../../components/ActionMenu'
import CharacterVisualPanel from '../../components/CharacterVisualPanel'
import { CharacterJourney } from '../../components/ChapterBrief'
import StoryChangesPanel from '../../components/StoryChangesPanel'
import { useStoryChanges } from '../../hooks/useStoryChanges'
import { enumLabel, formatDateTime, useT } from '../../i18n'

export default function Characters() {
  const {
    book, characters, setCharacters, charactersStream,
    isRunning, canEdit, illustrations, refreshIllustrations, handleRenderIllustrations, handlePlanIllustrations,
  } = useBookContext()
  const t = useT()
  const [storyChanges, setStoryChanges] = useStoryChanges(book?.id)

  const [editingCharId, setEditingCharId] = useState<number | null>(null)
  const [addingChar, setAddingChar] = useState(false)
  const [charForm, setCharForm] = useState<Partial<CharacterCard>>({})
  const [saving, setSaving] = useState(false)
  const [showArchived, setShowArchived] = useState(false)

  const [showHistory, setShowHistory] = useState(false)
  const [snapshots, setSnapshots] = useState<CharactersSnapshotMeta[]>([])
  const [previewData, setPreviewData] = useState<{ id: number; cards: CharacterCard[] } | null>(null)
  const [loadingHistory, setLoadingHistory] = useState(false)
  const [restoring, setRestoring] = useState(false)

  const [itemHistoryCardId, setItemHistoryCardId] = useState<number | null>(null)
  const [itemVersions, setItemVersions] = useState<CharacterCardVersion[]>([])
  const [loadingItemHistory, setLoadingItemHistory] = useState(false)
  const [restoringVersion, setRestoringVersion] = useState(false)

  if (!book) return null

  const bookId = book.id
  const activeChars = characters.filter(c => !c.isArchived)
  const archivedChars = characters.filter(c => c.isArchived)

  const handleOpenHistory = async () => {
    setLoadingHistory(true)
    try { const r = await getCharactersHistory(bookId); setSnapshots(r.data) }
    finally { setLoadingHistory(false) }
    setShowHistory(true); setPreviewData(null)
  }

  const handlePreview = async (snapshotId: number) => {
    if (previewData?.id === snapshotId) { setPreviewData(null); return }
    const r = await getCharactersSnapshot(bookId, snapshotId)
    try { setPreviewData({ id: snapshotId, cards: JSON.parse(r.data.dataJson) as CharacterCard[] }) }
    catch { setPreviewData({ id: snapshotId, cards: [] }) }
  }

  const handleRestore = async (snapshotId: number) => {
    if (!confirm(t('characters.restoreSnapshotConfirm'))) return
    setRestoring(true)
    try { const r = await restoreCharactersSnapshot(bookId, snapshotId); setCharacters(r.data); setShowHistory(false) }
    finally { setRestoring(false) }
  }

  const handleOpenItemHistory = async (cardId: number) => {
    if (itemHistoryCardId === cardId) { setItemHistoryCardId(null); return }
    setLoadingItemHistory(true)
    try { const r = await getCharacterHistory(bookId, cardId); setItemVersions(r.data) }
    finally { setLoadingItemHistory(false) }
    setItemHistoryCardId(cardId)
  }

  const handleRestoreVersion = async (cardId: number, versionId: number) => {
    if (!confirm(t('history.restoreThisVersion'))) return
    setRestoringVersion(true)
    try {
      const r = await restoreCharacterVersion(bookId, cardId, versionId)
      setCharacters(prev => prev.map(c => c.id === cardId ? r.data : c))
      setItemHistoryCardId(null)
    } finally { setRestoringVersion(false) }
  }

  if (showHistory) {
    return (
      <div>
        <div className="history-panel-header">
          <h3>📜 {t('characters.history')}</h3>
          <button className="btn-sm btn-ghost" onClick={() => setShowHistory(false)}>✕ {t('common.close')}</button>
        </div>
        {loadingHistory && <p className="empty">{t('common.loading')}</p>}
        {!loadingHistory && snapshots.length === 0 && <p className="empty">{t('history.noSnapshots')}</p>}
        <div className="history-list">
          {snapshots.map(s => (
            <div key={s.id} className={"history-item" + (previewData?.id === s.id ? ' history-item-active' : '')}>
              <div className="history-item-meta">
                <span className="history-source-badge">{s.source}</span>
                <span className="history-reason">{s.reason || t('history.snapshot')}</span>
                <span className="history-date">{formatDateTime(s.createdAt)}</span>
              </div>
              <div className="history-item-actions">
                <button className="btn-sm btn-ghost" onClick={() => handlePreview(s.id)}>{previewData?.id === s.id ? t('common.hide') : t('history.preview')}</button>
                <button className="btn-sm" disabled={restoring} onClick={() => handleRestore(s.id)}>{t('common.restore')}</button>
              </div>
              {previewData?.id === s.id && (
                <div className="history-preview">
                  {previewData.cards.map((c, i) => (
                    <div key={i} className="history-preview-card">
                      <strong>{c.name}</strong>
                      <span className={"char-role-badge role-" + c.role?.toLowerCase()}>{enumLabel(t, 'characterRole', c.role)}</span>
                      {c.physicalDescription && <p><em>{t('characters.appearance')}:</em> {c.physicalDescription}</p>}
                      {c.goalMotivation && <p><em>{t('characters.goal')}:</em> {c.goalMotivation}</p>}
                    </div>
                  ))}
                  {previewData.cards.length === 0 && <p className="empty">{t('history.emptySnapshot')}</p>}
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
        <h2>{t('bookNav.characters')} ({activeChars.length}{archivedChars.length > 0 ? ' + ' + t('clarifications.archivedCount', { count: archivedChars.length }) : ''})</h2>
        <div className="page-header-actions">
          <button className="btn-sm" onClick={() => { setCharForm({}); setAddingChar(true); setEditingCharId(null) }}>+ {t('common.add')}</button>
          <PhaseActionBar phase="characters" onClear={() => setCharacters([])} onHistory={handleOpenHistory} />
        </div>
      </div>
      {!isRunning && activeChars.length > 0 && (book.illustrationsEnabled || illustrations.length > 0) && (
        <div style={{ marginBottom: '1rem' }}>
          <button className="btn-sm btn-secondary" onClick={() => {
            if (!confirm(t('characters.rewriteVisualsConfirm'))) return
            handlePlanIllustrations('Characters')
          }} title={t('characters.rewriteVisualsHint')}>
            🎨 {t('characters.rewriteVisuals')}
          </button>
        </div>
      )}

      {addingChar && (
        <div className="card" style={{ maxWidth: 560, marginBottom: '1rem' }}>
          <h3>{t('characters.add')}</h3>
          <label>{t('characters.name')}<input autoFocus value={charForm.name ?? ''} onChange={e => setCharForm(f => ({ ...f, name: e.target.value }))} /></label>
          <label>{t('characters.role')}<select value={charForm.role ?? 'Supporting'} onChange={e => setCharForm(f => ({ ...f, role: e.target.value }))}>{['Protagonist','Antagonist','Supporting','Minor'].map(r => <option key={r} value={r}>{enumLabel(t, 'characterRole', r)}</option>)}</select></label>
          <label>{t('characters.birthDate')}<input placeholder="1995-04" value={charForm.birthDate ?? ''} onChange={e => setCharForm(f => ({ ...f, birthDate: e.target.value }))} />
            <span className="hint">{t('characters.birthDateHint')}</span>
          </label>
          <label>{t('characters.physicalDescription')}<textarea rows={2} value={charForm.physicalDescription ?? ''} onChange={e => setCharForm(f => ({ ...f, physicalDescription: e.target.value }))} /></label>
          <label>{t('characters.personality')}<textarea rows={2} value={charForm.personality ?? ''} onChange={e => setCharForm(f => ({ ...f, personality: e.target.value }))} /></label>
          <label>{t('characters.backstory')}<textarea rows={2} value={charForm.backstory ?? ''} onChange={e => setCharForm(f => ({ ...f, backstory: e.target.value }))} /></label>
          <label>{t('characters.goalMotivation')}<textarea rows={2} value={charForm.goalMotivation ?? ''} onChange={e => setCharForm(f => ({ ...f, goalMotivation: e.target.value }))} /></label>
          <label>{t('characters.arc')}<textarea rows={2} value={charForm.arc ?? ''} onChange={e => setCharForm(f => ({ ...f, arc: e.target.value }))} /></label>
          <label>{t('bible.notes')}<textarea rows={2} value={charForm.notes ?? ''} onChange={e => setCharForm(f => ({ ...f, notes: e.target.value }))} /></label>
          <div className="actions">
            <button disabled={saving} onClick={async () => {
              if (!charForm.name?.trim()) return
              setSaving(true)
              try {
                const r = await createCharacter(bookId, charForm as CharacterCard)
                setCharacters(prev => [...prev, r.data]); setAddingChar(false); setCharForm({})
              } finally { setSaving(false) }
            }}>{saving ? t('common.saving') : t('common.save')}</button>
            <button className="btn-ghost" onClick={() => { setAddingChar(false); setCharForm({}) }}>{t('common.cancel')}</button>
          </div>
        </div>
      )}

      {charactersStream && (() => {
        const preview = parseCharactersStream(charactersStream)
        return (
          <div className="book-list" style={{ marginBottom: '1rem' }}>
            {preview.map((c, i) => (
              <div key={i} className="book-list-card">
                <div className="book-list-card-left">
                  <h3>{c.name}</h3>
                  <div className="blc-meta">
                    {c.role && <span className={"char-role-badge role-" + (c.role as string).toLowerCase()}>{enumLabel(t, 'characterRole', c.role as string)}</span>}
                  </div>
                  {c.physicalDescription && <p className="blc-premise"><em>{t('characters.appearance')}:</em> {c.physicalDescription}</p>}
                  {c.goalMotivation && <p className="blc-premise"><em>{t('characters.goal')}:</em> {c.goalMotivation}</p>}
                </div>
              </div>
            ))}
          </div>
        )
      })()}

      {activeChars.length === 0 && !addingChar && !charactersStream && <p className="empty">{t('characters.empty')}</p>}

      {!charactersStream && <div className="book-list">
        {activeChars.map(ch => (
          <div key={ch.id} className="book-list-card">
            <div className="book-list-card-left">
              {editingCharId === ch.id ? (
                <div className="char-edit-form">
                  <label>{t('characters.name')}<input autoFocus value={charForm.name ?? ch.name} onChange={e => setCharForm(f => ({ ...f, name: e.target.value }))} /></label>
                  <label>{t('characters.role')}<select value={charForm.role ?? ch.role} onChange={e => setCharForm(f => ({ ...f, role: e.target.value }))}>{['Protagonist','Antagonist','Supporting','Minor'].map(r => <option key={r} value={r}>{enumLabel(t, 'characterRole', r)}</option>)}</select></label>
                  <label>{t('characters.birthDate')}<input placeholder="1995-04" value={charForm.birthDate ?? ch.birthDate ?? ''} onChange={e => setCharForm(f => ({ ...f, birthDate: e.target.value }))} />
                    <span className="hint">{t('characters.birthDateHint')}</span>
                  </label>
                  <label>{t('characters.physicalDescription')}<textarea rows={2} value={charForm.physicalDescription ?? ch.physicalDescription ?? ''} onChange={e => setCharForm(f => ({ ...f, physicalDescription: e.target.value }))} /></label>
                  <label>{t('characters.personality')}<textarea rows={2} value={charForm.personality ?? ch.personality ?? ''} onChange={e => setCharForm(f => ({ ...f, personality: e.target.value }))} /></label>
                  <label>{t('characters.backstory')}<textarea rows={2} value={charForm.backstory ?? ch.backstory ?? ''} onChange={e => setCharForm(f => ({ ...f, backstory: e.target.value }))} /></label>
                  <label>{t('characters.goalMotivation')}<textarea rows={2} value={charForm.goalMotivation ?? ch.goalMotivation ?? ''} onChange={e => setCharForm(f => ({ ...f, goalMotivation: e.target.value }))} /></label>
                  <label>{t('characters.arc')}<textarea rows={2} value={charForm.arc ?? ch.arc ?? ''} onChange={e => setCharForm(f => ({ ...f, arc: e.target.value }))} /></label>
                  <label>{t('bible.notes')}<textarea rows={2} value={charForm.notes ?? ch.notes ?? ''} onChange={e => setCharForm(f => ({ ...f, notes: e.target.value }))} /></label>
                  <div className="actions">
                    <button disabled={saving} onClick={async () => {
                      setSaving(true)
                      try {
                        const r = await updateCharacter(bookId, ch.id, { ...ch, ...charForm } as CharacterCard)
                        setCharacters(prev => prev.map(c => c.id === ch.id ? r.data : c))
                        setEditingCharId(null); setCharForm({})
                      } finally { setSaving(false) }
                    }}>{saving ? t('common.saving') : t('common.save')}</button>
                    <button className="btn-ghost" onClick={() => { setEditingCharId(null); setCharForm({}) }}>{t('common.cancel')}</button>
                  </div>
                </div>
              ) : (
                <>
                  <h3>{ch.name}</h3>
                  <div className="blc-meta">
                    <span className={"char-role-badge role-" + ch.role?.toLowerCase()}>{enumLabel(t, 'characterRole', ch.role)}</span>
                  </div>
                  {ch.birthDate && <p className="blc-premise"><em>{t('characters.birthDate')}:</em> {ch.birthDate}</p>}
                  {ch.physicalDescription && <p className="blc-premise"><em>{t('characters.appearance')}:</em> {ch.physicalDescription}</p>}
                  {ch.personality && <p className="blc-premise"><em>{t('characters.personality')}:</em> {ch.personality}</p>}
                  {ch.goalMotivation && <p className="blc-premise"><em>{t('characters.goal')}:</em> {ch.goalMotivation}</p>}
                  {ch.arc && <p className="blc-premise"><em>{t('characters.arc')}:</em> {ch.arc}</p>}
                  <StoryChangesPanel bookId={bookId} chapters={book.chapters ?? []} changes={storyChanges} setChanges={setStoryChanges}
                    characterCardId={ch.id} editable={canEdit} />
                  <CharacterJourney character={ch} chapters={book.chapters ?? []} />
                  <CharacterVisualPanel
                    key={`${ch.id}-${ch.visualPrompt ?? ''}`}
                    bookId={bookId}
                    character={ch}
                    portrait={illustrations.find(i => i.kind === 'Portrait' && i.characterCardId === ch.id)}
                    editable={canEdit}
                    canRender={!isRunning}
                    onRender={(i, reroll) => handleRenderIllustrations('Single', i.id, reroll)}
                    onRenderScenes={id => handleRenderIllustrations('Character', id)}
                    onChanged={() => { refreshIllustrations(); getCharacters(bookId, true).then(r => setCharacters(r.data)).catch(() => {}) }}
                  />
                  {itemHistoryCardId === ch.id && (
                    <div className="item-history-panel">
                      <div className="history-panel-header" style={{ marginTop: '0.75rem' }}>
                        <strong>📜 {t('chapterMenu.versionHistory')}</strong>
                        <button className="btn-sm btn-ghost" onClick={() => setItemHistoryCardId(null)}>✕</button>
                      </div>
                      {loadingItemHistory && <p className="empty">{t('common.loading')}</p>}
                      {!loadingItemHistory && itemVersions.length === 0 && <p className="empty">{t('history.noVersions')}</p>}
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
                              <span className={"char-role-badge role-" + v.role?.toLowerCase()}>{enumLabel(t, 'characterRole', v.role)}</span>
                              {v.goalMotivation && <p><em>{t('characters.goal')}:</em> {v.goalMotivation}</p>}
                            </div>
                            <div className="history-item-actions">
                              <button className="btn-sm" disabled={restoringVersion}
                                onClick={() => handleRestoreVersion(ch.id, v.id)}>↩ {t('common.restore')}</button>
                            </div>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </>
              )}
            </div>
            {editingCharId !== ch.id && (
              <div className="book-list-card-right item-actions">
                <button className="btn-sm btn-ghost" title={t('common.edit')} onClick={() => { setCharForm({}); setEditingCharId(ch.id); setAddingChar(false) }}>✎ {t('common.edit')}</button>
                <ActionMenu groups={[
                  [{ label: `📜 ${t('chapterMenu.versionHistory')}`, onClick: () => handleOpenItemHistory(ch.id) }],
                  [{ label: `🗄 ${t('common.archive')}`, danger: true, title: t('characters.archiveHint'), onClick: async () => {
                    await archiveCharacter(bookId, ch.id)
                    setCharacters(prev => prev.map(c => c.id === ch.id ? { ...c, isArchived: true } : c))
                  } }],
                ]} />
              </div>
            )}
          </div>
        ))}
      </div>}

      {archivedChars.length > 0 && (
        <div style={{ marginTop: '1.5rem' }}>
          <button className="btn-sm btn-ghost" onClick={() => setShowArchived(v => !v)}>
            {showArchived ? `▲ ${t('archive.hide')}` : `▼ ${t('archive.show', { count: archivedChars.length })}`}
          </button>
          {showArchived && (
            <div className="book-list" style={{ marginTop: '0.5rem', opacity: 0.6 }}>
              {archivedChars.map(ch => (
                <div key={ch.id} className="book-list-card">
                  <div className="book-list-card-left">
                    <h3>{ch.name} <span className="history-source-badge">{t('archive.badge')}</span></h3>
                    <div className="blc-meta">
                      <span className={"char-role-badge role-" + ch.role?.toLowerCase()}>{enumLabel(t, 'characterRole', ch.role)}</span>
                    </div>
                    {ch.goalMotivation && <p className="blc-premise"><em>{t('characters.goal')}:</em> {ch.goalMotivation}</p>}
                    {itemHistoryCardId === ch.id && (
                      <div className="item-history-panel">
                        <div className="history-panel-header" style={{ marginTop: '0.75rem' }}>
                          <strong>📜 {t('chapterMenu.versionHistory')}</strong>
                          <button className="btn-sm btn-ghost" onClick={() => setItemHistoryCardId(null)}>✕</button>
                        </div>
                        {loadingItemHistory && <p className="empty">{t('common.loading')}</p>}
                        {!loadingItemHistory && itemVersions.length === 0 && <p className="empty">{t('history.noVersions')}</p>}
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
                                <span className={"char-role-badge role-" + v.role?.toLowerCase()}>{enumLabel(t, 'characterRole', v.role)}</span>
                                {v.goalMotivation && <p><em>{t('characters.goal')}:</em> {v.goalMotivation}</p>}
                              </div>
                              <div className="history-item-actions">
                                <button className="btn-sm" disabled={restoringVersion}
                                  onClick={() => handleRestoreVersion(ch.id, v.id)}>↩ {t('common.restore')}</button>
                              </div>
                            </div>
                          ))}
                        </div>
                      </div>
                    )}
                  </div>
                  <div className="book-list-card-right item-actions">
                    <button className="btn-sm" title={t('common.restore')} onClick={async () => {
                      const r = await unarchiveCharacter(bookId, ch.id)
                      setCharacters(prev => prev.map(c => c.id === ch.id ? r.data : c))
                    }}>♻ {t('common.restore')}</button>
                    <ActionMenu groups={[[{ label: `📜 ${t('chapterMenu.versionHistory')}`, onClick: () => handleOpenItemHistory(ch.id) }]]} />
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
