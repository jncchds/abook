import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import type { Book, BookMode } from '../api'
import { createBook, deleteBook, getBooks } from '../api'
import ModeField from '../components/ModeField'
import BookLanguageField from '../components/BookLanguageField'
import { Rich, UI_LANGUAGES, enumLabel, useI18n } from '../i18n'

export default function Dashboard() {
  const { t, language } = useI18n()
  const [books, setBooks] = useState<Book[]>([])
  // A new book starts in the UI language (the author's), which they can change for this book.
  const [form, setForm] = useState({ title: '', premise: '', genre: '', targetChapterCount: 10,
    language: UI_LANGUAGES.find(l => l.code === language)?.nativeName ?? 'English', mode: 'Autonomous' as BookMode })
  const [baseBookId, setBaseBookId] = useState<number | undefined>(undefined)
  const [carryOver, setCarryOver] = useState(true)
  const navigate = useNavigate()
  const [showForm, setShowForm] = useState(false)

  useEffect(() => {
    getBooks().then(r => setBooks(r.data)).catch(console.error)
  }, [])

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault()
    const { data } = await createBook({
      ...form,
      targetChapterCount: form.mode === 'Interactive' ? 0 : form.targetChapterCount,
      baseBookId,
      carryOver,
    })
    navigate(`/books/${data.id}`)
  }

  const handleDelete = async (id: number) => {
    if (!confirm(t('dashboard.deleteConfirm'))) return
    await deleteBook(id)
    setBooks(prev => prev.filter(b => b.id !== id))
  }

  const statusClass = (s: string) => `status status-${s.toLowerCase()}`

  return (
    <>
      <div className="page-header">
        <h2>{t('dashboard.title')}</h2>
        <button className="btn-sm" onClick={() => setShowForm(v => !v)}>{showForm ? `✕ ${t('common.cancel')}` : `+ ${t('dashboard.newBook')}`}</button>
      </div>

      {showForm && (
        <form className="card settings-form" style={{ marginBottom: '1.5rem' }} onSubmit={handleCreate}>
          <h2>{t('dashboard.newBook')}</h2>
          <label>{t('book.title')}<input value={form.title} onChange={e => setForm(f => ({ ...f, title: e.target.value }))} required autoFocus /></label>
          <ModeField value={form.mode} onChange={mode => setForm(f => ({ ...f, mode }))} />
          <label>{t('book.genre')}<input value={form.genre} onChange={e => setForm(f => ({ ...f, genre: e.target.value }))} placeholder={t('book.genrePlaceholder')} />
            <span className="hint">{t('book.genreHint')}</span>
          </label>
          <label>
            {t('dashboard.baseBook')}
            <select
              value={baseBookId ?? ''}
              onChange={e => setBaseBookId(e.target.value ? Number(e.target.value) : undefined)}
            >
              <option value="">— {t('common.none')} —</option>
              {books.map(b => (
                <option key={b.id} value={b.id}>{b.title}</option>
              ))}
            </select>
            <span className="hint">{t('dashboard.baseBookHint')}</span>
          </label>
          {baseBookId !== undefined && (
            <label className="checkbox-label">
              <input type="checkbox" checked={carryOver} onChange={e => setCarryOver(e.target.checked)} /> {t('dashboard.carryOver')}
            </label>
          )}
          {baseBookId === undefined && <BookLanguageField value={form.language} onChange={language => setForm(f => ({ ...f, language }))} />}
          {form.mode === 'Autonomous' && (
            <label>{t('book.targetSections')}<input type="number" min={1} max={100} value={form.targetChapterCount} onChange={e => setForm(f => ({ ...f, targetChapterCount: +e.target.value }))} /></label>
          )}
          <label>{t('book.premise')}<textarea rows={4} value={form.premise} onChange={e => setForm(f => ({ ...f, premise: e.target.value }))} required /></label>
          <div className="actions">
            <button type="submit">{t('dashboard.create')}</button>
            <button type="button" className="btn-ghost" onClick={() => setShowForm(false)}>{t('common.cancel')}</button>
          </div>
        </form>
      )}

      <div className="book-list">
        {books.map(b => (
          <div key={b.id} className="book-list-card">
            <div className="book-list-card-left">
              <h3 onClick={() => navigate(`/books/${b.id}`)}>{b.title}</h3>
              <div className="blc-meta">
                {b.genre && <span className="blc-genre">{b.genre}</span>}
                {b.language && <span className="blc-lang">{b.language}</span>}
                <span className={statusClass(b.status)}>{enumLabel(t, 'bookStatus', b.status)}</span>
              </div>
              {b.premise && <p className="blc-premise">{b.premise}</p>}
              {b.baseBookId && (
                <p className="blc-lineage">↪ {t('dashboard.basedOn', { title: books.find(x => x.id === b.baseBookId)?.title ?? t('dashboard.bookNumber', { id: b.baseBookId }) })}</p>
              )}
            </div>
            <div className="book-list-card-right">
              <span className="blc-chapters">{b.mode === 'Interactive' ? `✍ ${t('mode.interactive')}` : t('dashboard.chapters', { count: b.targetChapterCount })}</span>
              <button onClick={() => navigate(`/books/${b.id}`)}>{t('common.open')} →</button>
              <button className="btn-icon btn-danger" title={t('common.delete')} onClick={() => handleDelete(b.id)}>✕</button>
            </div>
          </div>
        ))}
        {books.length === 0 && !showForm && (
          <p className="empty"><Rich k="dashboard.empty" /></p>
        )}
      </div>
    </>
  )
}
