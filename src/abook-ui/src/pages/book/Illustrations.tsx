import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useBookContext } from '../../contexts/BookContext'
import { getLlmConfig, updateBook } from '../../api'
import type { Illustration, LlmConfig } from '../../api'
import IllustrationFigure from '../../components/IllustrationFigure'
import ArtDirectionCard from '../../components/ArtDirectionCard'
import VisualAssetsCard from '../../components/VisualAssetsCard'
import { Rich, useT } from '../../i18n'

/**
 * Review and render the book's illustrations. Planning (LLM) happens during the workflow or from the
 * buttons here; rendering is a separate image-model run so the LLM can be unloaded first.
 */
export default function Illustrations() {
  const navigate = useNavigate()
  const {
    book, setBook, characters, illustrations, isRunning, canEdit, runStatus, workflowLog,
    refreshIllustrations, handlePlanIllustrations, handleRenderIllustrations,
  } = useBookContext()
  const t = useT()
  const [config, setConfig] = useState<LlmConfig | null>(null)

  useEffect(() => {
    if (!book) return
    getLlmConfig(book.id).then(r => setConfig(r.data)).catch(() => setConfig(null))
  }, [book?.id]) // eslint-disable-line react-hooks/exhaustive-deps

  if (!book) return null
  const bookId = book.id

  const chapters = (book.chapters ?? []).filter(c => !c.isArchived).sort((a, b) => a.number - b.number)
  const cover = illustrations.find(i => i.kind === 'Cover')
  const activeCharacterIds = new Set(characters.filter(c => !c.isArchived).map(c => c.id))
  const portraits = illustrations.filter(i => i.kind === 'Portrait' && i.characterCardId && activeCharacterIds.has(i.characterCardId))
  const liveChapterIds = new Set(chapters.map(c => c.id))
  const live = illustrations.filter(i => i.kind !== 'Scene' || (i.chapterId && liveChapterIds.has(i.chapterId)))
  const pending = live.filter(i => i.status !== 'Rendered').length
  const failed = live.filter(i => i.status === 'Failed').length
  const rendered = live.filter(i => i.status === 'Rendered').length
  const imageConfigured = !!config?.imageEndpoint
  const allChaptersDone = chapters.length > 0 && chapters.every(c => c.status === 'Done')
  const rendering = isRunning && runStatus?.role === 'Illustrator'

  const onRender = (ill: Illustration, reroll: boolean) => handleRenderIllustrations('Single', ill.id, reroll)
  const characterName = (id: number | null) => characters.find(c => c.id === id)?.name ?? t('illustrations.character')
  const hasText = chapters.some(c => c.content?.trim())
  const canRender = !isRunning && imageConfigured
  const pendingPortraits = portraits.filter(p => p.status !== 'Rendered').length

  const enableForBook = async () => {
    const r = await updateBook(bookId, { ...book, illustrationsEnabled: true })
    setBook(prev => prev ? { ...prev, illustrationsEnabled: r.data.illustrationsEnabled } : prev)
  }

  const replanChapter = (chapterId: number, scenes: Illustration[]) => {
    if (scenes.some(i => !i.imageId) && !confirm(t('chapterMenu.replanConfirm'))) return
    handlePlanIllustrations('Chapter', chapterId)
  }

  const figure = (ill: Illustration) => (
    <IllustrationFigure
      key={ill.id}
      bookId={bookId}
      illustration={ill}
      editable={canEdit}
      canRender={canRender}
      characters={characters}
      onRender={onRender}
      onChanged={refreshIllustrations}
      compact
    />
  )

  return (
    <div>
      <div className="page-header"><h2>🎨 {t('bookNav.illustrations')}</h2></div>

      {!book.illustrationsEnabled && (
        <div className="card" style={{ marginBottom: '1rem' }}>
          <p>{t('illustrations.off')}</p>
          <button className="btn-sm" style={{ marginTop: '0.5rem' }} onClick={enableForBook}>{t('illustrations.enable')}</button>
        </div>
      )}

      {config && !imageConfigured && (
        <div className="card" style={{ marginBottom: '1rem', borderColor: 'var(--warning)' }}>
          <p><Rich k="illustrations.noEndpoint" tags={{ book: <Link to={`/books/${bookId}/settings`} />, global: <Link to="/settings" />, preset: <Link to="/presets" /> }} /></p>
        </div>
      )}

      {/* Whole book: the two runs, in the order they happen. */}
      <div className="card illustrations-steps">
        <div className="illustrations-step">
          <span className="illustrations-step-label">1 · {t('illustrations.plan')} <span className="hint">(LLM)</span></span>
          <button className="btn-secondary" disabled={isRunning || !hasText} onClick={() => handlePlanIllustrations('Missing')}
            title={t('illustrations.planMissingHint')}>
            🎨 {t('illustrations.planMissing')}
          </button>
          <span className="hint">{t('illustrations.planMissingNote')}</span>
        </div>
        <div className="illustrations-step">
          <span className="illustrations-step-label">2 · {t('illustration.render')} <span className="hint">({t('illustrations.imageModel')})</span></span>
          <button disabled={!canRender || pending === 0} onClick={() => handleRenderIllustrations('All')}
            title={t('illustrations.illustrateHint')}>
            ▶ {t('bookNav.illustrateBook')} ({pending})
          </button>
          <span className="hint">
            {config?.unloadLlmBeforeRender && config.provider === 'Ollama'
              ? t('illustrations.ollamaUnloaded')
              : t('illustrations.noLlmCalls')}
          </span>
        </div>
        <p className="hint illustrations-status">
          {t('illustrations.counts', { rendered, pending })}{failed > 0 ? ` · ${t('illustrations.failedCount', { count: failed })}` : ''}
          {!allChaptersDone && ` · ${t('illustrations.notFinished')}`}
        </p>
        {rendering && workflowLog.length > 0 && (
          <p className="hint illustrations-status"><span className="spinner" /> {workflowLog[workflowLog.length - 1]}</p>
        )}
      </div>

      {/* 1. Art direction — the style every image shares. */}
      <ArtDirectionCard
        book={book}
        editable={canEdit}
        canPlan={!isRunning}
        onRewrite={() => handlePlanIllustrations('Style')}
        onSaved={patch => { setBook(prev => prev ? { ...prev, ...patch } : prev); refreshIllustrations() }}
      />

      {/* 2. Characters — settle each look before the scenes reuse it. */}
      <section className="illustrations-section">
        <div className="illustrations-section-header">
          <h3>2 · {t('bookNav.characters')}</h3>
          <div className="illustrations-section-actions">
            <button className="btn-sm btn-secondary" disabled={isRunning || characters.every(c => c.isArchived)}
              onClick={() => {
                if (portraits.length > 0 && !confirm(t('illustrations.rewriteDescriptionsConfirm'))) return
                handlePlanIllustrations('Characters')
              }}
              title={t('illustrations.describeHint')}>
              🎨 {portraits.length > 0 ? t('illustrations.rewriteDescriptions') : t('illustrations.describe')}
            </button>
            <button className="btn-sm" disabled={!canRender || pendingPortraits === 0} onClick={() => handleRenderIllustrations('Portraits')}
              title={t('illustrations.renderPortraitsHint')}>
              ▶ {t('illustrations.renderPortraits')} ({pendingPortraits})
            </button>
          </div>
        </div>
        {portraits.length === 0 ? (
          <p className="empty">{t('illustrations.noPortraits')}</p>
        ) : (
          <>
            <div className="illustrations-grid">
              {portraits.map(p => (
                <div key={p.id}>
                  <strong style={{ display: 'block', marginBottom: '0.4rem' }}>{characterName(p.characterCardId)}</strong>
                  {figure(p)}
                </div>
              ))}
            </div>
            <p className="hint" style={{ marginTop: '0.5rem' }}>
              <Rich k="illustrations.portraitSeedHint" tags={{ link: <Link to={`/books/${bookId}/characters`} /> }} />
            </p>
          </>
        )}
      </section>

      {/* 3. Recurring assets — outfits, props and places kept identical across images. */}
      <VisualAssetsCard bookId={bookId} editable={canEdit} refreshKey={illustrations} onChanged={refreshIllustrations} />

      {/* 4. Chapters — in reading order. */}
      <section className="illustrations-section">
        <div className="illustrations-section-header"><h3>4 · {t('bookNav.chapters')}</h3></div>
        {!hasText && <p className="empty">{t('illustrations.noChapterWritten')}</p>}
        {chapters.map(ch => {
          const scenes = illustrations
            .filter(i => i.kind === 'Scene' && i.chapterId === ch.id)
            .sort((a, b) => a.paragraphIndex - b.paragraphIndex)
          if (scenes.length === 0 && !ch.content?.trim()) return null
          const pendingScenes = scenes.filter(i => i.status !== 'Rendered').length
          return (
            <div key={ch.id} className="illustrations-chapter">
              <div className="illustrations-section-header">
                <h4>
                  <a href="#" onClick={e => { e.preventDefault(); navigate(`/books/${bookId}/chapters/${ch.id}`) }}>
                    {t('chapter.numbered', { n: ch.number })}: {ch.title}
                  </a>
                </h4>
                <div className="illustrations-section-actions">
                  <button className="btn-sm btn-secondary" disabled={isRunning || !ch.content?.trim()}
                    onClick={() => replanChapter(ch.id, scenes)} title={t('illustrations.planChapterHint')}>
                    🎨 {scenes.length > 0 ? t('illustrations.replan') : t('illustrations.plan')}
                  </button>
                  <button className="btn-sm" disabled={!canRender || pendingScenes === 0}
                    onClick={() => handleRenderIllustrations('Chapter', ch.id)} title={t('illustrations.renderChapterHint')}>
                    ▶ {t('illustration.render')} ({pendingScenes})
                  </button>
                </div>
              </div>
              {scenes.length === 0
                ? <p className="empty">{t('illustrations.nonePlanned')}</p>
                : <div className="illustrations-grid">{scenes.map(s => figure(s))}</div>}
            </div>
          )
        })}
      </section>

      {/* 5. Cover — planned once the whole book is written. */}
      <section className="illustrations-section">
        <div className="illustrations-section-header">
          <h3>5 · {t('illustrations.cover')}</h3>
          <div className="illustrations-section-actions">
            <button className="btn-sm btn-secondary" disabled={isRunning || !hasText}
              onClick={() => {
                if (cover && !confirm(t('illustrations.replanCoverConfirm'))) return
                handlePlanIllustrations('Cover')
              }} title={t('illustrations.planCoverHint')}>
              🎨 {cover ? t('illustrations.replanCover') : t('illustrations.planCover')}
            </button>
            <button className="btn-sm" disabled={!canRender || !cover || cover.status === 'Rendered'}
              onClick={() => cover && handleRenderIllustrations('Single', cover.id)} title={t('illustrations.renderCover')}>
              ▶ {t('illustrations.renderCover')}
            </button>
          </div>
        </div>
        {cover
          ? <div style={{ maxWidth: 360 }}>{figure(cover)}</div>
          : <p className="empty">{allChaptersDone ? t('illustrations.noCover') : t('illustrations.coverLater')}</p>}
      </section>
    </div>
  )
}
