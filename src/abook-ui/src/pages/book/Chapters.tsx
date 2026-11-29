import { useState } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { useBookContext } from '../../contexts/BookContext'
import { createChapter, archiveSection, restoreSection, updateSection, nameList } from '../../api'
import type { Chapter, Section } from '../../api'
import { parsePlanningStream } from '../../utils/streamParsers'
import { chapterStatusColor } from '../../utils/chapterStatus'
import { askBreakDown, isCheckable } from '../../utils/chapterRuns'
import PhaseActionBar from '../../components/PhaseActionBar'
import ActionMenu from '../../components/ActionMenu'
import ChapterActions from '../../components/ChapterActions'
import type { AddKind } from '../../components/ChapterActions'
import { WriteSectionButton } from '../../components/WriteButtons'
import { useChapterStructure } from '../../hooks/useChapterStructure'
import type { ChapterGroup } from '../../hooks/useChapterStructure'

/** Where the add form inserts. */
type AddPlace =
  | { kind: 'end' }
  | { kind: 'start' }
  /** `after`: a new section of its own after the chapter's section; `inSection`: in the chapter's section, right after it. */
  | { kind: AddKind; chapterId: number }

const placeKey = (p: AddPlace) => p.kind === 'end' || p.kind === 'start' ? p.kind : `${p.kind}:${p.chapterId}`

interface SectionForm {
  title: string; outline: string; povCharacter: string; charactersInvolved: string; plotThreads: string
  foreshadowingNotes: string; payoffNotes: string
}

/** The add form a link opened (`?add=after|inSection&chapter=ID`, from the chapter page's menu). */
const placeFromUrl = (params: URLSearchParams): AddPlace | null => {
  const kind = params.get('add')
  const chapterId = Number(params.get('chapter'))
  return (kind === 'after' || kind === 'inSection') && chapterId ? { kind, chapterId } : null
}

export default function Chapters() {
  const { bookId } = useParams<{ bookId: string }>()
  const id = Number(bookId)
  const navigate = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()

  const { book, canEdit, isRunning, plannerBuffer, runStatus, handleSectionRun, reloadStructure } = useBookContext()

  const [showArchived, setShowArchived] = useState(false)
  const structure = useChapterStructure(showArchived)
  const { chapters, sections, visible, groups, chapterCount, busy, error, change, canMoveSection, handleMoveSection, canBreakDown } = structure

  const [addingAt, setAddingAt] = useState<AddPlace | null>(() => placeFromUrl(searchParams))
  const [newTitle, setNewTitle] = useState('')
  const [newOutline, setNewOutline] = useState('')
  const [editingSectionId, setEditingSectionId] = useState<number | null>(null)
  const [sectionForm, setSectionForm] = useState<SectionForm | null>(null)

  if (!book) return null

  const activeChapters = chapters.filter(c => !c.isArchived)
  const archivedCount = chapters.length - activeChapters.length
  const anyMulti = sections.some(s => chapterCount(s) > 1)
  const activeSectionCount = sections.filter(s => !s.isArchived).length
  const planningChapters = parsePlanningStream(plannerBuffer)

  const closeAdd = () => {
    setAddingAt(null); setNewTitle(''); setNewOutline('')
    if (searchParams.has('add')) setSearchParams({}, { replace: true })
  }

  const handleAddChapter = async () => {
    if (!newTitle.trim() || addingAt === null) return
    const place = addingAt
    let createdId: number | null = null
    await change(async () => {
      const r = await createChapter(id, {
        title: newTitle.trim(),
        outline: newOutline.trim(),
        afterChapterId: place.kind === 'after' || place.kind === 'inSection' ? place.chapterId : null,
        atStart: place.kind === 'start',
        sameSection: place.kind === 'inSection',
      })
      createdId = r.data.id
    })
    closeAdd()
    if (createdId !== null && place.kind === 'end') navigate(`/books/${id}/chapters/${createdId}`)
  }

  const startEditSection = (s: Section) => {
    setEditingSectionId(s.id)
    setSectionForm({
      title: s.title, outline: s.outline, povCharacter: s.povCharacter,
      charactersInvolved: nameList(s.charactersInvolvedJson), plotThreads: nameList(s.plotThreadsJson),
      foreshadowingNotes: s.foreshadowingNotes, payoffNotes: s.payoffNotes,
    })
  }
  const saveSection = async () => {
    if (editingSectionId === null || !sectionForm) return
    const sid = editingSectionId
    await change(() => updateSection(id, sid, sectionForm))
    setEditingSectionId(null)
    setSectionForm(null)
  }

  const addForm = (place: AddPlace) => addingAt !== null && placeKey(addingAt) === placeKey(place) && (
    <div className="card add-form">
      <h3>{place.kind === 'end' ? 'Add a section at the end'
        : place.kind === 'start' ? 'Add a section at the start'
        : place.kind === 'after' ? `New section after Chapter ${chapters.find(c => c.id === place.chapterId)?.number ?? ''}`
        : `New chapter after Chapter ${chapters.find(c => c.id === place.chapterId)?.number ?? ''}, in the same section`}</h3>
      {place.kind !== 'inSection' && <p className="hint">It gets one chapter with this title and outline.</p>}
      <label>
        Title
        <input
          autoFocus
          value={newTitle}
          onChange={e => setNewTitle(e.target.value)}
          onKeyDown={e => e.key === 'Enter' && handleAddChapter()}
        />
      </label>
      <label>
        Outline
        <textarea rows={3} value={newOutline} onChange={e => setNewOutline(e.target.value)} />
      </label>
      <div className="actions">
        <button onClick={handleAddChapter} disabled={!newTitle.trim() || busy}>Add</button>
        <button className="btn-ghost" onClick={closeAdd}>Cancel</button>
      </div>
    </div>
  )

  const statusBadge = (status: string) => (
    <span className="status-badge" style={{ background: chapterStatusColor(status) }}>{status}</span>
  )

  /** A chapter card. `single`: the chapter is its section's only one (the card stands for the section). */
  const chapterCard = (group: ChapterGroup, c: Chapter, single: boolean) => {
    const sectionBadge = single && anyMulti && group.section && !group.section.isArchived
      ? <span className="section-badge" title="Section">§{group.section.number}</span> : null
    const open = () => navigate(`/books/${id}/chapters/${c.id}`)
    return (
      <div key={c.id}>
        <div className={`book-list-card item-card${c.isArchived ? ' is-archived' : ''}`}>
          <div className="book-list-card-left">
            <h3 onClick={c.isArchived ? undefined : open}>
              {c.isArchived
                ? <>{c.title || 'Untitled'} <span className="history-source-badge">archived · was Ch. {c.number}</span></>
                : <>{sectionBadge}{c.number}. {c.title || 'Untitled'}</>}
            </h3>
            <div className="blc-meta">
              {statusBadge(c.status)}
              {c.povCharacter && <span className="blc-genre">POV: {c.povCharacter}</span>}
              {!!c.content?.trim() && <span className="blc-lang">{c.content.trim().split(/\s+/).length.toLocaleString()} words</span>}
            </div>
            {c.outline && <p className="blc-premise clamp-3" onClick={c.isArchived ? undefined : open}>{c.outline}</p>}
            {(c.foreshadowingNotes || c.payoffNotes) && (
              <details className="item-more">
                <summary>Foreshadowing &amp; payoff</summary>
                {c.foreshadowingNotes && <p><em>Foreshadowing:</em> {c.foreshadowingNotes}</p>}
                {c.payoffNotes && <p><em>Payoff:</em> {c.payoffNotes}</p>}
              </details>
            )}
          </div>
          <div className="book-list-card-right">
            <ChapterActions chapter={c} structure={structure} onAdd={kind => setAddingAt({ kind, chapterId: c.id })} />
          </div>
        </div>
        {addForm({ kind: 'after', chapterId: c.id })}
        {addForm({ kind: 'inSection', chapterId: c.id })}
      </div>
    )
  }

  const sectionGroup = (group: ChapterGroup) => {
    const s = group.section!
    const editing = editingSectionId === s.id && sectionForm
    const own = chapters.filter(c => c.sectionId === s.id && !c.isArchived)
    const checkable = own.filter(c => isCheckable(book.mode, c)).length
    const field = (key: keyof SectionForm, label: string, rows = 0) => (
      <label key={key}>
        {label}
        {rows > 0
          ? <textarea rows={rows} value={sectionForm![key]} onChange={e => setSectionForm(f => f ? { ...f, [key]: e.target.value } : f)} />
          : <input value={sectionForm![key]} onChange={e => setSectionForm(f => f ? { ...f, [key]: e.target.value } : f)} />}
      </label>
    )
    return (
      <div key={`s${s.id}`} className={`section-group${s.isArchived ? ' is-archived' : ''}`}>
        <div className="section-group-header">
          <div style={{ flex: 1, minWidth: 0 }}>
            <h3>
              <span className="section-badge">§{s.number}</span>{s.title || 'Untitled section'}
              {s.isArchived && <span className="history-source-badge" style={{ marginLeft: '0.4rem' }}>archived</span>}
            </h3>
            {!editing && s.outline && <p className="blc-premise clamp-3">{s.outline}</p>}
          </div>
          {!editing && (
            <div className="item-actions">
              {s.isArchived
                ? canEdit && <button className="btn-sm" disabled={busy} onClick={() => change(() => restoreSection(id, s.id))}>♻ Restore section</button>
                : <WriteSectionButton section={s} chapters={chapters} />}
              <ActionMenu groups={[
                [
                  !isRunning && !s.isArchived && checkable > 0 && { label: '🔍 Check section',
                    title: `Check the section's ${checkable} written chapter${checkable === 1 ? '' : 's'}, one at a time` +
                      (book.mode === 'Interactive' ? '; the fixes come as suggestions in the book chat' : '; findings arrive in Agent Messages'),
                    onClick: () => handleSectionRun('check', s.id) },
                  canEdit && canBreakDown(s) && { label: '⋔ Break down again',
                    title: 'Have the planner divide the section into chapters again (none is written yet)',
                    onClick: () => askBreakDown(s, n => handleSectionRun('breakdown', s.id, n)) },
                ],
                canEdit ? [
                  !s.isArchived && { label: '✎ Edit the section plan', onClick: () => startEditSection(s) },
                  { label: '↑ Move section up', disabled: busy || !canMoveSection(s, -1), onClick: () => handleMoveSection(s, -1) },
                  { label: '↓ Move section down', disabled: busy || !canMoveSection(s, 1), onClick: () => handleMoveSection(s, 1) },
                ] : [],
                canEdit && !s.isArchived ? [
                  { label: '🗄 Archive section', danger: true, disabled: busy, title: 'Archive the section with its chapters',
                    onClick: () => confirm(`Archive section ${s.number} with its chapters? They keep their place and come back with it.`) && change(() => archiveSection(id, s.id)) },
                ] : [],
              ]} />
            </div>
          )}
        </div>
        {editing && (
          <div className="card" style={{ marginBottom: '0.75rem' }}>
            {field('title', 'Title')}
            {field('outline', 'Overall outline', 5)}
            {field('povCharacter', 'POV character')}
            {field('charactersInvolved', 'Characters (comma-separated)')}
            {field('plotThreads', 'Plot threads (comma-separated)')}
            {field('foreshadowingNotes', 'Foreshadowing', 2)}
            {field('payoffNotes', 'Payoff', 2)}
            <div className="actions">
              <button disabled={busy} onClick={saveSection}>Save</button>
              <button className="btn-ghost" onClick={() => { setEditingSectionId(null); setSectionForm(null) }}>Cancel</button>
            </div>
          </div>
        )}
        <div className="book-list">
          {group.chapters.map(c => chapterCard(group, c, false))}
        </div>
      </div>
    )
  }

  return (
    <div>
      <div className="page-header">
        <h2>
          Chapters ({activeChapters.length}{archivedCount > 0 ? ' + ' + archivedCount + ' archived' : ''})
          {anyMulti && <span className="hint" style={{ fontWeight: 'normal', marginLeft: '0.5rem' }}>in {activeSectionCount} sections</span>}
        </h2>
        <div className="page-header-actions">
          {canEdit && <button className="btn-sm" onClick={() => setAddingAt({ kind: 'end' })}>+ Add</button>}
          {canEdit && visible.length > 0 && (
            <ActionMenu groups={[[{ label: '＋ Insert a section at the start', onClick: () => setAddingAt({ kind: 'start' }) }]]} />
          )}
          <PhaseActionBar phase="chapters" onClear={() => { reloadStructure().catch(() => {}) }} clearLabel="🗑 Clear All" />
        </div>
      </div>

      <p className="hint">
        The plan is made of <strong>sections</strong>; each starts with one chapter. A section can hold several chapters —
        add one with <strong>＋ Chapter in this section</strong> or <strong>✂ Split in two</strong> (in a chapter's ⋯ menu) —
        and then has an overall plan of its own.
      </p>

      {error && <p className="error-msg" role="alert">{error}</p>}

      {archivedCount > 0 && (
        <button className="btn-sm btn-ghost" style={{ marginBottom: '0.5rem' }} onClick={() => setShowArchived(v => !v)}>
          {showArchived ? '▲ Hide archived' : '▼ Show archived in place (' + archivedCount + ')'}
        </button>
      )}

      {addForm({ kind: 'end' })}
      {addForm({ kind: 'start' })}

      {/* Live planning stream preview */}
      {runStatus?.role === 'ChaptersAgent' && plannerBuffer && planningChapters.length > 0 && (
        <div className="planning-preview">
          <div className="book-list">
            {planningChapters.map(c => (
              <div key={c.number} className="book-list-card item-card">
                <div className="book-list-card-left">
                  <h3>{c.number}. {c.title}</h3>
                  <div className="blc-meta">{statusBadge('Outlined')}</div>
                  {c.outline && <p className="blc-premise clamp-3">{c.outline}</p>}
                </div>
              </div>
            ))}
          </div>
        </div>
      )}

      {/* Chapter cards — hidden while ChaptersAgent is actively streaming to avoid duplication */}
      {activeChapters.length === 0 && !showArchived && runStatus?.role !== 'ChaptersAgent' ? (
        <p className="empty">No chapters yet. Use <strong>Plan Book</strong> to generate outlines, or add one manually.</p>
      ) : !(plannerBuffer && runStatus?.role === 'ChaptersAgent') && (
        <div className="book-list">
          {groups.map(g => g.section && chapterCount(g.section) > 1
            ? sectionGroup(g)
            : g.chapters.map(c => chapterCard(g, c, true)))}
        </div>
      )}
    </div>
  )
}
