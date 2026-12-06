import { useState } from 'react'
import { useBookContext } from '../../contexts/BookContext'
import axios from 'axios'
import { getRepeatedPhrases, updateBook } from '../../api'
import type { RepeatedPhrase } from '../../api'
import { formatDateTime, useT } from '../../i18n'

/** The wordings the written chapters keep repeating, loaded when opened. */
function RepeatedWording({ bookId }: { bookId: number }) {
  const t = useT()
  const [phrases, setPhrases] = useState<RepeatedPhrase[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const load = async () => {
    setError(null)
    try { setPhrases((await getRepeatedPhrases(bookId)).data) }
    catch (err) { setError(axios.isAxiosError(err) ? (err.response?.data?.message ?? err.message) : String(err)) }
  }
  return (
    <details className="repeated-wording" onToggle={e => { if ((e.target as HTMLDetailsElement).open && phrases === null) void load() }}>
      <summary>{t('repeated.title')}</summary>
      <p className="hint">{t('repeated.hint')}</p>
      {error && <p className="error-msg" role="alert">{error}</p>}
      {phrases?.length === 0 && <p className="hint">{t('repeated.none')}</p>}
      {phrases && phrases.length > 0 && (
        <ul>
          {phrases.map(p => <li key={p.phrase}>“{p.phrase}” <span className="hint">{t('repeated.use', { count: p.count, chapters: p.chapters })}</span></li>)}
        </ul>
      )}
    </details>
  )
}

export default function Overview() {
  const { book, setBook, canEdit } = useBookContext()
  const t = useT()

  const [editingBook, setEditingBook] = useState(false)
  const [bookEditTitle, setBookEditTitle] = useState('')
  const [bookEditPremise, setBookEditPremise] = useState('')
  const [bookEditGenre, setBookEditGenre] = useState('')
  const [bookEditTargetChapters, setBookEditTargetChapters] = useState(0)
  const [error, setError] = useState<string | null>(null)

  if (!book) return null
  const interactive = book.mode === 'Interactive'
  const premiseLocked = interactive && !!book.storyBibleLockedAt

  const handleSaveBookEdit = async () => {
    setError(null)
    try {
      const r = await updateBook(book.id, {
        title: bookEditTitle,
        premise: bookEditPremise,
        genre: bookEditGenre,
        targetChapterCount: bookEditTargetChapters,
        status: book.status as never,
        language: book.language,
        mode: book.mode,
      })
      setBook(r.data)
      setEditingBook(false)
    } catch (err) {
      setError(axios.isAxiosError(err) ? (err.response?.data?.message ?? err.message) : String(err))
    }
  }

  return (
    <div>
      {editingBook ? (
        <div className="book-edit-form">
          <label>{t('book.title')}<input value={bookEditTitle} onChange={e => setBookEditTitle(e.target.value)} /></label>
          <label>{t('book.genre')}<input value={bookEditGenre} onChange={e => setBookEditGenre(e.target.value)} placeholder={t('book.genrePlaceholder')} />
            <span className="hint">{t('book.genreHint')}</span>
          </label>
          {!interactive && (
            <label>{t('book.targetSections')}<input type="number" min={1} value={bookEditTargetChapters} onChange={e => setBookEditTargetChapters(+e.target.value)} /></label>
          )}
          <label>{t('book.premisePlot')}
            <textarea rows={6} value={bookEditPremise} onChange={e => setBookEditPremise(e.target.value)} disabled={premiseLocked} />
            {premiseLocked && <span className="hint">🔒 {t('book.premiseLocked')}</span>}
          </label>
          {error && <p className="error-msg" role="alert">{error}</p>}
          <div className="book-edit-actions">
            <button onClick={handleSaveBookEdit}>{t('common.save')}</button>
            <button className="btn-ghost" onClick={() => setEditingBook(false)}>{t('common.cancel')}</button>
          </div>
        </div>
      ) : (
        <>
          <div className="page-header">
            <h2>{book.title}</h2>
            {canEdit && (
              <button className="btn-edit-book" onClick={() => { setBookEditTitle(book.title); setBookEditPremise(book.premise); setBookEditGenre(book.genre); setBookEditTargetChapters(book.targetChapterCount); setError(null); setEditingBook(true) }} title={t('book.editDetails')}>✎ {t('common.edit')}</button>
            )}
          </div>
          {book.baseBookId && (
            <p className="book-lineage-note">
              ↪ {t('book.basedOnNumber', { id: book.baseBookId })}
              {book.settingsCopiedAt ? ` · ${t('book.settingsCopied', { date: formatDateTime(book.settingsCopiedAt) })}` : ''}
            </p>
          )}
          <p><strong>{t('book.premise')}:</strong> {book.premise}</p>
          <p><strong>{t('book.genre')}:</strong> {book.genre} · <strong>{t('language.label')}:</strong> {book.language} · {interactive
            ? <><strong>{t('book.mode')}:</strong> ✍ {t('mode.interactive')}{book.storyBibleLockedAt ? ` · 🔒 ${t('book.stageWriting')}` : ` · 🌱 ${t('book.stageFoundation')}`}</>
            : <><strong>{t('book.targetSections')}:</strong> {book.targetChapterCount}</>}</p>
          <RepeatedWording bookId={book.id} />

        </>
      )}
    </div>
  )
}
