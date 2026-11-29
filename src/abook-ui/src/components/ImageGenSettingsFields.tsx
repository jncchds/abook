import { useState } from 'react'
import { getImageHealth } from '../api'
import { IMAGE_DEFAULTS, IMAGE_PROVIDERS, IMAGE_PROVIDER_LABELS, type ImageSettings } from '../config/providers'
import ToggleField from './ToggleField'
import { Rich, useT } from '../i18n'

interface Props {
  value: ImageSettings
  onChange: (patch: Partial<ImageSettings>) => void
  /** The text model's provider — unloading before a render only works for Ollama. */
  llmProvider?: string
}

/** What Unsloth Studio's image API uses when steps and CFG are left out (its Z-Image Turbo recipe). */
const UNSLOTH_DEFAULTS = { steps: 9, cfg: 0 }

const ENDPOINT_EXAMPLES: Record<string, string> = {
  ZImage: 'http://gpu-box:8000',
  UnslothStudio: 'http://gpu-box:8888',
}

const numberOrUndefined = (v: string, parse: (s: string) => number) => (v === '' ? undefined : parse(v))

/**
 * Image-generation block shared by the global settings, book settings and preset forms. These fields are
 * part of the LLM configuration and presets, so applying a preset switches the text and image models together.
 */
export default function ImageGenSettingsFields({ value, onChange, llmProvider }: Props) {
  const t = useT()
  const [health, setHealth] = useState<{ ok: boolean; text: string } | null>(null)
  const [testing, setTesting] = useState(false)

  const testConnection = async () => {
    if (!value.imageEndpoint) return
    setTesting(true)
    setHealth(null)
    try {
      const r = await getImageHealth(value.imageEndpoint, value.imageProvider, value.imageApiKey, value.imageModel)
      setHealth({
        ok: r.data.ready,
        text: r.data.ready
          ? `✓ ${t('imageGen.ready')}${r.data.detail ? ` — ${r.data.detail}` : ''}`
          : `✗ ${r.data.status}${r.data.detail ? ` — ${r.data.detail}` : ''}`,
      })
    } catch {
      setHealth({ ok: false, text: `✗ ${t('imageGen.unreachable')}` })
    } finally {
      setTesting(false)
    }
  }

  const num = (key: keyof ImageSettings, placeholder: number, parse: (s: string) => number = s => parseInt(s, 10)) => (
    <input
      type="text"
      inputMode="decimal"
      placeholder={String(placeholder)}
      value={(value[key] as number | null | undefined) ?? ''}
      onChange={e => onChange({ [key]: numberOrUndefined(e.target.value, parse) })}
    />
  )

  const provider = value.imageProvider ?? 'ZImage'
  const isUnsloth = provider === 'UnslothStudio'

  return (
    <details style={{ marginTop: '0.75rem' }} open={!!value.imageEndpoint}>
      <summary style={{ cursor: 'pointer', fontWeight: 600, userSelect: 'none' }}>🎨 {t('imageGen.title')}</summary>
      <p className="hint" style={{ margin: '0.5rem 0' }}>
        {t('imageGen.intro')}
      </p>
      <label>
        {t('imageGen.provider')}
        <select value={provider} onChange={e => { setHealth(null); onChange({ imageProvider: e.target.value }) }}>
          {IMAGE_PROVIDERS.map(p => <option key={p} value={p}>{IMAGE_PROVIDER_LABELS[p]}</option>)}
        </select>
      </label>
      <label>
        {t('imageGen.endpoint')}
        <div className="endpoint-row">
          <input
            value={value.imageEndpoint ?? ''}
            placeholder={ENDPOINT_EXAMPLES[provider] && t('imageGen.example', { value: ENDPOINT_EXAMPLES[provider] })}
            onChange={e => { setHealth(null); onChange({ imageEndpoint: e.target.value || undefined }) }}
          />
          <button type="button" className="btn-secondary btn-sm" onClick={testConnection} disabled={!value.imageEndpoint || testing}>
            {testing ? '…' : t('imageGen.test')}
          </button>
        </div>
        {health && <span className="hint" style={{ color: health.ok ? 'var(--success, green)' : 'var(--danger, red)' }}>{health.text}</span>}
        {isUnsloth && (
          <span className="hint">
            <Rich k="imageGen.unslothEndpointHint" />
          </span>
        )}
      </label>
      {isUnsloth && (
        <>
          <label>
            {t('imageGen.apiKey')}
            <input
              type="password"
              value={value.imageApiKey ?? ''}
              placeholder="sk-unsloth-…"
              onChange={e => { setHealth(null); onChange({ imageApiKey: e.target.value || undefined }) }}
            />
            <span className="hint">{t('imageGen.apiKeyHint')}</span>
          </label>
          <label>
            {t('imageGen.model')}
            <input
              value={value.imageModel ?? ''}
              placeholder={t('imageGen.example', { value: 'unsloth/Z-Image-Turbo-GGUF:z-image-turbo-Q8_0.gguf' })}
              onChange={e => { setHealth(null); onChange({ imageModel: e.target.value || undefined }) }}
            />
            <span className="hint">
              <Rich k="imageGen.modelHint" />
            </span>
          </label>
        </>
      )}
      <label>
        {t('imageGen.visualStyle')}
        <textarea
          rows={2}
          value={value.imageVisualStyle ?? ''}
          placeholder={t('imageGen.visualStylePlaceholder')}
          onChange={e => onChange({ imageVisualStyle: e.target.value || undefined })}
        />
        <span className="hint">{t('imageGen.visualStyleHint')}</span>
      </label>
      <label>
        {t('imageGen.perChapter')}{num('imagesPerChapter', IMAGE_DEFAULTS.imagesPerChapter)}
        <span className="hint">{t('imageGen.perChapterHint')}</span>
      </label>
      <ToggleField
        checked={!!value.unloadLlmBeforeRender}
        onChange={v => onChange({ unloadLlmBeforeRender: v })}
        label={t('imageGen.unload')}
        hint={isUnsloth
          ? t('imageGen.unloadUnsloth')
          : llmProvider && llmProvider !== 'Ollama'
            ? t('imageGen.unloadOther')
            : t('imageGen.unloadOllama')}
      />
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginTop: '0.5rem' }}>
        <label>
          {t('imageGen.steps')}{num('imageSteps', isUnsloth ? UNSLOTH_DEFAULTS.steps : IMAGE_DEFAULTS.steps)}
          {isUnsloth && <span className="hint">{t('imageGen.stepsHint')}</span>}
        </label>
        <label>
          {t('imageGen.cfg')}{num('imageCfg', isUnsloth ? UNSLOTH_DEFAULTS.cfg : IMAGE_DEFAULTS.cfg, parseFloat)}
          <span className="hint">{t('imageGen.cfgHint')}</span>
        </label>
        <label>{t('imageGen.portraitWidth')}{num('imagePortraitWidth', IMAGE_DEFAULTS.portraitWidth)}</label>
        <label>{t('imageGen.portraitHeight')}{num('imagePortraitHeight', IMAGE_DEFAULTS.portraitHeight)}</label>
        <label>{t('imageGen.landscapeWidth')}{num('imageLandscapeWidth', IMAGE_DEFAULTS.landscapeWidth)}</label>
        <label>{t('imageGen.landscapeHeight')}{num('imageLandscapeHeight', IMAGE_DEFAULTS.landscapeHeight)}</label>
        <label>
          {t('imageGen.timeout')}{num('imageTimeoutMs', IMAGE_DEFAULTS.timeoutMs)}
          <span className="hint">{t('imageGen.timeoutHint')}</span>
        </label>
      </div>
    </details>
  )
}
