import { Fragment, type ReactNode } from 'react'
import ReactMarkdown from 'react-markdown'
import type { Illustration } from '../api'
import { splitParagraphs } from '../utils/paragraphs'

interface Props {
  content: string
  /** The chapter's scene illustrations; each is shown after the paragraph at its paragraphIndex. */
  illustrations?: Illustration[]
  renderFigure: (illustration: Illustration) => ReactNode
  editable?: boolean
  onParagraphEdit?: (index: number, paragraph: string) => void
}

/** Chapter prose with its illustrations placed after the paragraphs they illustrate. */
export default function ChapterContent({ content, illustrations = [], renderFigure, editable = false, onParagraphEdit }: Props) {
  if (illustrations.length === 0) {
    if (!editable) return <ReactMarkdown>{content}</ReactMarkdown>
  }

  const paragraphs = splitParagraphs(content)
  const byParagraph = new Map<number, Illustration[]>()
  for (const ill of illustrations) {
    const index = Math.min(Math.max(ill.paragraphIndex, 0), Math.max(paragraphs.length - 1, 0))
    byParagraph.set(index, [...(byParagraph.get(index) ?? []), ill])
  }

  return (
    <>
      {paragraphs.map((p, i) => (
        <Fragment key={i}>
          {editable && onParagraphEdit ? (
            <div className="chapter-paragraph" role="button" tabIndex={0}
              onClick={() => onParagraphEdit(i, p)}
              onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onParagraphEdit(i, p) } }}>
              <ReactMarkdown>{p}</ReactMarkdown>
            </div>
          ) : <ReactMarkdown>{p}</ReactMarkdown>}
          {byParagraph.get(i)?.map(ill => <Fragment key={ill.id}>{renderFigure(ill)}</Fragment>)}
        </Fragment>
      ))}
    </>
  )
}
