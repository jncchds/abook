import { Suspense, useEffect, useState } from 'react'
import { useNavigate, useLocation, Outlet } from 'react-router-dom'
import type { Book } from '../api'
import { getBooks, authLogout } from '../api'
import { useAuth } from '../hooks/useAuth'
import Sidebar, { SidebarBtn, SidebarDivider, SidebarSection } from '../components/Sidebar'
import ServerWarnings from '../components/ServerWarnings'
import { useT } from '../i18n'

export default function BookListLayout() {
  const [books, setBooks] = useState<Book[]>([])
  const navigate = useNavigate()
  const location = useLocation()
  const { user, setUser } = useAuth()
  const t = useT()

  useEffect(() => {
    getBooks().then(r => setBooks(r.data)).catch(console.error)
  }, [])

  const handleLogout = async () => {
    await authLogout()
    setUser(null)
    navigate('/login')
  }

  return (
    <div className="app-layout">
      <Sidebar bottomChildren={
        <SidebarBtn icon="🚪" label={t('nav.signOut', { user: user?.username ?? '…' })} onClick={handleLogout} />
      }>
        <SidebarBtn icon="📖" label={t('nav.books')} active={location.pathname === '/'} onClick={() => navigate('/')} />
        {user?.isAdmin && <SidebarBtn icon="👥" label={t('nav.users')} active={location.pathname === '/admin/users'} onClick={() => navigate('/admin/users')} />}
        <SidebarBtn icon="🔑" label={t('nav.presets')} active={location.pathname === '/presets'} onClick={() => navigate('/presets')} />
        <SidebarBtn icon="⚙" label={t('nav.settings')} active={location.pathname === '/settings'} onClick={() => navigate('/settings')} />
        <SidebarBtn icon="📚" label={t('nav.library')} active={location.pathname.startsWith('/library')} onClick={() => navigate('/library')} />
        <SidebarDivider />
        <SidebarSection title={t('nav.books')} hideWhenCollapsed />
        <div className="sidebar-book-list">
          {books.map(b => (
            <button
              key={b.id}
              className="sidebar-book-entry"
              onClick={() => navigate(`/books/${b.id}`)}
              title={b.title}
            >
              <span className="s-be-icon">📖</span>
              <span className="s-be-content">
                <span className="s-be-title">{b.title}</span>
                <span className="s-be-premise">{b.premise.slice(0, 60)}{b.premise.length > 60 ? '…' : ''}</span>
              </span>
            </button>
          ))}
          {books.length === 0 && <p style={{ padding: '0.5rem', fontSize: '0.8rem', color: 'var(--text-muted)' }}>{t('nav.noBooks')}</p>}
        </div>
      </Sidebar>
      <main className="app-main">
        <ServerWarnings />
        <Suspense fallback={<div className="loading">{t('common.loading')}</div>}><Outlet context={{ books, setBooks }} /></Suspense>
      </main>
    </div>
  )
}
