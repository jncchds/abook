import { useCallback, useEffect, useRef, useState } from 'react'
import type { TelegramAccessLevel, TelegramBinding, TelegramCode, TelegramFileFormat, TelegramState } from '../api'
import { createTelegramCode, getTelegram, revokeTelegramBinding, updateTelegramBinding } from '../api'
import ToggleField from './ToggleField'
import FileFormatSelect from './FileFormatSelect'
import { copyText } from '../utils/clipboard'
import CopyField from './CopyField'
import { Rich, formatDate, formatTime, useT } from '../i18n'

const LEVELS: TelegramAccessLevel[] = ['Read', 'Participate', 'Control']

const CHAT_ICONS: Record<TelegramBinding['chatType'], string> = {
  private: '👤', group: '👥', supergroup: '👥', channel: '📣',
}

function errorText(err: unknown, fallback: string): string {
  const data = (err as { response?: { data?: { message?: string } } })?.response?.data
  return data?.message ?? fallback
}

/**
 * The book's Telegram connections: make a one-time code to bind a chat or topic, then manage what the people there
 * may do. Access is the chat itself — nobody signs in on the Telegram side.
 */
export default function TelegramCard({ bookId }: { bookId: number }) {
  const t = useT()
  const [state, setState] = useState<TelegramState | null>(null)
  const [level, setLevel] = useState<TelegramAccessLevel>('Participate')
  // Null until picked: the user's default.
  const [format, setFormat] = useState<TelegramFileFormat | null>(null)
  const [code, setCode] = useState<TelegramCode | null>(null)
  const [error, setError] = useState('')
  const [copied, setCopied] = useState<string | null>(null)

  // The bindings that existed when the code was made: a new one means the code was used.
  const codeBaseline = useRef<Set<number> | null>(null)

  const load = useCallback(() => {
    getTelegram(bookId)
      .then(r => {
        setState(r.data)
        const baseline = codeBaseline.current
        if (baseline && r.data.bindings.some(b => !baseline.has(b.id))) {
          codeBaseline.current = null
          setCode(null)
        }
      })
      .catch(err => setError(errorText(err, t('telegram.loadFailed'))))
  }, [bookId, t])

  useEffect(() => { load() }, [load])

  // While a code is out, look for the new binding every few seconds.
  useEffect(() => {
    if (!code) return
    const timer = setInterval(load, 4000)
    const expires = Date.parse(code.expiresAt) - Date.now()
    const expiry = setTimeout(() => { codeBaseline.current = null; setCode(null) }, Math.max(0, expires))
    return () => { clearInterval(timer); clearTimeout(expiry) }
  }, [code, load])

  const makeCode = async () => {
    setError('')
    try {
      const r = await createTelegramCode(bookId, level, format ?? state?.defaultFileFormat ?? 'html')
      codeBaseline.current = new Set((state?.bindings ?? []).map(b => b.id))
      setCode(r.data)
      setCopied(null)
    } catch (err) {
      setError(errorText(err, t('telegram.codeFailed')))
    }
  }

  const update = async (binding: TelegramBinding, patch: Parameters<typeof updateTelegramBinding>[2]) => {
    setError('')
    try {
      const r = await updateTelegramBinding(bookId, binding.id, patch)
      setState(s => s && { ...s, bindings: s.bindings.map(b => (b.id === binding.id ? r.data : b)) })
    } catch (err) {
      setError(errorText(err, t('telegram.saveFailed')))
    }
  }

  const revoke = async (binding: TelegramBinding) => {
    if (!confirm(t('telegram.disconnectConfirm', { chat: binding.chatTitle }))) return
    setError('')
    try {
      await revokeTelegramBinding(bookId, binding.id)
      setState(s => s && { ...s, bindings: s.bindings.filter(b => b.id !== binding.id) })
    } catch (err) {
      setError(errorText(err, t('telegram.disconnectFailed')))
    }
  }

  /** Copies and marks which field was copied for a moment. */
  const copy = async (key: string, text: string) => {
    if (await copyText(text)) {
      setCopied(key)
      setTimeout(() => setCopied(c => (c === key ? null : c)), 1500)
    }
  }

  if (!state) {
    return <div className="card settings-form">{error ? <p className="error-msg">{error}</p> : <p className="hint">{t('common.loading')}</p>}</div>
  }

  if (!state.enabled) {
    return (
      <div className="card settings-form">
        <p className="hint"><Rich k="telegram.botOffHowTo" /></p>
      </div>
    )
  }

  return (
    <div className="card settings-form telegram-card">
      <p className="hint">
        <Rich k="telegram.intro" />
        {state.botUsername && <> {t('telegram.bot')}: <a href={`https://t.me/${state.botUsername}`} target="_blank" rel="noreferrer">@{state.botUsername}</a>.</>}
      </p>
      {state.problem && <p className="error-msg" role="alert">{state.problem}</p>}
      {error && <p className="error-msg" role="alert">{error}</p>}

      <div className="telegram-connect">
        <label>
          {t('telegram.newChatAccess')}
          <select value={level} onChange={e => setLevel(e.target.value as TelegramAccessLevel)}>
            {LEVELS.map(l => <option key={l} value={l}>{t(`telegram.level.${l}`)} — {t(`telegram.levelHint.${l}`)}</option>)}
          </select>
        </label>
        <label>
          {t('telegram.files')}
          <FileFormatSelect value={format ?? state.defaultFileFormat} onChange={setFormat} />
          <span className="hint">{t('telegram.filesHint')}</span>
        </label>
        {level === 'Control' && (
          <p className="hint telegram-warning">
            ⚠️ {t('telegram.controlWarning')}
          </p>
        )}
        <div className="actions">
          <button type="button" onClick={() => void makeCode()} disabled={!state.ready}>🔗 {t('telegram.connect')}</button>
          <button type="button" className="btn-secondary" onClick={load}>{t('telegram.refresh')}</button>
        </div>
        {!state.ready && <p className="hint">{t('telegram.starting')}</p>}
      </div>

      {code && (
        <div className="telegram-code">
          <p>{t('telegram.oneTimeCode', { time: formatTime(code.expiresAt) })}</p>
          {code.privateLink && (
            <CopyField label={t('telegram.privateChat')} value={code.privateLink} copied={copied === 'private'} onCopy={() => void copy('private', code.privateLink!)}
              open={code.privateLink}
              hint={t('telegram.privateChatHint')} />
          )}
          {code.groupLink && (
            <CopyField label={t('telegram.group')} value={code.groupLink} copied={copied === 'group'} onCopy={() => void copy('group', code.groupLink!)}
              open={code.groupLink} hint={t('telegram.groupHint')} />
          )}
          <CopyField label={t('telegram.topic')} value={code.bindCommand} copied={copied === 'command'} onCopy={() => void copy('command', code.bindCommand)}
            hint={t('telegram.topicHint')} />
          <CopyField label={t('telegram.code')} value={code.code} copied={copied === 'code'} onCopy={() => void copy('code', code.code)} />
          <p className="hint">{t('telegram.privacyHint')}</p>
        </div>
      )}

      {state.bindings.length === 0
        ? <p className="hint">{t('telegram.noChats')}</p>
        : (
          <div className="telegram-bindings">
            {state.bindings.map(b => (
              <div key={b.id} className="telegram-binding">
                <div className="telegram-binding-head">
                  <span>{CHAT_ICONS[b.chatType]} <b>{b.chatTitle}</b>{b.isTopic ? ` (${t('telegram.topicTag')})` : ''}</span>
                  <span className="hint">{t('telegramAccount.since', { date: formatDate(b.createdAt) })}</span>
                </div>
                <div className="telegram-binding-fields">
                  <label>
                    {t('telegram.access')}
                    <select value={b.level} disabled={b.chatType === 'channel'}
                      onChange={e => void update(b, { level: e.target.value as TelegramAccessLevel })}>
                      {LEVELS.map(l => <option key={l} value={l}>{t(`telegram.level.${l}`)}</option>)}
                    </select>
                  </label>
                  <label>
                    {t('telegram.files')}
                    <FileFormatSelect value={b.fileFormat} onChange={fileFormat => void update(b, { fileFormat })} />
                  </label>
                </div>
                {b.level === 'Control' && b.chatType !== 'private' && b.chatType !== 'channel' && (
                  <ToggleField checked={b.controlAdminsOnly} onChange={v => void update(b, { controlAdminsOnly: v })}
                    label={t('telegram.adminsOnly')}
                    hint={t('telegram.adminsOnlyHint')} />
                )}
                {b.chatType === 'private' && (
                  <ToggleField checked={b.liveDrafts} onChange={v => void update(b, { liveDrafts: v })}
                    label={t('telegram.liveDrafts')}
                    hint={t('telegram.liveDraftsHint')} />
                )}
                <div className="actions">
                  <button type="button" className="delete-btn btn-sm" onClick={() => void revoke(b)}>{t('telegram.disconnect')}</button>
                </div>
              </div>
            ))}
          </div>
        )}
    </div>
  )
}
