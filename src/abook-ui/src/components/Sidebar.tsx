import { useState } from 'react'
import { useTheme, type Theme } from '../hooks/useTheme'
import { useT } from '../i18n'

interface SidebarProps {
  hasPendingQuestion?: boolean
  children: React.ReactNode
  bottomChildren?: React.ReactNode
}

export default function Sidebar({ hasPendingQuestion, children, bottomChildren }: SidebarProps) {
  // No saved choice yet: start collapsed on phones, where the expanded sidebar would cover the page.
  const [collapsed, setCollapsed] = useState(() => {
    const saved = localStorage.getItem('sidebarCollapsed')
    return saved !== null ? saved === 'true' : window.matchMedia('(max-width: 767px)').matches
  })
  const { theme, setTheme } = useTheme()
  const t = useT()

  const toggle = () => {
    const next = !collapsed
    setCollapsed(next)
    localStorage.setItem('sidebarCollapsed', String(next))
  }

  const nextTheme: Theme = theme === 'light' ? 'dark' : theme === 'dark' ? 'system' : 'light'
  const themeIcon = theme === 'light' ? '☀' : theme === 'dark' ? '🌙' : '⬡'
  const themeLabel = t('app.theme', { theme: t(`app.themes.${theme}`) })

  return (
    <aside className={`app-sidebar ${collapsed ? 'collapsed' : 'expanded'}`}>
      <div className="sidebar-fixed-top">
        <button
          className="sidebar-btn sidebar-toggle-btn"
          onClick={toggle}
          title={collapsed ? t('app.expandSidebar') : t('app.collapseSidebar')}
        >
          <span className="s-icon">☰</span>
          {!collapsed && (
            <>
              <span className="s-label">ABook</span>
              <a
                href="https://github.com/jncchds/abook"
                target="_blank"
                rel="noopener noreferrer"
                className="version-pill"
                onClick={e => e.stopPropagation()}
              >v{__APP_VERSION__}</a>
              <span className="beta-badge">{t('app.alpha')}</span>
            </>
          )}
          {hasPendingQuestion && <span className="s-pending-dot" title={t('app.agentWaiting')} />}
        </button>
      </div>

      <div className="sidebar-scroll">
        {children}
      </div>

      <div className="sidebar-fixed-bottom">
        {bottomChildren}
        <button
          className="sidebar-btn"
          onClick={() => setTheme(nextTheme)}
          title={themeLabel}
        >
          <span className="s-icon">{themeIcon}</span>
          <span className="s-label">{themeLabel}</span>
        </button>
      </div>
    </aside>
  )
}

interface SidebarBtnProps {
  icon: string
  label: string
  onClick?: () => void
  active?: boolean
  disabled?: boolean
  dot?: boolean
  dotColor?: string
  title?: string
  className?: string
  hideWhenCollapsed?: boolean
}

export function SidebarBtn({ icon, label, onClick, active, disabled, dot, dotColor, title, className = '', hideWhenCollapsed }: SidebarBtnProps) {
  return (
    <button
      className={`sidebar-btn${active ? ' active' : ''}${hideWhenCollapsed ? ' hide-when-collapsed' : ''}${className ? ' ' + className : ''}`}
      onClick={onClick}
      disabled={disabled}
      title={title ?? label}
    >
      <span className="s-icon">{icon}</span>
      <span className="s-label">{label}</span>
      {dot && <span className="s-dot" style={dotColor ? { background: dotColor } : undefined} />}
    </button>
  )
}

export function SidebarDivider() {
  return <div className="sidebar-divider" />
}

export function SidebarSection({ title, hideWhenCollapsed }: { title: string; hideWhenCollapsed?: boolean }) {
  return <div className={`sidebar-section-title${hideWhenCollapsed ? ' hide-when-collapsed' : ''}`}><span className="s-label">{title}</span></div>
}
