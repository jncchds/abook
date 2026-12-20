import { useCallback, useEffect, useState } from 'react'
import type { TelegramAccountState, TelegramFileFormat } from '../api'
import { createTelegramAccountCode, getTelegramAccount, setTelegramFileFormat, unlinkTelegramAccount } from '../api'
import { copyText } from '../utils/clipboard'
import CopyField from './CopyField'
import FileFormatSelect from './FileFormatSelect'
import { Rich, formatDate, formatTime, useT } from '../i18n'

function errorText(err: unknown, fallback: string): string {
  const data = (err as { response?: { data?: { message?: string } } })?.response?.data
  return data?.message ?? fallback
}

/**
 * Links the signed-in user to a Telegram account. Linked, the private chat with the bot manages the user's books
 * (/newbook, /books, /book), and the user has full rights on their books in any connected chat.
 */
export default function TelegramAccountCard() {
  const t = useT()
  const [state, setState] = useState<TelegramAccountState | null>(null)
  const [link, setLink] = useState<{ link: string | null; command: string; expiresAt: string } | null>(null)
  const [copied, setCopied] = useState<string | null>(null)
  const [error, setError] = useState('')

  const load = useCallback(() => {
    getTelegramAccount()
      .then(r => {
        setState(r.data)
        if (r.data.linked) setLink(null)
      })
      .catch(err => setError(errorText(err, t('telegramAccount.loadFailed'))))
  }, [t])

  useEffect(() => { load() }, [load])

  // While a link is out, look for the account being linked.
  useEffect(() => {
    if (!link) return
    const timer = setInterval(load, 4000)
    const expiry = setTimeout(() => setLink(null), Math.max(0, Date.parse(link.expiresAt) - Date.now()))
    return () => { clearInterval(timer); clearTimeout(expiry) }
  }, [link, load])

  const makeLink = async () => {
    setError('')
    try { setLink((await createTelegramAccountCode()).data) } catch (err) { setError(errorText(err, t('telegramAccount.linkFailed'))) }
  }

  const unlink = async () => {
    if (!confirm(t('telegramAccount.unlinkConfirm'))) return
    try { await unlinkTelegramAccount(); load() } catch (err) { setError(errorText(err, t('telegramAccount.unlinkFailed'))) }
  }

  const changeFormat = async (fileFormat: TelegramFileFormat) => {
    setError('')
    try {
      const r = await setTelegramFileFormat(fileFormat)
      setState(s => s && { ...s, fileFormat: r.data.fileFormat })
    } catch (err) { setError(errorText(err, t('telegram.saveFailed'))) }
  }

  const copy = async (key: string, text: string) => {
    if (await copyText(text)) {
      setCopied(key)
      setTimeout(() => setCopied(c => (c === key ? null : c)), 1500)
    }
  }

  if (!state) return <div className="card settings-form">{error ? <p className="error-msg">{error}</p> : <p className="hint">{t('common.loading')}</p>}</div>
  if (!state.enabled) {
    return (
      <div className="card settings-form">
        <p className="hint"><Rich k="telegram.botOff" /></p>
      </div>
    )
  }

  return (
    <div className="card settings-form telegram-card">
      <p className="hint">
        <Rich k="telegramAccount.intro" params={{ bot: state.botUsername
          ? <> (<a href={`https://t.me/${state.botUsername}`} target="_blank" rel="noreferrer">@{state.botUsername}</a>)</> : '' }} />
      </p>
      {state.problem && <p className="error-msg" role="alert">{state.problem}</p>}
      {error && <p className="error-msg" role="alert">{error}</p>}

      {state.linked ? (
        <>
          <p>✅ <Rich k="telegramAccount.linkedTo" params={{ user: <b>{state.linked.username ?? t('telegramAccount.anAccount')}</b> }} />
            {state.linked.linkedAt && <span className="hint"> {t('telegramAccount.since', { date: formatDate(state.linked.linkedAt) })}</span>}</p>
          <div className="actions">
            <button type="button" className="delete-btn btn-sm" onClick={() => void unlink()}>{t('telegramAccount.unlink')}</button>
          </div>
        </>
      ) : link ? (
        <div className="telegram-code">
          <p>{t('telegramAccount.oneTimeLink', { time: formatTime(link.expiresAt) })}</p>
          {link.link && <CopyField label={t('telegramAccount.link')} value={link.link} open={link.link} copied={copied === 'link'} onCopy={() => void copy('link', link.link!)} />}
          <CopyField label={t('telegramAccount.orSend')} value={link.command} copied={copied === 'command'} onCopy={() => void copy('command', link.command)} />
        </div>
      ) : (
        <div className="actions">
          <button type="button" onClick={() => void makeLink()} disabled={!state.ready}>🔗 {t('telegramAccount.linkAccount')}</button>
        </div>
      )}
      <label>
        {t('telegramAccount.fileFormat')}
        <FileFormatSelect value={state.fileFormat} onChange={f => void changeFormat(f)} />
        <span className="hint">{t('telegramAccount.fileFormatHint')}</span>
      </label>
    </div>
  )
}
