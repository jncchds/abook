import { useEffect, useState } from 'react'
import { useParams, Link } from 'react-router-dom'
import axios from 'axios'
import type { LlmConfig, LlmPreset, ProviderModel, Book, BookMode, DefaultPrompts } from '../../api'
import { getLlmConfig, updateLlmConfig, updateBook, getBook, getModels, getDefaultPrompts, getPresets, createPreset, updatePreset, modelsErrorMessage, unlockStoryBible } from '../../api'
import ModeField from '../../components/ModeField'
import { PROVIDERS, PROVIDER_LABELS, DEFAULT_ENDPOINTS, MODEL_LIST_PROVIDERS, API_KEY_REQUIRED_PROVIDERS, INITIAL_LLM_CONFIG, pickImageSettings } from '../../config/providers'
import ImageGenSettingsFields from '../../components/ImageGenSettingsFields'
import ToggleField from '../../components/ToggleField'
import TelegramCard from '../../components/TelegramCard'
import BookLanguageField from '../../components/BookLanguageField'
import { Rich, UI_LANGUAGES, formatDateTime, useT } from '../../i18n'

export default function BookSettings() {
  const { bookId } = useParams<{ bookId: string }>()
  const id = Number(bookId)
  const t = useT()

  const [config, setConfig] = useState<LlmConfig>({ ...INITIAL_LLM_CONFIG, temperature: undefined as number | undefined, timeoutMs: undefined as number | undefined, reasoningEffort: undefined as string | undefined, maxTokens: undefined as number | undefined })
  const [book, setBook] = useState<Book | null>(null)
  const [bookForm, setBookForm] = useState({
    language: 'English',
    mode: 'Autonomous' as BookMode,
    targetChapterCount: 0,
    illustrationsEnabled: false,
    showSectionsInOutput: false,
    chatPartRequestsEnabled: false,
    planReviewEnabled: true,
    storyBibleSystemPrompt: '', charactersSystemPrompt: '',
    plotThreadsSystemPrompt: '', chapterOutlinesSystemPrompt: '',
    writerSystemPrompt: '', editorSystemPrompt: '', continuityCheckerSystemPrompt: '',
    illustratorSystemPrompt: '',
  })
  const [models, setModels] = useState<ProviderModel[]>([])
  const [modelsLoading, setModelsLoading] = useState(false)
  const [modelsError, setModelsError] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)
  const [saveError, setSaveError] = useState('')
  const [bookSaved, setBookSaved] = useState(false)
  const [bookSaveError, setBookSaveError] = useState('')
  const [defaultPrompts, setDefaultPrompts] = useState<DefaultPrompts | null>(null)

  const [presets, setPresets] = useState<LlmPreset[]>([])
  const [showSaveAsPreset, setShowSaveAsPreset] = useState(false)
  const [saveAsPresetName, setSaveAsPresetName] = useState('')
  const [presetSaved, setPresetSaved] = useState(false)

  const fetchModels = (endpoint: string, provider?: string, apiKey?: string | null) => {
    const prov = provider ?? config.provider
    setModelsError(null)
    if (!MODEL_LIST_PROVIDERS.has(prov)) { setModels([]); return }
    setModelsLoading(true)
    getModels(endpoint, prov, apiKey)
      .then(r => setModels(r.data))
      .catch(err => { setModels([]); setModelsError(modelsErrorMessage(err)) })
      .finally(() => setModelsLoading(false))
  }

  useEffect(() => {
    getLlmConfig(id).then(r => {
      if (r.data) {
        setConfig(r.data)
        fetchModels(r.data.endpoint ?? '', r.data.provider, r.data.apiKey ?? undefined)
      }
    })
    getPresets().then(r => setPresets(r.data)).catch(err => console.error('Failed to load presets', err))
    getBook(id).then(r => {
      setBook(r.data)
      setBookForm({
        language: r.data.language ?? 'English',
        mode: r.data.mode ?? 'Autonomous',
        targetChapterCount: r.data.targetChapterCount ?? 0,
        illustrationsEnabled: r.data.illustrationsEnabled ?? false,
        showSectionsInOutput: r.data.showSectionsInOutput ?? false,
        chatPartRequestsEnabled: r.data.chatPartRequestsEnabled ?? false,
        planReviewEnabled: r.data.planReviewEnabled ?? true,
        storyBibleSystemPrompt: r.data.storyBibleSystemPrompt ?? '',
        charactersSystemPrompt: r.data.charactersSystemPrompt ?? '',
        plotThreadsSystemPrompt: r.data.plotThreadsSystemPrompt ?? '',
        chapterOutlinesSystemPrompt: r.data.chapterOutlinesSystemPrompt ?? '',
        writerSystemPrompt: r.data.writerSystemPrompt ?? '',
        editorSystemPrompt: r.data.editorSystemPrompt ?? '',
        continuityCheckerSystemPrompt: r.data.continuityCheckerSystemPrompt ?? '',
        illustratorSystemPrompt: r.data.illustratorSystemPrompt ?? '',
      })
    })
    getDefaultPrompts(id).then(r => setDefaultPrompts(r.data)).catch(err => console.error('Failed to load default prompts', err))
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id])

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    setSaveError('')
    try {
      await updateLlmConfig({ ...config, bookId: id })
      setSaved(true)
      setTimeout(() => setSaved(false), 2000)
    } catch (err) {
      setSaveError(t('bookSettings.llmSaveFailed'))
      console.error('Failed to save LLM config', err)
    }
  }

  const handleBookSave = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!book) return
    setBookSaveError('')
    if (bookForm.mode === 'Autonomous' && bookForm.targetChapterCount < 1) {
      setBookSaveError(t('bookSettings.needsTarget'))
      return
    }
    if (bookForm.mode !== book.mode && bookForm.mode === 'Autonomous'
      && !confirm(t('bookSettings.switchAutonomousConfirm'))) return
    try {
      const r = await updateBook(book.id, {
        ...book,
        language: bookForm.language,
        mode: bookForm.mode,
        targetChapterCount: bookForm.targetChapterCount,
        illustrationsEnabled: bookForm.illustrationsEnabled,
        showSectionsInOutput: bookForm.showSectionsInOutput,
        chatPartRequestsEnabled: bookForm.chatPartRequestsEnabled,
        planReviewEnabled: bookForm.planReviewEnabled,
        storyBibleSystemPrompt: bookForm.storyBibleSystemPrompt || undefined,
        charactersSystemPrompt: bookForm.charactersSystemPrompt || undefined,
        plotThreadsSystemPrompt: bookForm.plotThreadsSystemPrompt || undefined,
        chapterOutlinesSystemPrompt: bookForm.chapterOutlinesSystemPrompt || undefined,
        writerSystemPrompt: bookForm.writerSystemPrompt || undefined,
        editorSystemPrompt: bookForm.editorSystemPrompt || undefined,
        continuityCheckerSystemPrompt: bookForm.continuityCheckerSystemPrompt || undefined,
        illustratorSystemPrompt: bookForm.illustratorSystemPrompt || undefined,
      })
      setBook(r.data)
      // The default prompts follow the book's language.
      if (r.data.language !== book.language) getDefaultPrompts(id).then(p => setDefaultPrompts(p.data)).catch(() => {})
      setBookSaved(true)
      setTimeout(() => setBookSaved(false), 2000)
    } catch (err) {
      const message = axios.isAxiosError(err) ? err.response?.data?.message : null
      setBookSaveError(message ?? t('bookSettings.bookSaveFailed'))
      console.error('Failed to save book settings', err)
    }
  }

  const [unlockError, setUnlockError] = useState('')
  const handleUnlock = async () => {
    if (!book) return
    if (!confirm(t('bookSettings.unlockConfirm'))) return
    setUnlockError('')
    try {
      await unlockStoryBible(book.id)
      setBook((await getBook(book.id)).data)
    } catch (err) {
      setUnlockError(axios.isAxiosError(err) ? (err.response?.data?.message ?? err.message) : String(err))
    }
  }

  const handleSaveAsPreset = async () => {
    const name = saveAsPresetName.trim()
    if (!name) return
    const data = {
      name,
      provider: config.provider,
      modelName: config.modelName,
      endpoint: config.endpoint,
      apiKey: config.apiKey ?? '',
      embeddingModelName: config.embeddingModelName ?? '',
      temperature: config.temperature || undefined,
      timeoutMs: config.timeoutMs || undefined,
      reasoningEffort: config.reasoningEffort || undefined,
      maxTokens: config.maxTokens || undefined,
      ...pickImageSettings(config),
    }
    const existing = presets.find(p => p.userId !== null && p.name.toLowerCase() === name.toLowerCase())
    if (existing) {
      if (!confirm(t('bookSettings.presetExists', { name }))) return
      const updated = await updatePreset(existing.id, data)
      setPresets(ps => ps.map(p => p.id === existing.id ? updated.data : p))
    } else {
      const created = await createPreset(data)
      setPresets(ps => [...ps, created.data])
    }
    setShowSaveAsPreset(false)
    setPresetSaved(true)
    setTimeout(() => setPresetSaved(false), 2000)
  }

  const applyPreset = (preset: LlmPreset) => {
    const defaultEndpoint = DEFAULT_ENDPOINTS[preset.provider] ?? ''
    const newConfig = {
      ...config,
      provider: preset.provider,
      modelName: preset.modelName,
      endpoint: preset.endpoint || defaultEndpoint,
      apiKey: preset.apiKey ?? undefined,
      embeddingModelName: preset.embeddingModelName ?? undefined,
      temperature: preset.temperature ?? undefined,
      timeoutMs: preset.timeoutMs ?? undefined,
      reasoningEffort: preset.reasoningEffort ?? undefined,
      maxTokens: preset.maxTokens ?? undefined,
      ...pickImageSettings(preset),
    }
    setConfig(newConfig)
    fetchModels(newConfig.endpoint, newConfig.provider, newConfig.apiKey)
  }

  const fetchedModelNames = models.map(m => m.name)

  return (
    <>
      <h1>{t('bookSettings.title')}</h1>

      {/* LLM Config (book-scoped) */}
      <section className="settings-section">
        <h2>{t('bookSettings.llm')}</h2>
        <p className="hint" style={{ marginBottom: '0.75rem' }}>
          {t('bookSettings.llmIntro')}
        </p>
        <form className="card settings-form" onSubmit={handleSave}>
          {presets.length > 0 && (
            <label>
              {t('bookSettings.applyPreset')}
              <div className="endpoint-row">
                <select defaultValue="" onChange={e => {
                  const p = presets.find(x => x.id === Number(e.target.value))
                  if (p) applyPreset(p)
                  e.target.value = ''
                }}>
                  <option value="" disabled>— {t('bookSettings.selectPreset')} —</option>
                  {presets.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
                </select>
              </div>
              <span className="hint">{t('bookSettings.applyPresetHint')}</span>
            </label>
          )}
          <label>
            {t('llm.provider')}
            <select value={config.provider} onChange={e => {
              const prov = e.target.value
              const defaultEndpoint = DEFAULT_ENDPOINTS[prov] ?? ''
              const newEndpoint = DEFAULT_ENDPOINTS[config.provider] === config.endpoint
                ? defaultEndpoint
                : config.endpoint
              setConfig(c => ({ ...c, provider: prov, endpoint: newEndpoint }))
              setModels([])
              fetchModels(newEndpoint, prov, config.apiKey)
            }}>
              {PROVIDERS.map(p => <option key={p} value={p}>{PROVIDER_LABELS[p]}</option>)}
            </select>
          </label>
          <label>
            {t('tokens.model')}
            <div className="model-selector">
              <input
                list="models-list"
                value={config.modelName}
                onChange={e => setConfig(c => ({ ...c, modelName: e.target.value }))}
                placeholder={t('imageGen.example', { value: 'llama3' })}
                required
              />
              <datalist id="models-list">
                {fetchedModelNames.map(m => <option key={m} value={m} />)}
              </datalist>
              {modelsLoading && <span className="hint">{t('common.loading')}</span>}
            </div>
          </label>
          <label>
            {t('llm.endpoint')}
            <div className="endpoint-row">
              <input value={config.endpoint} onChange={e => setConfig(c => ({ ...c, endpoint: e.target.value }))} required />
              <button
                type="button"
                className="btn-secondary btn-sm"
                title={t('bookSettings.refreshModels')}
                onClick={() => fetchModels(config.endpoint, config.provider, config.apiKey)}
                disabled={modelsLoading}
              >{modelsLoading ? '…' : `↺ ${t('telegram.refresh')}`}</button>
            </div>
            {modelsError && <span className="error-msg" role="alert">{modelsError}</span>}

            {API_KEY_REQUIRED_PROVIDERS.has(config.provider) && (
              <span className="hint">
                {t('llm.apiKeyFirst')}{' '}
                {config.provider === 'GoogleAIStudio' && (
                  <a href="https://aistudio.google.com/apikey" target="_blank" rel="noreferrer">{t('bookSettings.getGoogleKey')} →</a>
                )}
              </span>
            )}
          </label>
          <label>
            {t('bookSettings.embeddingModel')}
            <div className="model-selector">
              <input
                list="embedding-list"
                value={config.embeddingModelName ?? ''}
                onChange={e => setConfig(c => ({ ...c, embeddingModelName: e.target.value }))}
                placeholder={t('imageGen.example', { value: config.provider === 'GoogleAIStudio' ? 'text-embedding-004' : 'nomic-embed-text' })}
              />
              <datalist id="embedding-list">
                {fetchedModelNames.map(m => <option key={m} value={m} />)}
              </datalist>
              {modelsLoading && <span className="hint">{t('common.loading')}</span>}
            </div>
          </label>
          <label>
            {t('llm.apiKey')}
            <input type="password" value={config.apiKey ?? ''} onChange={e => setConfig(c => ({ ...c, apiKey: e.target.value }))} />
          </label>
          <details style={{ marginTop: '0.75rem' }}>
            <summary style={{ cursor: 'pointer', fontWeight: 600, userSelect: 'none' }}>⚙ {t('llm.advanced')}</summary>
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginTop: '0.75rem' }}>
              <label>
                {t('llm.temperature')}
                <input
                  type="text"
                  inputMode="decimal"
                  placeholder={t('llm.defaultValue', { value: '0.8' })}
                  value={config.temperature ?? ''}
                  onChange={e => setConfig(c => ({ ...c, temperature: e.target.value === '' ? undefined : parseFloat(e.target.value) }))}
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
                  value={config.timeoutMs ?? ''}
                  onChange={e => setConfig(c => ({ ...c, timeoutMs: e.target.value === '' ? undefined : parseInt(e.target.value, 10) }))}
                />
                <span className="hint">{t('llm.timeoutHint')}</span>
              </label>
              {config.provider !== 'OpenAICompatible' && (
              <label>
                {t('llm.reasoning')}
                <select value={config.reasoningEffort ?? ''} onChange={e => setConfig(c => ({ ...c, reasoningEffort: e.target.value || undefined }))}>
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
                  value={config.maxTokens ?? ''}
                  onChange={e => setConfig(c => ({ ...c, maxTokens: e.target.value === '' ? undefined : parseInt(e.target.value, 10) }))}
                />
                <span className="hint">{t('llm.maxTokensHint')}</span>
              </label>
            </div>
          </details>
          <ImageGenSettingsFields value={config} llmProvider={config.provider} onChange={patch => setConfig(c => ({ ...c, ...patch }))} />
          <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap', marginTop: '0.25rem' }}>
            <button type="submit">{t('bookSettings.saveLlm')}</button>
            {saved && <span className="saved-msg">✓ {t('common.saved')}</span>}
            {saveError && <span style={{ color: 'var(--danger, red)', fontSize: '0.85em' }}>{saveError}</span>}
            {!showSaveAsPreset && (
              <button
                type="button"
                className="btn-secondary"
                onClick={() => {
                  setSaveAsPresetName(`${config.provider} - ${config.modelName}`)
                  setShowSaveAsPreset(true)
                  setPresetSaved(false)
                }}
              >
                {t('bookSettings.saveAsPreset')}
              </button>
            )}
          </div>
          {showSaveAsPreset && (
            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap', marginTop: '0.5rem' }}>
              <input
                style={{ flex: 1, minWidth: '180px' }}
                placeholder={t('presets.name')}
                value={saveAsPresetName}
                onChange={e => setSaveAsPresetName(e.target.value)}
                onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); handleSaveAsPreset() } }}
                autoFocus
              />
              <button type="button" onClick={handleSaveAsPreset} disabled={!saveAsPresetName.trim()}>{t('presets.save')}</button>
              <button type="button" className="btn-secondary" onClick={() => setShowSaveAsPreset(false)}>{t('common.cancel')}</button>
              {presetSaved && <span className="saved-msg">✓ {t('bookSettings.presetSaved')}</span>}
            </div>
          )}
        </form>
        <p style={{ marginTop: '0.5rem' }} className="hint">
          <Link to="/presets">{t('bookSettings.managePresets')} →</Link>
        </p>
      </section>

      {/* The author-only escape hatch: the chat never proposes it and MCP does not offer it. */}
      {book?.mode === 'Interactive' && book.storyBibleLockedAt && (
        <section className="settings-section">
          <h2>{t('bookSettings.lock')}</h2>
          <div className="card settings-form">
            <p className="hint">
              🔒 {t('bookSettings.lockedSince', { date: formatDateTime(book.storyBibleLockedAt) })}
            </p>
            {unlockError && <p className="error-msg" role="alert">{unlockError}</p>}
            <div className="actions">
              <button type="button" className="delete-btn" onClick={() => void handleUnlock()}>🔓 {t('bookSettings.unlock')}</button>
            </div>
          </div>
        </section>
      )}

      <section className="settings-section">
        <h2>Telegram</h2>
        <TelegramCard bookId={id} />
      </section>

      {/* Book-specific settings */}
      {book && (
        <section className="settings-section">
          <h2>{t('bookSettings.modeSection')}</h2>
          {book.baseBookId && (
            <p className="lineage-hint">
              ↪ {t('bookSettings.basedOn', { id: book.baseBookId })}
              {book.settingsCopiedAt ? ` (${t('book.settingsCopied', { date: formatDateTime(book.settingsCopiedAt) })})` : ''}
            </p>
          )}
          <form className="card settings-form" onSubmit={handleBookSave}>
            <BookLanguageField value={bookForm.language} onChange={language => setBookForm(f => ({ ...f, language }))} />
            <ModeField value={bookForm.mode} onChange={mode => setBookForm(f => ({ ...f, mode }))} />
            {bookForm.mode === 'Autonomous' && (
              <label>
                {t('book.targetSections')}
                <input type="number" min={1} max={100} value={bookForm.targetChapterCount || ''}
                  onChange={e => setBookForm(f => ({ ...f, targetChapterCount: +e.target.value }))} />
              </label>
            )}
            <ToggleField
              checked={bookForm.illustrationsEnabled}
              onChange={v => setBookForm(f => ({ ...f, illustrationsEnabled: v }))}
              label={t('bookSettings.illustrate')}
              hint={t('bookSettings.illustrateHint')}
            />
            <ToggleField
              checked={bookForm.showSectionsInOutput}
              onChange={v => setBookForm(f => ({ ...f, showSectionsInOutput: v }))}
              label={t('bookSettings.showSections')}
              hint={t('bookSettings.showSectionsHint')}
            />
            {bookForm.mode === 'Autonomous' && (
              <ToggleField
                checked={bookForm.planReviewEnabled}
                onChange={v => setBookForm(f => ({ ...f, planReviewEnabled: v }))}
                label={t('bookSettings.planReview')}
                hint={t('bookSettings.planReviewHint')}
              />
            )}
            {bookForm.mode === 'Interactive' && (
              <ToggleField
                checked={bookForm.chatPartRequestsEnabled}
                onChange={v => setBookForm(f => ({ ...f, chatPartRequestsEnabled: v }))}
                label={t('bookSettings.partRequests')}
                hint={t('bookSettings.partRequestsHint')}
              />
            )}
            <details>
              <summary>{t('bookSettings.customPrompts')}</summary>
              <p className="hint">{t('bookSettings.customPromptsHint')}</p>
              {defaultPrompts && <p className="hint">{t('bookSettings.promptLanguage', { language: UI_LANGUAGES.find(l => l.code === defaultPrompts.promptLanguage)?.nativeName ?? 'English' })}</p>}
              <div className="prompt-placeholders hint">
                <Rich k="bookSettings.placeholders" />{' '}
                <code>{'{TITLE}'}</code> <code>{'{GENRE}'}</code> <code>{'{PREMISE}'}</code>{' '}
                <code>{'{LANGUAGE}'}</code> <code>{'{AUTHOR_LANGUAGE}'}</code> <code>{'{CHAPTER_COUNT}'}</code>{' '}
                <code>{'{SETTING}'}</code> <code>{'{THEMES}'}</code>{' '}
                <code>{'{TONE}'}</code> <code>{'{WORLD_RULES}'}</code>
                <br />
                <Rich k="bookSettings.languagePlaceholders" />
                <br />
                <Rich k="bookSettings.illustratorPlaceholders" />
                <br />
                <Rich k="bookSettings.biblePlaceholders" />
                <br />
                <Rich k="bookSettings.editorNote" />
              </div>
              {defaultPrompts && (
                <button
                  type="button"
                  className="btn-secondary"
                  onClick={() => setBookForm(f => ({
                    ...f,
                    storyBibleSystemPrompt: f.storyBibleSystemPrompt || defaultPrompts.storyBibleSystemPrompt,
                    charactersSystemPrompt: f.charactersSystemPrompt || defaultPrompts.charactersSystemPrompt,
                    plotThreadsSystemPrompt: f.plotThreadsSystemPrompt || defaultPrompts.plotThreadsSystemPrompt,
                    chapterOutlinesSystemPrompt: f.chapterOutlinesSystemPrompt || defaultPrompts.chapterOutlinesSystemPrompt,
                    writerSystemPrompt: f.writerSystemPrompt || defaultPrompts.writerSystemPrompt,
                    editorSystemPrompt: f.editorSystemPrompt || defaultPrompts.editorSystemPrompt,
                    continuityCheckerSystemPrompt: f.continuityCheckerSystemPrompt || defaultPrompts.continuityCheckerSystemPrompt,
                    illustratorSystemPrompt: f.illustratorSystemPrompt || defaultPrompts.illustratorSystemPrompt,
                  }))}
                >
                  {t('bookSettings.loadDefaults')}
                </button>
              )}
              {(['storyBible', 'characters', 'plotThreads', 'chapterOutlines', 'writer', 'editor', 'continuityChecker', 'illustrator'] as const).map(role => {
                const label = t(`bookSettings.agents.${role}`)
                const key = `${role}SystemPrompt` as keyof typeof bookForm
                const defaultText = defaultPrompts?.[key as keyof DefaultPrompts]
                return (
                  <label key={role}>
                    {t('bookSettings.agentPrompt', { agent: label })}
                    <textarea
                      rows={6}
                      value={bookForm[key] as string}
                      onChange={e => setBookForm(f => ({ ...f, [key]: e.target.value }))}
                      placeholder={defaultText ?? t('bookSettings.customPromptFor', { agent: label })}
                    />
                  </label>
                )
              })}
            </details>
            <button type="submit">{t('bookSettings.saveBook')}</button>
            {bookSaved && <span className="saved-msg">✓ {t('common.saved')}</span>}
            {bookSaveError && <span style={{ color: 'var(--danger, red)', fontSize: '0.85em' }}>{bookSaveError}</span>}
          </form>
        </section>
      )}
    </>
  )
}
