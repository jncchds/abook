import { useEffect, useState } from 'react'
import type { LlmPreset, PresetInput, ProviderModel } from '../api'
import { getPresets, createPreset, updatePreset, deletePreset, getModels, getDefaultPreset, setDefaultPreset, modelsErrorMessage } from '../api'
import { PROVIDERS, PROVIDER_LABELS, DEFAULT_ENDPOINTS, MODEL_LIST_PROVIDERS, API_KEY_REQUIRED_PROVIDERS, pickImageSettings } from '../config/providers'
import ImageGenSettingsFields from '../components/ImageGenSettingsFields'
import { useAuth } from '../hooks/useAuth'
import { Rich, useT } from '../i18n'

const emptyForm = {
  name: '', provider: 'Ollama', modelName: '', endpoint: '', apiKey: '', embeddingModelName: '',
  temperature: undefined as number | undefined,
  timeoutMs: undefined as number | undefined,
  reasoningEffort: undefined as string | undefined,
  maxTokens: undefined as number | undefined,
  ...pickImageSettings({}),
  shared: false,
}

export default function Presets() {
  const { user } = useAuth()
  const t = useT()
  const isAdmin = user?.isAdmin ?? false
  const [presets, setPresets] = useState<LlmPreset[]>([])
  const [defaultPresetId, setDefaultPresetId] = useState<number | null>(null)
  const [form, setForm] = useState<PresetInput>({ ...emptyForm })
  const [editingId, setEditingId] = useState<number | null>(null)
  const editingShared = presets.find(p => p.id === editingId)?.userId == null && editingId !== null
  /** Shared presets (no owner) are usable by everyone but only admins may change them. */
  const canModify = (p: LlmPreset) => p.userId != null || isAdmin
  const [showForm, setShowForm] = useState(false)
  const [saved, setSaved] = useState(false)
  const [showAdvanced, setShowAdvanced] = useState(false)

  // Model fetching — same pattern as BookSettings LLM config form
  const [models, setModels] = useState<ProviderModel[]>([])
  const [modelsLoading, setModelsLoading] = useState(() => MODEL_LIST_PROVIDERS.has(emptyForm.provider))
  const [modelsError, setModelsError] = useState<string | null>(null)

  /** The request part of fetchModels (state set only when it answers). */
  const loadModels = (f: PresetInput) =>
    getModels(f.endpoint || DEFAULT_ENDPOINTS[f.provider], f.provider, f.apiKey ?? undefined)
      .then(r => setModels(r.data))
      .catch(err => { setModels([]); setModelsError(modelsErrorMessage(err)) })
      .finally(() => setModelsLoading(false))

  const fetchModels = (f: PresetInput = form) => {
    setModelsError(null)
    if (!MODEL_LIST_PROVIDERS.has(f.provider)) { setModels([]); setModelsLoading(false); return }
    setModelsLoading(true)
    loadModels(f)
  }

  /** Sets the form; the model list follows its provider. */
  const resetForm = (next: PresetInput) => {
    setForm(next)
    if (next.provider !== form.provider) fetchModels(next)
  }

  useEffect(() => {
    if (MODEL_LIST_PROVIDERS.has(emptyForm.provider)) loadModels(emptyForm)
    getPresets().then(r => setPresets(r.data)).catch(err => console.error('Failed to load presets', err))
    getDefaultPreset().then(r => setDefaultPresetId(r.data.presetId)).catch(err => console.error('Failed to load default preset', err))
  }, [])

  const handleMakeDefault = async (id: number) => {
    await setDefaultPreset(id)
    setDefaultPresetId(id)
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (editingId !== null) {
      const updated = await updatePreset(editingId, form)
      setPresets(ps => ps.map(p => p.id === editingId ? updated.data : p))
    } else {
      const created = await createPreset(form)
      setPresets(ps => [...ps, created.data])
    }
    resetForm({ ...emptyForm })
    setEditingId(null)
    setSaved(true)
    setTimeout(() => setSaved(false), 2000)
  }

  const handleEdit = (preset: LlmPreset) => {
    setEditingId(preset.id)
    resetForm({
      name: preset.name,
      provider: preset.provider,
      modelName: preset.modelName,
      endpoint: preset.endpoint,
      apiKey: preset.apiKey ?? '',
      embeddingModelName: preset.embeddingModelName ?? '',
      temperature: preset.temperature ?? undefined,
      timeoutMs: preset.timeoutMs ?? undefined,
      reasoningEffort: preset.reasoningEffort ?? undefined,
      maxTokens: preset.maxTokens ?? undefined,
      ...pickImageSettings(preset),
      shared: preset.userId == null,
    })
  }

  const handleDelete = async (id: number) => {
    if (!confirm(t('presets.deleteConfirm'))) return
    await deletePreset(id)
    setPresets(ps => ps.filter(p => p.id !== id))
    if (editingId === id) { setEditingId(null); resetForm({ ...emptyForm }) }
  }

  const handleCancel = () => {
    setEditingId(null)
    setShowForm(false)
    resetForm({ ...emptyForm })
  }

  const fetchedModelNames = models.map(m => m.name)

  return (
    <>
      <div className="page-header">
        <h2>{t('presets.title')}</h2>
        <button className="btn-sm" onClick={() => {
          if (editingId !== null) { handleCancel(); setShowForm(false); return }
          setShowForm(v => !v)
        }}>{showForm ? `✕ ${t('common.close')}` : `+ ${t('presets.new')}`}</button>
      </div>
      <p className="hint">
        <Rich k="presets.intro" />
      </p>

      {showForm && (
        <section className="settings-section">
          <form className="card settings-form" onSubmit={handleSubmit}>
          <h3 style={{ margin: '0 0 0.75rem' }}>{editingId !== null ? t('presets.edit') : t('presets.new')}</h3>
          <label>
            {t('presets.name')}
            <input
              required
              placeholder={t('imageGen.example', { value: 'Local Ollama' })}
              value={form.name}
              onChange={e => setForm(f => ({ ...f, name: e.target.value }))}
            />
          </label>
          <label>
            {t('llm.provider')}
            <select value={form.provider} onChange={e => {
              const prov = e.target.value
              const defaultEndpoint = DEFAULT_ENDPOINTS[prov] ?? ''
              setModels([])
              resetForm({ ...form, provider: prov, endpoint: form.endpoint && (DEFAULT_ENDPOINTS[form.provider] === form.endpoint) ? defaultEndpoint : form.endpoint })
            }}>
              {PROVIDERS.map(p => <option key={p} value={p}>{PROVIDER_LABELS[p]}</option>)}
            </select>
          </label>
          <label>
            {t('llm.model')}
            <div className="model-selector">
              <input
                required
                placeholder={t('imageGen.example', { value: 'llama3' })}
                value={form.modelName}
                onChange={e => setForm(f => ({ ...f, modelName: e.target.value }))}
                list="preset-models-list"
              />
              <datalist id="preset-models-list">
                {fetchedModelNames.map(m => <option key={m} value={m} />)}
              </datalist>
              {modelsLoading && <span className="hint">{t('common.loading')}</span>}
            </div>
          </label>
          <label>
            {t('llm.endpoint')}
            <div className="endpoint-row">
              <input
                placeholder={DEFAULT_ENDPOINTS[form.provider] ?? ''}
                value={form.endpoint}
                onChange={e => setForm(f => ({ ...f, endpoint: e.target.value }))}
              />
              {MODEL_LIST_PROVIDERS.has(form.provider) && (
                <button
                  type="button"
                  className="btn-secondary btn-sm"
                  onClick={() => fetchModels()}
                  disabled={modelsLoading}
                >{modelsLoading ? '…' : `↺ ${t('telegram.refresh')}`}</button>
              )}
            </div>
            {modelsError && <span className="error-msg" role="alert">{modelsError}</span>}
            {API_KEY_REQUIRED_PROVIDERS.has(form.provider) && (
              <span className="hint">{t('llm.apiKeyFirst')}</span>
            )}
          </label>
          <label>
            {t('llm.embeddingModel')}
            <div className="model-selector">
              <input
                placeholder={t('imageGen.example', { value: form.provider === 'GoogleAIStudio' ? 'text-embedding-004' : 'nomic-embed-text' })}
                value={form.embeddingModelName ?? ''}
                onChange={e => setForm(f => ({ ...f, embeddingModelName: e.target.value }))}
                list="preset-embed-list"
              />
              <datalist id="preset-embed-list">
                {fetchedModelNames.map(m => <option key={m} value={m} />)}
              </datalist>
            </div>
          </label>
          <label>
            {t('llm.apiKey')}
            <input type="password" value={form.apiKey ?? ''} onChange={e => setForm(f => ({ ...f, apiKey: e.target.value }))} />
          </label>
          <details open={showAdvanced} onToggle={e => setShowAdvanced((e.target as HTMLDetailsElement).open)} style={{ marginTop: '0.75rem' }}>
            <summary style={{ cursor: 'pointer', fontWeight: 600, userSelect: 'none' }}>⚙ {t('llm.advanced')}</summary>
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginTop: '0.75rem' }}>
              <label>
                {t('llm.temperature')}
                <input
                  type="text"
                  inputMode="decimal"
                  placeholder={t('llm.defaultValue', { value: '0.8' })}
                  value={form.temperature ?? ''}
                  onChange={e => setForm(f => ({ ...f, temperature: e.target.value === '' ? undefined : parseFloat(e.target.value) }))}
                />
                <span className="hint">{t('llm.temperatureHint')}</span>
              </label>
              <label>
                {t('imageGen.timeout')}
                <input
                  type="text"
                  inputMode="numeric"
                  pattern="[0-9]+"
                  placeholder={t('llm.defaultValue', { value: t('llm.noTimeout') })}
                  value={form.timeoutMs ?? ''}
                  onChange={e => setForm(f => ({ ...f, timeoutMs: e.target.value === '' ? undefined : parseInt(e.target.value, 10) }))}
                />
                <span className="hint">{t('llm.timeoutHint')}</span>
              </label>
              {form.provider !== 'OpenAICompatible' && (
              <label>
                {t('llm.reasoning')}
                <select value={form.reasoningEffort ?? ''} onChange={e => setForm(f => ({ ...f, reasoningEffort: e.target.value || undefined }))}>
                  <option value="">{t('llm.reasoningDefault')}</option>
                  <option value="none">{t('llm.reasoningNone')}</option>
                  <option value="low">{t('llm.reasoningLow')}</option>
                  <option value="medium">{t('llm.reasoningMedium')}</option>
                  <option value="high">{t('llm.reasoningHigh')}</option>
                </select>
                <span className="hint">{t('llm.reasoningHint')}</span>
              </label>
              )}
              <label>
                {t('llm.maxTokens')}
                <input
                  type="text"
                  inputMode="numeric"
                  pattern="[0-9]+"
                  placeholder={t('llm.defaultValue', { value: t('llm.providerDefault') })}
                  value={form.maxTokens ?? ''}
                  onChange={e => setForm(f => ({ ...f, maxTokens: e.target.value === '' ? undefined : parseInt(e.target.value, 10) }))}
                />
                <span className="hint">{t('llm.maxTokensHint')}</span>
              </label>
            </div>
          </details>
          <ImageGenSettingsFields value={form} llmProvider={form.provider} onChange={patch => setForm(f => ({ ...f, ...patch }))} />
          {isAdmin && (
            <label className="toggle-row">
              <span>{t('presets.sharedToggle')}</span>
              <input
                type="checkbox"
                checked={form.shared ?? false}
                disabled={editingShared}
                onChange={e => setForm(f => ({ ...f, shared: e.target.checked }))}
              />
            </label>
          )}
          {isAdmin && form.shared && (
            <span className="hint">
              {t('presets.sharedHint')}
            </span>
          )}
          <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', marginTop: '0.25rem' }}>
            <button type="submit">{editingId !== null ? t('presets.update') : t('presets.save')}</button>
            {editingId !== null && (
              <button type="button" className="btn-secondary" onClick={handleCancel}>{t('common.cancel')}</button>
            )}
            {saved && <span className="saved-msg">✓ {t('common.saved')}</span>}
          </div>
        </form>
        </section>
      )}

      {/* Presets list below form */}
      {presets.length > 0 ? (
        <div className="card presets-list">
          {presets.map(p => (
            <div key={p.id} className="preset-row">
              <div className="preset-info">
                <strong>{p.name}</strong>
                <span className="preset-meta">{p.provider} · {p.modelName}{p.endpoint ? ` · ${p.endpoint}` : ''}</span>
                {p.embeddingModelName && <span className="preset-meta">{t('presets.embed')}: {p.embeddingModelName}</span>}
                {p.userId == null && <span className="preset-badge">{t('presets.shared')}</span>}
                {p.id === defaultPresetId && <span className="preset-badge">★ {t('presets.default')}</span>}
              </div>
              <div className="preset-actions">
                {p.id !== defaultPresetId && (
                  <button type="button" className="btn-secondary btn-sm" onClick={() => handleMakeDefault(p.id)}
                    title={t('presets.makeDefaultHint')}>{t('presets.makeDefault')}</button>
                )}
                {canModify(p) && (
                  <>
                    <button type="button" className="btn-secondary btn-sm" onClick={() => { handleEdit(p); setShowForm(true) }}>{t('common.edit')}</button>
                    <button type="button" className="btn-danger btn-sm" onClick={() => handleDelete(p.id)}>{t('common.delete')}</button>
                  </>
                )}
              </div>
            </div>
          ))}
        </div>
      ) : (
        <p className="empty" style={{ marginBottom: '1.5rem' }}>{t('presets.empty')}</p>
      )}
    </>
  )
}
