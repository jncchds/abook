import { useEffect, useState } from 'react'
import { getStoryChanges } from '../api'
import type { StoryChange } from '../api'

/** The book's character and location changes, loaded once per page and shared by its cards. */
export function useStoryChanges(bookId: number | undefined) {
  const [changes, setChanges] = useState<StoryChange[]>([])
  useEffect(() => {
    if (bookId == null) return
    const ctrl = new AbortController()
    getStoryChanges(bookId, ctrl.signal).then(r => setChanges(r.data)).catch(() => { /* aborted or failed: none shown */ })
    return () => ctrl.abort()
  }, [bookId])
  return [changes, setChanges] as const
}
