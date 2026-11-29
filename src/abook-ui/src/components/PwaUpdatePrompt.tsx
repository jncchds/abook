import { useRegisterSW } from 'virtual:pwa-register/react'
import { useT } from '../i18n'

export default function PwaUpdatePrompt() {
  const t = useT()
  const {
    needRefresh: [needRefresh, setNeedRefresh],
    updateServiceWorker,
  } = useRegisterSW()

  if (!needRefresh) return null

  return (
    <div className="pwa-update-prompt">
      <span>{t('app.newVersion')}</span>
      <button onClick={() => updateServiceWorker(true)}>{t('common.reload')}</button>
      <button className="btn-ghost" onClick={() => setNeedRefresh(false)}>{t('common.dismiss')}</button>
    </div>
  )
}
