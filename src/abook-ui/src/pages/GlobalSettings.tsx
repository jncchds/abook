import { useEffect, useState, useRef } from 'react'
import { Link } from 'react-router-dom'
import type { LlmPreset } from '../api'
import { getPresets, getDefaultPreset, setDefaultPreset, getApiToken, regenerateApiToken, updateProfile, authFetch } from '../api'
import { PROVIDER_LABELS } from '../config/providers'
import { useNotifications } from '../hooks/useNotifications'
import CopyBlock from '../components/CopyBlock'
import TelegramAccountCard from '../components/TelegramAccountCard'
import { useAuth } from '../hooks/useAuth'
import LanguagePicker from '../components/LanguagePicker'
import { useT } from '../i18n'

export default function GlobalSettings() {
  // The address this browser reaches abook at — what an MCP client on the same network uses.
  const mcpUrl = `${window.location.origin}/mcp`
  const { user, setUser } = useAuth()
  const t = useT()
  const { supported: notifSupported, permission, enabled: notifEnabled, setEnabled: setNotifEnabled } = useNotifications()
  const [pullModel, setPullModel] = useState('')
  const [pullStatus, setPullStatus] = useState('')

  const nameOf = (u: typeof user) => u?.displayName ?? u?.username ?? ''
  const [displayName, setDisplayName] = useState(() => nameOf(user))
  const [profileSaved, setProfileSaved] = useState(false)
  const [profileError, setProfileError] = useState('')
  // A changed user (signed in, profile reloaded) resets the field.
  const [nameFor, setNameFor] = useState(user)
  if (user !== nameFor) {
    setNameFor(user)
    setDisplayName(nameOf(user))
  }
  const abortRef = useRef<AbortController | null>(null)

  const [presets, setPresets] = useState<LlmPreset[]>([])
  const [defaultPresetId, setDefaultPresetId] = useState<number | null>(null)
  const [defaultSaved, setDefaultSaved] = useState(false)
  const [defaultError, setDefaultError] = useState('')
  const defaultPreset = presets.find(p => p.id === defaultPresetId)

  const [mcpToken, setMcpToken] = useState<string | null>(null)
  const [mcpTokenVisible, setMcpTokenVisible] = useState(false)
  const [mcpTokenCopied, setMcpTokenCopied] = useState(false)
  const [mcpTokenRegenConfirm, setMcpTokenRegenConfirm] = useState(false)
  // The token goes into the copyable configs only while it is shown on screen.
  const mcpConfigToken = mcpTokenVisible && mcpToken ? mcpToken : 'YOUR_TOKEN'

  useEffect(() => {
    getPresets().then(r => setPresets(r.data)).catch(err => console.error('Failed to load presets', err))
    getDefaultPreset().then(r => setDefaultPresetId(r.data.presetId)).catch(err => console.error('Failed to load default preset', err))
    getApiToken().then(r => setMcpToken(r.data.token)).catch(err => console.error('Failed to load MCP token', err))
  }, [])

  const handleDefaultChange = async (id: number) => {
    setDefaultError('')
    try {
      await setDefaultPreset(id)
      setDefaultPresetId(id)
      setDefaultSaved(true)
      setTimeout(() => setDefaultSaved(false), 2000)
    } catch {
      setDefaultError(t('settings.defaultFailed'))
    }
  }

  const handleRegenMcpToken = async () => {
    const r = await regenerateApiToken()
    setMcpToken(r.data.token)
    setMcpTokenVisible(true)
    setMcpTokenRegenConfirm(false)
  }

  const handlePull = async () => {
    if (!pullModel.trim()) return
    abortRef.current = new AbortController()
    setPullStatus(t('settings.pullConnecting'))
    try {
      const resp = await authFetch('/api/ollama/pull', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ model: pullModel.trim() }),
        signal: abortRef.current.signal,
      })
      if (!resp.ok) throw new Error(`HTTP ${resp.status}`)
      if (!resp.body) { setPullStatus(t('settings.pullNoStream')); return }
      const reader = resp.body.getReader()
      const dec = new TextDecoder()
      let buf = ''
      let error = ''
      while (true) {
        const { done, value } = await reader.read()
        if (done) break
        buf += dec.decode(value, { stream: true })
        const lines = buf.split('\n')
        buf = lines.pop() ?? ''
        for (const line of lines) {
          if (!line.startsWith('data: ')) continue
          try {
            const obj = JSON.parse(line.slice(6))
            if (obj.error) { error = obj.error; continue }
            const status = obj.status ?? ''
            const total = obj.total ? ` (${Math.round((obj.completed ?? 0) / obj.total * 100)}%)` : ''
            setPullStatus(status + total)
          } catch { /* skip malformed */ }
        }
      }
      setPullStatus(error ? t('settings.pullError', { message: error }) : t('settings.pullDone'))
    } catch (err) {
      if ((err as Error).name !== 'AbortError') setPullStatus(t('settings.pullError', { message: (err as Error).message }))
    }
  }

  const handleSaveProfile = async (e: React.FormEvent) => {
    e.preventDefault()
    setProfileError('')
    try {
      const r = await updateProfile(displayName)
      setUser(prev => prev ? { ...prev, displayName: r.data.displayName } : prev)
      setProfileSaved(true)
      setTimeout(() => setProfileSaved(false), 2000)
    } catch {
      setProfileError(t('settings.profileFailed'))
    }
  }

  return (
    <>
      <div className="page-header"><h2>{t('nav.settings')}</h2></div>

      <section className="settings-section">
        <h2>{t('language.label')}</h2>
        <div className="card settings-form"><LanguagePicker /></div>
      </section>

      {/* Profile */}
      <section className="settings-section">
        <h2>{t('settings.profile')}</h2>
        <form className="card settings-form" onSubmit={handleSaveProfile}>
          <label>
            {t('settings.displayName')}
            <input
              value={displayName}
              onChange={e => setDisplayName(e.target.value)}
              maxLength={100}
              placeholder={user?.username ?? ''}
            />
            <span className="hint">{t('settings.displayNameHint')}</span>
          </label>
          <div className="actions">
            <button type="submit">{t('settings.saveProfile')}</button>
            {profileSaved && <span style={{ color: 'var(--success)', fontSize: '0.85rem' }}>{t('common.saved')}</span>}
            {profileError && <span style={{ color: 'var(--danger)', fontSize: '0.85rem' }}>{profileError}</span>}
          </div>
        </form>
      </section>

      {/* MCP Access */}
      <section className="settings-section">
        <h2>{t('settings.mcp')}</h2>
        <div className="card settings-form">
          <p style={{ margin: '0 0 0.75rem', color: 'var(--text-secondary)' }}>
            {t('settings.mcpIntro')}
          </p>
          {!mcpToken ? (
            <div>
              <p style={{ color: 'var(--text-secondary)' }}>{t('settings.noToken')}</p>
              <button type="button" className="btn" onClick={handleRegenMcpToken}>{t('settings.generateToken')}</button>
            </div>
          ) : (
            <>
              <label>
                {t('settings.apiToken')}
                <div className="endpoint-row">
                  <input
                    type={mcpTokenVisible ? 'text' : 'password'}
                    readOnly
                    value={mcpToken}
                    style={{ fontFamily: 'monospace' }}
                  />
                  <button type="button" className="btn btn-sm" onClick={() => setMcpTokenVisible(v => !v)}>
                    {mcpTokenVisible ? t('common.hide') : t('common.show')}
                  </button>
                  <button type="button" className="btn btn-sm" onClick={() => {
                    navigator.clipboard.writeText(mcpToken)
                    setMcpTokenCopied(true)
                    setTimeout(() => setMcpTokenCopied(false), 2000)
                  }}>
                    {mcpTokenCopied ? t('common.copied') : t('common.copy')}
                  </button>
                </div>
              </label>
              {!mcpTokenRegenConfirm ? (
                <button type="button" className="btn btn-secondary" onClick={() => setMcpTokenRegenConfirm(true)}>
                  {t('settings.regenerate')}
                </button>
              ) : (
                <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                  <span style={{ color: 'var(--danger)' }}>{t('settings.regenerateWarning')}</span>
                  <button type="button" className="btn btn-danger" onClick={handleRegenMcpToken}>{t('settings.confirmRegenerate')}</button>
                  <button type="button" className="btn btn-secondary" onClick={() => setMcpTokenRegenConfirm(false)}>{t('common.cancel')}</button>
                </div>
              )}
            </>
          )}
          <details style={{ marginTop: '1rem' }}>
            <summary style={{ cursor: 'pointer', fontWeight: 600 }}>{t('settings.howToConnect')}</summary>
            <div style={{ marginTop: '0.75rem', display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
              <div>
                <strong>{t('settings.mcpUrl')}</strong>
                <CopyBlock inline text={mcpUrl} />
              </div>
              <div>
                <strong>Claude Desktop</strong> — {t('settings.addTo')} <code>claude_desktop_config.json</code>:
                <CopyBlock text={`{
  "mcpServers": {
    "abook": {
      "type": "http",
      "url": "${mcpUrl}",
      "headers": {
        "Authorization": "Bearer ${mcpConfigToken}"
      }
    }
  }
}`} />
              </div>
              <div>
                <strong>VS Code / GitHub Copilot</strong> — {t('settings.addTo')} <code>.vscode/mcp.json</code>:
                <CopyBlock text={`{
  "servers": {
    "abook": {
      "type": "http",
      "url": "${mcpUrl}",
      "headers": {
        "Authorization": "Bearer ${mcpConfigToken}"
      }
    }
  }
}`} />
              </div>
            </div>
          </details>
        </div>
      </section>

      <section className="settings-section">
        <h2>Telegram</h2>
        <TelegramAccountCard />
      </section>

      {/* Default preset */}
      <section className="settings-section">
        <h2>{t('settings.defaultPreset')}</h2>
        <div className="card settings-form">
          <p style={{ margin: '0 0 0.75rem', color: 'var(--text-secondary)' }}>
            {t('settings.defaultPresetIntro')}
          </p>
          {presets.length === 0 ? (
            <p className="hint">{t('settings.noPresets')} <Link to="/presets">{t('settings.createPreset')} →</Link></p>
          ) : (
            <label>
              {t('settings.defaultPresetLabel')}
              <select value={defaultPresetId ?? ''} onChange={e => handleDefaultChange(Number(e.target.value))}>
                {defaultPresetId === null && <option value="" disabled>— {t('settings.noDefault')} —</option>}
                {presets.map(p => (
                  <option key={p.id} value={p.id}>{p.name}{p.userId == null ? ` (${t('presets.shared')})` : ''}</option>
                ))}
              </select>
              {defaultPreset && (
                <span className="hint">
                  {PROVIDER_LABELS[defaultPreset.provider as keyof typeof PROVIDER_LABELS] ?? defaultPreset.provider} · {defaultPreset.modelName}
                  {defaultPreset.endpoint ? ` · ${defaultPreset.endpoint}` : ''}
                </span>
              )}
            </label>
          )}
          <div className="actions">
            {defaultSaved && <span className="saved-msg">✓ {t('common.saved')}</span>}
            {defaultError && <span style={{ color: 'var(--danger, red)', fontSize: '0.85em' }}>{defaultError}</span>}
          </div>
          <p style={{ marginTop: '0.5rem' }} className="hint">
            <Link to="/presets">{t('settings.managePresets')} →</Link>
          </p>
        </div>
      </section>

      {/* Ollama model pull */}
      {defaultPreset?.provider === 'Ollama' && (
        <section className="settings-section">
          <h2>{t('settings.pullModel')}</h2>
          <div className="card pull-section">
            <div className="pull-row">
              <input
                placeholder={t('settings.pullPlaceholder')}
                value={pullModel}
                onChange={e => setPullModel(e.target.value)}
              />
              <button type="button" onClick={handlePull} disabled={!pullModel.trim()}>{t('settings.pull')}</button>
            </div>
            {pullStatus && <p className="pull-status">{pullStatus}</p>}
          </div>
        </section>
      )}

      {/* Browser Notifications */}
      <section className="settings-section">
        <h2>{t('settings.notifications')}</h2>
        <div className="card">
          {!notifSupported ? (
            <p className="muted">{t('settings.notificationsUnsupported')}</p>
          ) : (
            <>
              <label className="toggle-row">
                <span>{t('settings.notifyWhen')}</span>
                <input
                  type="checkbox"
                  checked={notifEnabled}
                  onChange={e => setNotifEnabled(e.target.checked)}
                />
              </label>
              <p className="muted" style={{ marginTop: '0.5rem' }}>
                {permission === 'granted' && t('settings.permissionGranted')}
                {permission === 'denied' && t('settings.permissionDenied')}
                {permission === 'default' && t('settings.permissionPrompt')}
              </p>
            </>
          )}
        </div>
      </section>
    </>
  )
}
