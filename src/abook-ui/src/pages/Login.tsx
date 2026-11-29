import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { authLogin, authRegister, authSetup } from '../api'
import { useT } from '../i18n'
import LanguagePicker from '../components/LanguagePicker'

/** Set after the first sign-in since the switch to token sign-in (v0.3.0), which signed everyone out once. */
const JWT_NOTICE_KEY = 'abook:jwt-signin-notice'

export default function Login() {
  const t = useT()
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState('')
  const [isSetup, setIsSetup] = useState(false)
  const [showJwtNotice] = useState(() => {
    try { return localStorage.getItem(JWT_NOTICE_KEY) !== 'seen' } catch { return false }
  })
  const navigate = useNavigate()

  useEffect(() => {
    authSetup().then(r => setIsSetup(r.data.needsSetup)).catch(() => {})
  }, [])

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    setError('')
    try {
      const fn = isSetup ? authRegister : authLogin
      await fn(username, password) // the session store hands the user to useAuth
      try { localStorage.setItem(JWT_NOTICE_KEY, 'seen') } catch { /* private mode */ }
      navigate('/')
    } catch (err: unknown) {
      const msg = (err as { response?: { data?: { message?: string } } })?.response?.data?.message
      setError(msg ?? t('login.failed'))
    }
  }

  return (
    <div className="login-page">
      <div className="login-card card">
        <h1>ABook</h1>
        <h2>{isSetup ? t('login.createAdmin') : t('login.signIn')}</h2>
        {isSetup && <p className="setup-hint">{t('login.noUsers')}</p>}
        {!isSetup && showJwtNotice && <p className="setup-hint">{t('login.jwtNotice')}</p>}
        <form onSubmit={handleSubmit}>
          <label>
            {t('login.username')}
            <input value={username} onChange={e => setUsername(e.target.value)} required autoFocus />
          </label>
          <label>
            {t('login.password')}
            <input type="password" value={password} onChange={e => setPassword(e.target.value)} required />
          </label>
          {error && <p className="error-msg">{error}</p>}
          <button type="submit">{isSetup ? t('login.createAccount') : t('login.signIn')}</button>
        </form>
        <LanguagePicker compact />
      </div>
    </div>
  )
}
