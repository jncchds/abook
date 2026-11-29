import { useEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useT } from '../i18n'

/** One entry of an {@link ActionMenu}. Falsy entries are skipped, so items can be listed with `cond && {...}`. */
export interface MenuItem {
  label: string
  onClick: () => void
  title?: string
  danger?: boolean
  disabled?: boolean
}

/** Groups of items; a line separates the groups that have any item left. */
export type MenuGroups = (MenuItem | false | null | undefined)[][]

/**
 * The "⋯" button that holds a card's or a page's secondary actions, so only the main one or two stay on screen. A
 * dropdown under the button on wide screens and a sheet from the bottom of the screen on phones; Escape, a tap
 * outside or choosing an item closes it. Renders nothing when no item is left.
 */
export default function ActionMenu({ groups, label = '⋯', title: titleProp, className = 'btn-sm btn-ghost' }: {
  groups: MenuGroups
  label?: string
  title?: string
  className?: string
}) {
  const t = useT()
  const title = titleProp ?? t('common.moreActions')
  const [open, setOpen] = useState(false)
  const [pos, setPos] = useState<{ top: number; right: number } | null>(null)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const menuRef = useRef<HTMLDivElement>(null)
  const shown = groups.map(g => g.filter((i): i is MenuItem => !!i)).filter(g => g.length > 0)

  const toggle = () => {
    if (!open && buttonRef.current) {
      const r = buttonRef.current.getBoundingClientRect()
      setPos({ top: r.bottom + 4, right: Math.max(8, window.innerWidth - r.right) })
    }
    setOpen(o => !o)
  }

  useEffect(() => {
    if (!open) return
    const close = (e: Event) => {
      if (e instanceof KeyboardEvent && e.key !== 'Escape') return
      if (e.type === 'pointerdown' && (menuRef.current?.contains(e.target as Node) || buttonRef.current?.contains(e.target as Node))) return
      setOpen(false)
    }
    document.addEventListener('pointerdown', close)
    document.addEventListener('keydown', close)
    window.addEventListener('resize', close)
    // The dropdown is placed under the button once: scrolling the page (not the menu) closes it.
    const onScroll = (e: Event) => { if (!menuRef.current?.contains(e.target as Node)) setOpen(false) }
    window.addEventListener('scroll', onScroll, true)
    return () => {
      document.removeEventListener('pointerdown', close)
      document.removeEventListener('keydown', close)
      window.removeEventListener('resize', close)
      window.removeEventListener('scroll', onScroll, true)
    }
  }, [open])

  if (shown.length === 0) return null
  return (
    <>
      <button ref={buttonRef} type="button" className={`action-menu-trigger ${className}`} title={title} aria-label={title}
        aria-haspopup="menu" aria-expanded={open} onClick={toggle}>{label}</button>
      {open && createPortal(
        <>
          <div className="action-menu-backdrop" />
          <div ref={menuRef} className="action-menu" role="menu" style={pos ? { top: pos.top, right: pos.right } : undefined}>
            {shown.map((group, gi) => (
              <div key={gi} className="action-menu-group">
                {group.map(item => (
                  <button key={item.label} type="button" role="menuitem" title={item.title} disabled={item.disabled}
                    className={`action-menu-item${item.danger ? ' danger' : ''}`}
                    onClick={() => { setOpen(false); item.onClick() }}>
                    {item.label}
                  </button>
                ))}
              </div>
            ))}
          </div>
        </>,
        document.body,
      )}
    </>
  )
}
