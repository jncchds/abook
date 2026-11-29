import { Suspense, useState, useRef, useEffect } from 'react'
import { useParams, useNavigate, useLocation, Outlet, Navigate } from 'react-router-dom'
import { BookContextProvider, useBookContext } from '../contexts/BookContext'
import Sidebar, { SidebarBtn, SidebarDivider } from '../components/Sidebar'
import { chapterStatusColor } from '../utils/chapterStatus'
import { downloadFile, inBookOrder, chapterNavLabels } from '../api'

function agentCaption(role: string | undefined, state: string | undefined, chapterNum: number | null): string {
  if (state === 'WaitingForInput') return 'Waiting for your answer…'
  const ch = chapterNum ? ` Ch. ${chapterNum}` : ''
  switch (role) {
    case 'StoryBibleAgent':     return 'Crafting Story Bible…'
    case 'CharactersAgent':     return 'Developing Characters…'
    case 'PlotThreadsAgent':    return 'Weaving Plot Threads…'
    case 'Planner':             return 'Gathering clarifications…'
    case 'ChaptersAgent':       return 'Outlining Chapters…'
    case 'Writer':              return `Writing${ch}…`
    case 'Editor':              return `Editing${ch}…`
    case 'ContinuityChecker':   return `Checking${ch}…`
    case 'Embedder':            return `Indexing${ch}…`
    case 'IllustrationPlanner': return `Planning illustrations${ch}…`
    case 'Illustrator':         return 'Rendering illustrations…'
    case 'BookChat':            return 'Working on the book chat…'
    case 'ChapterSummarizer':   return `Summarizing${ch}…`
    default:                    return `${role ?? 'Agent'} running…`
  }
}

function BookSidebar() {
  const { bookId } = useParams<{ bookId: string }>()
  const id = Number(bookId)
  const navigate = useNavigate()
  const location = useLocation()
  const {
    book, isRunning, runStatus, pendingQuestion,
    streamingChapterId,
    handleWriteBook, handlePlanBook, handleStop, isPhaseComplete,
    illustrations, handleRenderIllustrations, openClarificationCount,
  } = useBookContext()

  const [showExportMenu, setShowExportMenu] = useState(false)
  const exportMenuRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!showExportMenu) return
    function handleClickOutside(e: MouseEvent) {
      if (exportMenuRef.current && !exportMenuRef.current.contains(e.target as Node)) {
        setShowExportMenu(false)
      }
    }
    document.addEventListener('mousedown', handleClickOutside)
    return () => document.removeEventListener('mousedown', handleClickOutside)
  }, [showExportMenu])

  if (!book) return null

  const isAt = (suffix: string) => location.pathname === `/books/${id}/${suffix}`
  const startsAt = (suffix: string) => location.pathname.startsWith(`/books/${id}/${suffix}`)

  const statusColor = chapterStatusColor
  const interactive = book.mode === 'Interactive'
  // "3" for a section's only chapter, "3.2" for the second chapter of section 3.
  const navLabels = chapterNavLabels(book.chapters ?? [], book.sections ?? [])

  return (
    <Sidebar
      hasPendingQuestion={!!pendingQuestion || openClarificationCount > 0}
      bottomChildren={
        <>
          {(book.chapters ?? []).some(c => !c.isArchived && c.content?.trim()) && (
            <div className="sidebar-split-wrap" ref={exportMenuRef}>
              <button className="sidebar-btn sidebar-split-main" title="Download Book as HTML" onClick={() => { void downloadFile(`/books/${id}/export?format=html`) }}>
                <span className="s-icon">⬇</span>
                <span className="s-label">Download Book</span>
              </button>
              <button
                className="sidebar-btn sidebar-split-arrow"
                title="More export formats"
                onClick={() => setShowExportMenu(v => !v)}
              >▾</button>
              {showExportMenu && (
                <div className="sidebar-split-menu">
                  <button onClick={() => { void downloadFile(`/books/${id}/export?format=html`); setShowExportMenu(false) }}>HTML</button>
                  <button onClick={() => { void downloadFile(`/books/${id}/export?format=fb2`); setShowExportMenu(false) }}>FB2</button>
                  <button onClick={() => { void downloadFile(`/books/${id}/export?format=epub`); setShowExportMenu(false) }}>EPUB</button>
                </div>
              )}
            </div>
          )}
          <SidebarBtn
            icon="📄"
            label="Download Metadata"
            onClick={() => { void downloadFile(`/books/${id}/export?format=metadata`) }}
          />
          <SidebarBtn icon="⚙" label="Settings" onClick={() => navigate(`/books/${id}/settings`)} />
        </>
      }
    >
      <SidebarBtn icon="←" label="All Books" onClick={() => navigate('/')} />
      <div className="sidebar-book-info">
        <span className="s-book-title">{book.title}</span>
        <span className="s-book-meta">{book.genre}{book.genre && book.language ? ' · ' : ''}{book.language}</span>
      </div>
      <SidebarDivider />
      {isRunning ? (
        <>
          {(() => {
            const chId = runStatus?.chapterId ?? streamingChapterId
            const chNum = chId
              ? (book.chapters ?? []).find(c => c.id === chId)?.number ?? null
              : null
            const label = runStatus?.state === 'WaitingForInput' && openClarificationCount > 0
              ? 'Waiting for your clarifications…'
              : agentCaption(runStatus?.role, runStatus?.state, chNum)
            return (
              <div className="agent-running-banner" style={{ margin: '0 4px 4px', fontSize: '0.75rem' }}>
                <span className="spinner" />
                <span className="hide-when-collapsed">{label}</span>
              </div>
            )
          })()}
          <SidebarBtn icon="⊙" label="Stop" onClick={handleStop} />
        </>
      ) : (
        <>
          {!interactive && <SidebarBtn icon="▶" label="Write Book" onClick={handleWriteBook} />}
          {!interactive && <SidebarBtn icon="🗗" label="Plan Book" onClick={handlePlanBook} />}
          {(book.illustrationsEnabled || illustrations.length > 0) && (() => {
            // Rendering is its own run (image model only), started once the book is written.
            const liveChapters = new Set((book.chapters ?? []).filter(c => !c.isArchived).map(c => c.id))
            const pending = illustrations.filter(i =>
              i.status !== 'Rendered' && (i.kind !== 'Scene' || (i.chapterId !== null && liveChapters.has(i.chapterId)))).length
            return (
              <SidebarBtn
                icon="🎨"
                label={pending > 0 ? `Illustrate Book (${pending})` : 'Illustrate Book'}
                title={pending > 0
                  ? 'Render every planned illustration with the image model (no LLM calls)'
                  : 'Nothing to render — open the Illustrations page'}
                onClick={() => pending > 0 ? handleRenderIllustrations('All') : navigate(`/books/${id}/illustrations`)}
              />
            )
          })()}
        </>
      )}
      <SidebarDivider />
      {interactive && <SidebarBtn icon="✍" label="Book Chat" active={isAt('studio')} onClick={() => navigate(`/books/${id}/studio`)} />}
      <SidebarBtn icon="📖" label="Overview" active={isAt('overview')} onClick={() => navigate(`/books/${id}/overview`)} />
      <SidebarBtn
        icon="❓"
        label={openClarificationCount > 0 ? `Clarifications (${openClarificationCount})` : 'Clarifications'}
        active={isAt('clarifications')}
        onClick={() => navigate(`/books/${id}/clarifications`)}
        dot={openClarificationCount > 0 || isPhaseComplete('clarifications')}
        dotColor={openClarificationCount > 0 ? 'var(--warning)' : undefined}
      />
      <SidebarBtn icon={interactive && book.storyBibleLockedAt ? '🔒' : '🌍'} label="Story Bible" active={isAt('story-bible')} onClick={() => navigate(`/books/${id}/story-bible`)} dot={!interactive && isPhaseComplete('storybible')} />
      <SidebarBtn icon="👤" label="Characters" active={isAt('characters')} onClick={() => navigate(`/books/${id}/characters`)} dot={!interactive && isPhaseComplete('characters')} />
      <SidebarBtn icon="🧵" label="Plot Threads" active={isAt('plot-threads')} onClick={() => navigate(`/books/${id}/plot-threads`)} dot={!interactive && isPhaseComplete('plotthreads')} />
      <SidebarBtn icon="🎨" label="Illustrations" active={isAt('illustrations')} onClick={() => navigate(`/books/${id}/illustrations`)} />
      <SidebarDivider />
      <SidebarBtn icon="💬" label="Agent Messages" active={isAt('chat')} onClick={() => navigate(`/books/${id}/chat`)} dot={!!pendingQuestion} dotColor={pendingQuestion ? 'var(--warning)' : undefined} />
      <SidebarBtn icon="🪙" label="Token Stats" active={isAt('token-stats')} onClick={() => navigate(`/books/${id}/token-stats`)} />
      <SidebarBtn icon="⏪" label="Rewind" active={isAt('rewind')} onClick={() => navigate(`/books/${id}/rewind`)} />
      <SidebarDivider />
      <SidebarBtn
        icon="📚"
        label="Chapters"
        active={location.pathname === `/books/${id}/chapters`}
        onClick={() => navigate(`/books/${id}/chapters`)}
        dot={!interactive && isPhaseComplete('chapters')}
      />
      <div className="sidebar-chapters">
        {inBookOrder(book.chapters ?? []).filter(c => !c.isArchived).map(c => (
          <button
            key={c.id}
            className={`sidebar-btn${startsAt(`chapters/${c.id}`) ? ' active' : ''}`}
            onClick={() => navigate(`/books/${id}/chapters/${c.id}`)}
            title={`Chapter ${c.number}`}
          >
            <span className="s-icon">
              <span className="lib-ch-circle">{navLabels.get(c.id) ?? c.number}</span>
            </span>
            <span className="s-label">{c.title || 'Untitled'}</span>
            <span className="sidebar-ch-dot" style={{ background: statusColor(c.status) }} />
          </button>
        ))}
      </div>
    </Sidebar>
  )
}

function BookLayoutInner() {
  const { bookId } = useParams<{ bookId: string }>()
  const location = useLocation()
  const { book } = useBookContext()

  if (!book) return <div className="loading">Loading…</div>

  // /books/:id opens the book chat of an Interactive book, the overview of an Autonomous one.
  if (location.pathname === `/books/${bookId}` || location.pathname === `/books/${bookId}/`) {
    return <Navigate to={`/books/${bookId}/${book.mode === 'Interactive' ? 'studio' : 'overview'}`} replace />
  }

  const isChatView = location.pathname.endsWith('/chat')
  const isStudio = location.pathname.endsWith('/studio')

  return (
    <div className="app-layout">
      <BookSidebar />
      <main className={`app-main${isChatView ? ' view-chat' : ''}${isStudio ? ' view-studio' : ''}`}>
        <Suspense fallback={<div className="loading">Loading…</div>}><Outlet /></Suspense>
      </main>
    </div>
  )
}

export default function BookLayout() {
  const { bookId } = useParams<{ bookId: string }>()
  const id = Number(bookId)
  return (
    <BookContextProvider bookId={id}>
      <BookLayoutInner />
    </BookContextProvider>
  )
}
