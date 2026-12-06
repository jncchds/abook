import { lazy, Suspense } from 'react'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import BookListLayout from './layouts/BookListLayout'
import BookLayout from './layouts/BookLayout'
import LibraryLayout from './layouts/LibraryLayout'
import Dashboard from './pages/Dashboard'
import Login from './pages/Login'
import Library from './pages/Library'
import PublicBookReader, { PublicBookIndex } from './pages/PublicBookReader'
import { AuthProvider, useAuth } from './hooks/useAuth'
import PwaUpdatePrompt from './components/PwaUpdatePrompt'
import ErrorBoundary from './components/ErrorBoundary'
import { I18nProvider, useT } from './i18n'
import { updateLanguage } from './api'

// Pages load when first opened; the layouts, the dashboard, login and the public library come with the app.
const GlobalSettings = lazy(() => import('./pages/GlobalSettings'))
const AdminUsers = lazy(() => import('./pages/AdminUsers'))
const Presets = lazy(() => import('./pages/Presets'))
const Overview = lazy(() => import('./pages/book/Overview'))
const Clarifications = lazy(() => import('./pages/book/Clarifications'))
const StoryBible = lazy(() => import('./pages/book/StoryBible'))
const Characters = lazy(() => import('./pages/book/Characters'))
const PlotThreads = lazy(() => import('./pages/book/PlotThreads'))
const Locations = lazy(() => import('./pages/book/Locations'))
const ChapterView = lazy(() => import('./pages/book/ChapterView'))
const Chapters = lazy(() => import('./pages/book/Chapters'))
const ChatPage = lazy(() => import('./pages/book/ChatPage'))
const BookChat = lazy(() => import('./pages/book/BookChat'))
const TokenStatsPage = lazy(() => import('./pages/book/TokenStatsPage'))
const BookSettings = lazy(() => import('./pages/book/BookSettings'))
const Illustrations = lazy(() => import('./pages/book/Illustrations'))
const Rewind = lazy(() => import('./pages/book/Rewind'))

function Loading() {
  const t = useT()
  return <div className="loading">{t('common.loading')}</div>
}

/** The UI language follows the signed-in user's choice; changing it saves it to their account. */
function LocalizedApp({ children }: { children: React.ReactNode }) {
  const { user, loading, setUser } = useAuth()
  const preference = loading || !user ? undefined : (user.language ?? null)
  const save = (code: string | null) => {
    if (!user) return
    setUser(u => u ? { ...u, language: code } : u)
    updateLanguage(code).catch(console.error)
  }
  return <I18nProvider preference={preference} onPreferenceChange={save}>{children}</I18nProvider>
}

function ProtectedRoutes() {
  const { user, loading } = useAuth()
  if (loading) return <Loading />
  if (!user) return <Navigate to="/library" replace />
  return (
    <Routes>
      <Route element={<BookListLayout />}>
        <Route path="/" element={<Dashboard />} />
        <Route path="/settings" element={<GlobalSettings />} />
        <Route path="/presets" element={<Presets />} />
        <Route path="/admin/users" element={<AdminUsers />} />
      </Route>
      <Route path="/books/:bookId" element={<BookLayout />}>
        <Route path="overview" element={<Overview />} />
        <Route path="clarifications" element={<Clarifications />} />
        <Route path="story-bible" element={<StoryBible />} />
        <Route path="characters" element={<Characters />} />
        <Route path="plot-threads" element={<PlotThreads />} />
        <Route path="locations" element={<Locations />} />
        <Route path="chapters" element={<Chapters />} />
        <Route path="chapters/:chapterId" element={<ChapterView />} />
        <Route path="chat" element={<ChatPage />} />
        <Route path="studio" element={<BookChat />} />
        <Route path="token-stats" element={<TokenStatsPage />} />
        <Route path="rewind" element={<Rewind />} />
        <Route path="illustrations" element={<Illustrations />} />
        <Route path="settings" element={<BookSettings />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}

export default function App() {
  return (
    <BrowserRouter>
      <AuthProvider>
        <LocalizedApp>
        <PwaUpdatePrompt />
        <ErrorBoundary>
          <Suspense fallback={<Loading />}>
          <Routes>
            <Route path="/login" element={<Login />} />
            <Route path="/library" element={<LibraryLayout />}>
              <Route index element={<Library />} />
              <Route path=":bookId" element={<PublicBookIndex />} />
              <Route path=":bookId/chapters/:chapterId" element={<PublicBookReader />} />
            </Route>
            <Route path="/*" element={<ProtectedRoutes />} />
          </Routes>
          </Suspense>
        </ErrorBoundary>
        </LocalizedApp>
      </AuthProvider>
    </BrowserRouter>
  )
}
