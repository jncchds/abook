import { useBookContext } from '../contexts/BookContext'
import { useT } from '../i18n'

type Phase = 'clarifications' | 'storybible' | 'characters' | 'plotthreads' | 'chapters'

interface PhaseActionBarProps {
  phase: Phase
  onClear: () => void
  onHistory?: () => void
  clearLabel?: string
  style?: React.CSSProperties
}

export default function PhaseActionBar({ phase, onClear, onHistory, clearLabel, style }: PhaseActionBarProps) {
  const t = useT()
  const { isPhaseComplete, handleCompletePhase, handleReopenPhase, handleClearPhase } = useBookContext()

  return (
    <div className="phase-actions" style={style}>
      {isPhaseComplete(phase) ? (
        <>
          <span className="phase-status-badge phase-complete">✅ {t('phase.complete')}</span>
          <button className="btn-sm btn-ghost phase-action-btn" onClick={() => handleReopenPhase(phase)}>↺ {t('phase.reopen')}</button>
        </>
      ) : (
        <>
          <span className="phase-status-badge phase-not-started">⬜ {t('phase.notStarted')}</span>
          <button className="btn-sm phase-action-btn" onClick={() => handleCompletePhase(phase)}>✓ {t('phase.markComplete')}</button>
        </>
      )}
      {onHistory && (
        <button className="btn-sm btn-ghost phase-action-btn" onClick={onHistory}>📜 {t('phase.history')}</button>
      )}
      <button className="btn-sm btn-danger phase-action-btn" onClick={() => handleClearPhase(phase, onClear)}>{clearLabel ?? `🗄 ${t('common.archive')}`}</button>
    </div>
  )
}
