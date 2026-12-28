/**
 * Splits chapter markdown into paragraphs — maximal runs of non-blank lines. Must match the server's
 * ParagraphAnchors.Split, which resolves each illustration's paragraphIndex against the same split.
 */
export function splitParagraphs(markdown: string | null | undefined): string[] {
  if (!markdown) return []
  const result: string[] = []
  let current: string[] = []
  for (const raw of markdown.split('\n')) {
    const line = raw.replace(/\r$/, '')
    if (line.trim() === '') {
      if (current.length > 0) { result.push(current.join('\n')); current = [] }
      continue
    }
    current.push(line)
  }
  if (current.length > 0) result.push(current.join('\n'))
  return result
}

/**
 * The exact-match patch that turns one paragraph into `text`: `old` occurs once in `content`, widened with the
 * paragraphs around it when the same paragraph is there more than once. `original` is the paragraph as it was when the
 * edit began; null when it is gone or can no longer be told apart, because the chapter changed meanwhile.
 */
export function paragraphPatch(content: string, index: number, original: string, text: string): { old: string; replacement: string } | null {
  const spans: { start: number; end: number }[] = []
  let at = 0, open = false
  for (const raw of content.split('\n')) {
    const line = raw.replace(/\r$/, '')
    if (line.trim() === '') open = false
    else if (open) spans[spans.length - 1].end = at + line.length
    else { spans.push({ start: at, end: at + line.length }); open = true }
    at += raw.length + 1
  }
  const paragraphs = splitParagraphs(content)
  if (paragraphs[index] !== original) {
    index = paragraphs.indexOf(original)
    if (index < 0 || paragraphs.lastIndexOf(original) !== index) return null
  }
  const { start, end } = spans[index]
  const once = (s: string) => content.indexOf(s) === content.lastIndexOf(s)
  let from = index, to = index
  while (!once(content.slice(spans[from].start, spans[to].end))) {
    if (from > 0) from--
    if (to < spans.length - 1) to++
  }
  const [a, b] = [spans[from].start, spans[to].end]
  const typed = content.includes('\r\n') ? text.replace(/\r?\n/g, '\r\n') : text
  return { old: content.slice(a, b), replacement: content.slice(a, start) + typed + content.slice(end, b) }
}
