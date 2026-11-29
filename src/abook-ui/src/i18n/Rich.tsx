import { cloneElement, Fragment, type ReactElement, type ReactNode } from 'react'
import { useT, type TKey, type TParams } from './core'

/**
 * A translated text with markup: `<b>…</b>`, `<code>…</code>` or any tag named in `tags` becomes that element
 * (with the tag's content as its children); `{name}` placeholders take strings or elements from `params`.
 * Tags do not nest. Example: <Rich k="chat.switchMode" tags={{ link: <Link to="…" /> }} />
 */
export default function Rich({ k, params, tags }: { k: TKey; params?: Record<string, ReactNode>; tags?: Record<string, ReactElement> }) {
  const t = useT()
  const plain: TParams = {}
  for (const [name, value] of Object.entries(params ?? {}))
    if (typeof value === 'string' || typeof value === 'number') plain[name] = value
  const text = t(k, plain)
  const all: Record<string, ReactElement> = { b: <b />, i: <i />, em: <em />, code: <code />, strong: <strong />, ...tags }
  const parts: ReactNode[] = []
  const re = /<(\w+)>([\s\S]*?)<\/\1>|\{(\w+)\}/g
  let last = 0
  for (let m = re.exec(text); m; m = re.exec(text)) {
    parts.push(text.slice(last, m.index))
    if (m[1]) parts.push(all[m[1]] ? cloneElement(all[m[1]], { key: parts.length }, m[2]) : m[2])
    else parts.push(<Fragment key={parts.length}>{params?.[m[3]] ?? m[0]}</Fragment>)
    last = m.index + m[0].length
  }
  parts.push(text.slice(last))
  return <>{parts}</>
}
