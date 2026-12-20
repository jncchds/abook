import { useState } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { useBookContext } from '../../contexts/BookContext'
import { createChapter, archiveSection, restoreSection, updateSection, nameList, getAdjacentClarifications, updateClarification } from '../../api'
import type { Chapter, PlanBrief, Section } from '../../api'
import { parsePlanningStream } from '../../utils/streamParsers'
import { chapterStatusColor } from '../../utils/chapterStatus'
import { askBreakDown, isCheckable } from '../../utils/chapterRuns'
import PhaseActionBar from '../../components/PhaseActionBar'
import ActionMenu from '../../components/ActionMenu'
import ChapterActions from '../../components/ChapterActions'
import type { AddKind } from '../../components/ChapterActions'
import { WriteSectionButton } from '../../components/WriteButtons'
import { BriefFields, BriefView } from '../../components/ChapterBrief'
import PlannedChaptersField from '../../components/PlannedChaptersField'
import { useChapterStructure } from '../../hooks/useChapterStructure'
import type { ChapterGroup } from '../../hooks/useChapterStructure'
import { Rich, enumLabel, formatNumber, useT } from '../../i18n'

/** Where the add form inserts. */
type AddPlace =
  | { kind: 'end' }
  | { kind: 'start' }
  /** `after`: a new section of its own after the chapter's section; `inSection`: in the chapter's section, right after it. */
  | { kind: AddKind; chapterId: number }

const placeKey = (p: AddPlace) => p.kind === 'end' || p.kind === 'start' ? p.kind : `${p.kind}:${p.chapterId}`

interface SectionForm extends PlanBrief {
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

  const { book, canEdit, isRunning, plannerBuffer, runStatus, handleSectionRun, reloadStructure, refreshClarifications } = useBookContext()
  const t = useT()

  const [showArchived, setShowArchived] = useState(false)
  const structure = useChapterStructure(showArchived)
  const { chapters, sections, visible, groups, isBoxed, busy, error, change, canMoveSection, handleMoveSection, canBreakDown } = structure

  const [addingAt, setAddingAt] = useState<AddPlace | null>(() => placeFromUrl(searchParams))
  const [newTitle, setNewTitle] = useState('')
  const [newOutline, setNewOutline] = useState('')
  const [editingSectionId, setEditingSectionId] = useState<number | null>(null)
  const [sectionForm, setSectionForm] = useState<SectionForm | null>(null)

  if (!book) return null

  const activeChapters = chapters.filter(c => !c.isArchived)
  const archivedCount = chapters.length - activeChapters.length
  const anyMulti = sections.some(s => isBoxed(s))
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
    if (createdId !== null) await offerNoteExtension(createdId)
    if (createdId !== null && place.kind === 'end') navigate(`/books/${id}/chapters/${createdId}`)
  }

  /** A chapter inserted right next to some notes' chapter ranges: offer to extend them to take it in. */
  const offerNoteExtension = async (chapterId: number) => {
    try {
      const adjacent = (await getAdjacentClarifications(id, chapterId)).data
      if (adjacent.length === 0) return
      const notes = adjacent.map(a => `• ${a.clarification.answer.length > 80 ? a.clarification.answer.slice(0, 80) + '…' : a.clarification.answer}`).join('\n')
      if (!confirm(t('clarifications.extendConfirm', { notes }))) return
      for (const { clarification: c, extendEnd } of adjacent)
        await updateClarification(id, c.id, {
          question: c.question, answer: c.answer,
          range: extendEnd
            ? { fromChapterId: c.fromChapterId ?? null, toChapterId: chapterId }
            : { fromChapterId: chapterId, toChapterId: c.toChapterId ?? null },
        })
      refreshClarifications()
    } catch { /* the chapter is added; extending notes is optional */ }
  }

  const startEditSection = (s: Section) => {
    setEditingSectionId(s.id)
    setSectionForm({
      title: s.title, outline: s.outline, povCharacter: s.povCharacter,
      charactersInvolved: nameList(s.charactersInvolvedJson), plotThreads: nameList(s.plotThreadsJson),
      foreshadowingNotes: s.foreshadowingNotes, payoffNotes: s.payoffNotes,
      mustInclude: s.mustInclude, innerLine: s.innerLine, keepOut: s.keepOut, storyDate: s.storyDate,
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
      <h3>{place.kind === 'end' ? t('chapters.addAtEnd')
        : place.kind === 'start' ? t('chapters.addAtStart')
        : place.kind === 'after' ? t('chapters.addAfter', { n: chapters.find(c => c.id === place.chapterId)?.number ?? '' })
        : t('chapters.addInSection', { n: chapters.find(c => c.id === place.chapterId)?.number ?? '' })}</h3>
      {place.kind !== 'inSection' && <p className="hint">{t('chapters.addHint')}</p>}
      <label>
        {t('book.title')}
        <input
          autoFocus
          value={newTitle}
          onChange={e => setNewTitle(e.target.value)}
          onKeyDown={e => e.key === 'Enter' && handleAddChapter()}
        />
      </label>
      <label>
        {t('chapters.outline')}
        <textarea rows={6} value={newOutline} onChange={e => setNewOutline(e.target.value)} />
      </label>
      <div className="actions">
        <button onClick={handleAddChapter} disabled={!newTitle.trim() || busy}>{t('common.add')}</button>
        <button className="btn-ghost" onClick={closeAdd}>{t('common.cancel')}</button>
      </div>
    </div>
  )

  const statusBadge = (status: string) => (
    <span className="status-badge" style={{ background: chapterStatusColor(status) }}>{enumLabel(t, 'chapterStatus', status)}</span>
  )

  /** A chapter card. `single`: the chapter is its section's only one (the card stands for the section). */
  const chapterCard = (group: ChapterGroup, c: Chapter, single: boolean) => {
    const sectionBadge = single && anyMulti && group.section && !group.section.isArchived
      ? <span className="section-badge" title={t('chapters.section')}>§{group.section.number}</span> : null
    const open = () => navigate(`/books/${id}/chapters/${c.id}`)
    return (
      <div key={c.id}>
        <div className={`book-list-card item-card${c.isArchived ? ' is-archived' : ''}`}>
          <div className="book-list-card-left">
            <h3 onClick={c.isArchived ? undefined : open}>
              {c.isArchived
                ? <>{c.title || t('chapter.untitled')} <span className="history-source-badge">{t('chapters.archivedWas', { n: c.number })}</span></>
                : <>{sectionBadge}{c.number}. {c.title || t('chapter.untitled')}</>}
            </h3>
            <div className="blc-meta">
              {statusBadge(c.status)}
              {single && group.section && !c.isArchived && <PlannedChaptersField section={group.section} change={change} busy={busy} />}
              {c.storyDate && <span className="blc-genre">📅 {c.storyDate}</span>}
              {c.povCharacter && <span className="blc-genre">{t('chapters.pov')}: {c.povCharacter}</span>}
              {!!c.content?.trim() && <span className="blc-lang">{t('chapters.words', { count: c.content.trim().split(/\s+/).length, words: formatNumber(c.content.trim().split(/\s+/).length) })}</span>}
            </div>
            {c.outline && <p className="blc-premise clamp-3" onClick={c.isArchived ? undefined : open}>{c.outline}</p>}
            {(c.foreshadowingNotes || c.payoffNotes) && (
              <details className="item-more">
                <summary>{t('chapters.foreshadowingPayoff')}</summary>
                {c.foreshadowingNotes && <p><em>{t('chapters.foreshadowing')}:</em> {c.foreshadowingNotes}</p>}
                {c.payoffNotes && <p><em>{t('chapters.payoff')}:</em> {c.payoffNotes}</p>}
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
              <span className="section-badge">§{s.number}</span>{s.title || t('chapters.untitledSection')}
              {s.isArchived && <span className="history-source-badge" style={{ marginLeft: '0.4rem' }}>{t('archive.badge')}</span>}
            </h3>
            <div className="blc-meta"><PlannedChaptersField section={s} change={change} busy={busy} /></div>
            {!editing && s.outline && <p className="blc-premise clamp-3">{s.outline}</p>}
            {!editing && <BriefView plan={s} />}
          </div>
          {!editing && (
            <div className="item-actions">
              {s.isArchived
                ? canEdit && <button className="btn-sm" disabled={busy} onClick={() => change(() => restoreSection(id, s.id))}>♻ {t('chapters.restoreSection')}</button>
                : <WriteSectionButton section={s} chapters={chapters} />}
              <ActionMenu groups={[
                [
                  !isRunning && !s.isArchived && checkable > 0 && { label: `🔍 ${t('chapters.checkSection')}`,
                    title: t(book.mode === 'Interactive' ? 'chapters.checkSectionHintInteractive' : 'chapters.checkSectionHintAutonomous', { count: checkable }),
                    onClick: () => handleSectionRun('check', s.id) },
                  canEdit && canBreakDown(s) && { label: `⋔ ${t('chapters.breakDownAgain')}`,
                    title: t('chapters.breakDownAgainHint'),
                    onClick: () => askBreakDown(s, n => handleSectionRun('breakdown', s.id, n), t) },
                ],
                canEdit ? [
                  !s.isArchived && { label: `✎ ${t('chapters.editSectionPlan')}`, onClick: () => startEditSection(s) },
                  { label: `↑ ${t('chapters.moveSectionUp')}`, disabled: busy || !canMoveSection(s, -1), onClick: () => handleMoveSection(s, -1) },
                  { label: `↓ ${t('chapters.moveSectionDown')}`, disabled: busy || !canMoveSection(s, 1), onClick: () => handleMoveSection(s, 1) },
                ] : [],
                canEdit && !s.isArchived ? [
                  { label: `🗄 ${t('chapters.archiveSection')}`, danger: true, disabled: busy, title: t('chapters.archiveSectionHint'),
                    onClick: () => confirm(t('chapters.archiveSectionConfirm', { n: s.number })) && change(() => archiveSection(id, s.id)) },
                ] : [],
              ]} />
            </div>
          )}
        </div>
        {editing && (
          <div className="card" style={{ marginBottom: '0.75rem' }}>
            {field('title', t('book.title'))}
            {field('outline', t('chapters.overallOutline'), 10)}
            {field('povCharacter', t('chapters.povCharacter'))}
            {field('charactersInvolved', t('chapters.charactersList'))}
            {field('plotThreads', t('chapters.threadsList'))}
            <BriefFields value={sectionForm!} onChange={patch => setSectionForm(f => f ? { ...f, ...patch } : f)} />
            {field('foreshadowingNotes', t('chapters.foreshadowing'), 2)}
            {field('payoffNotes', t('chapters.payoff'), 2)}
            <div className="actions">
              <button disabled={busy} onClick={saveSection}>{t('common.save')}</button>
              <button className="btn-ghost" onClick={() => { setEditingSectionId(null); setSectionForm(null) }}>{t('common.cancel')}</button>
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
          {t('bookNav.chapters')} ({activeChapters.length}{archivedCount > 0 ? ' + ' + t('clarifications.archivedCount', { count: archivedCount }) : ''})
          {anyMulti && <span className="hint" style={{ fontWeight: 'normal', marginLeft: '0.5rem' }}>{t('chapters.inSections', { count: activeSectionCount })}</span>}
        </h2>
        <div className="page-header-actions">
          {canEdit && <button className="btn-sm" onClick={() => setAddingAt({ kind: 'end' })}>+ {t('common.add')}</button>}
          {canEdit && visible.length > 0 && (
            <ActionMenu groups={[[{ label: `＋ ${t('chapters.insertAtStart')}`, onClick: () => setAddingAt({ kind: 'start' }) }]]} />
          )}
          <PhaseActionBar phase="chapters" onClear={() => { reloadStructure().catch(() => {}) }} clearLabel={`🗑 ${t('chapters.clearAll')}`} />
        </div>
      </div>

      <p className="hint">
        <Rich k="chapters.intro" />
      </p>

      {error && <p className="error-msg" role="alert">{error}</p>}

      {archivedCount > 0 && (
        <button className="btn-sm btn-ghost" style={{ marginBottom: '0.5rem' }} onClick={() => setShowArchived(v => !v)}>
          {showArchived ? `▲ ${t('archive.hide')}` : `▼ ${t('chapters.showArchivedInPlace', { count: archivedCount })}`}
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
        <p className="empty"><Rich k="chapters.empty" /></p>
      ) : !(plannerBuffer && runStatus?.role === 'ChaptersAgent') && (
        <div className="book-list">
          {groups.map(g => g.section && isBoxed(g.section)
            ? sectionGroup(g)
            : g.chapters.map(c => chapterCard(g, c, true)))}
        </div>
      )}
    </div>
  )
}
