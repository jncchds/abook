import { Fragment, useState, type MouseEvent, type ReactNode } from 'react'
import ReactMarkdown from 'react-markdown'
import type { Illustration } from '../api'
import { errorText } from '../hooks/useChapterStructure'
import { useT } from '../i18n'
import { splitParagraphs } from '../utils/paragraphs'

interface Props {
  content: string
  /** The chapter's scene illustrations; each is shown after the paragraph at its paragraphIndex. */
  illustrations?: Illustration[]
  renderFigure: (illustration: Illustration) => ReactNode
  /** Saves one paragraph edited in place (`original` = its text when the edit began); without it the prose is read-only. */
  onParagraphSave?: (index: number, original: string, text: string) => Promise<void>
}

/** Chapter prose with its illustrations placed after the paragraphs they illustrate. Give it the chapter's id as `key`. */
export default function ChapterContent({ content, illustrations = [], renderFigure, onParagraphSave }: Props) {
  const t = useT()
  const [edit, setEdit] = useState<{ index: number; original: string; text: string } | null>(null)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  if (illustrations.length === 0 && !onParagraphSave) return <ReactMarkdown>{content}</ReactMarkdown>

  const paragraphs = splitParagraphs(content)
  const byParagraph = new Map<number, Illustration[]>()
  for (const ill of illustrations) {
    const index = Math.min(Math.max(ill.paragraphIndex, 0), Math.max(paragraphs.length - 1, 0))
    byParagraph.set(index, [...(byParagraph.get(index) ?? []), ill])
  }
  // The chapter may change while a paragraph is open: the editor stays with its paragraph.
  const found = edit ? paragraphs.indexOf(edit.original) : -1
  const editAt = !edit ? -1 : paragraphs[edit.index] === edit.original ? edit.index
    : found >= 0 ? found : Math.min(edit.index, paragraphs.length - 1)

  const close = () => { setEdit(null); setError(null) }
  /** An open paragraph with unsaved changes is not replaced by another one. */
  const open = (index: number) => {
    if (saving || (edit && edit.text !== edit.original)) return
    setError(null)
    setEdit({ index, original: paragraphs[index], text: paragraphs[index] })
  }
  /** Selecting text to copy it, and following a link, are not edits. */
  const click = (e: MouseEvent, index: number) => {
    if (window.getSelection()?.isCollapsed === false || (e.target as Element).closest('a')) return
    open(index)
  }
  const save = async () => {
    if (!edit || !onParagraphSave) return
    setSaving(true)
    setError(null)
    try {
      await onParagraphSave(editAt, edit.original, edit.text)
      setEdit(null)
    } catch (err) {
      setError(err instanceof Error && !('response' in err) ? err.message : errorText(err))
    } finally {
      setSaving(false)
    }
  }

  return (
    <>
      {paragraphs.map((p, i) => (
        <Fragment key={i}>
          {edit && i === editAt ? (
            <div className="chapter-edit-form chapter-paragraph-editor">
              <textarea autoFocus aria-label={t('chapterView.content')} value={edit.text} disabled={saving}
                rows={Math.min(16, Math.max(3, Math.ceil(edit.text.length / 70) + 1))}
                onKeyDown={e => { if (e.key === 'Escape' && edit.text === edit.original) close() }}
                onChange={e => setEdit({ ...edit, text: e.target.value })} />
              {error && <p className="error-msg" role="alert">{error}</p>}
              <div className="chapter-edit-actions">
                <button disabled={saving || edit.text === edit.original} onClick={save}>{saving ? t('common.saving') : t('common.save')}</button>
                <button className="btn-ghost" disabled={saving} onClick={close}>{t('common.cancel')}</button>
              </div>
            </div>
          ) : onParagraphSave ? (
            <div className="chapter-paragraph" role="button" tabIndex={0}
              onClick={e => click(e, i)}
              onKeyDown={e => { if (e.target === e.currentTarget && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); open(i) } }}>
              <ReactMarkdown>{p}</ReactMarkdown>
            </div>
          ) : <ReactMarkdown>{p}</ReactMarkdown>}
          {byParagraph.get(i)?.map(ill => <Fragment key={ill.id}>{renderFigure(ill)}</Fragment>)}
        </Fragment>
      ))}
    </>
  )
}
