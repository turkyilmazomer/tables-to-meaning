import { useState } from 'react';
import type { DataPolicy, LlmModel, LlmPreview, LlmStatus } from '../api/llm';
import { t } from '../i18n';
import type { LlmProgress } from '../state/useLlm';

interface AiPanelProps {
  status: LlmStatus;
  preview: LlmPreview | null;
  progress: LlmProgress | null;
  busy: boolean;
  error: string | null;
  autoAvailable: boolean;
  /** The sample has a walkthrough (Explore): Auto mode applies its answers instead of the suggestions. */
  walkthrough: boolean;
  onPreview: (dataPolicy: DataPolicy, model: string | null) => void;
  onClosePreview: () => void;
  onGenerate: (dataPolicy: DataPolicy, model: string | null, apiKey: string | null) => void;
  onAuto: () => void;
}

const policies: readonly DataPolicy[] = ['full', 'schemaOnly'];

function RunSummary({ status }: { status: LlmStatus }) {
  const run = status.run;
  if (!run) return <p className="panel__hint">{t('ai.none')}</p>;
  return (
    <>
      <p className="ai-panel__run">
        {t('ai.run', { provider: run.provider, requested: run.requestedModel, served: run.servedModels.join(', ') })}
      </p>
      <p className="panel__hint">
        {t(run.dataPolicy === 'full' ? 'ai.runPolicy.full' : 'ai.runPolicy.schemaOnly')}{' '}
        {t('ai.coverage', { tables: status.aiTables, references: status.aiReferences })}
      </p>
    </>
  );
}

function modelLabel(model: LlmModel): string {
  const price = model.inputPricePerMillion > 0 ? t('ai.modelPrice', { input: model.inputPricePerMillion, output: model.outputPricePerMillion }) : '';
  return [model.model, model.isDefault ? t('ai.modelDefault') : '', price].filter((part) => part !== '').join(' · ');
}

function PreviewDialog({ preview, onClose }: { preview: LlmPreview; onClose: () => void }) {
  return (
    <div className="ai-preview" role="dialog" aria-modal="true" aria-labelledby="ai-preview-title">
      <div className="ai-preview__body">
        <h3 id="ai-preview-title">{t('ai.previewTitle')}</h3>
        <p className="panel__hint">
          {t('ai.previewEstimate', {
            tables: preview.tables.length,
            input: preview.estimatedInputTokens.toLocaleString('en-US'),
            output: preview.estimatedOutputTokens.toLocaleString('en-US'),
            cost: preview.estimatedCostUsd.toFixed(2),
          })}
        </p>
        <details>
          <summary>{t('ai.previewSystem')}</summary>
          <pre className="ai-preview__message">{preview.system}</pre>
        </details>
        {preview.tables.map((table) => (
          <details key={table.table}>
            <summary>{table.table}</summary>
            <pre className="ai-preview__message">{table.user}</pre>
          </details>
        ))}
        <button type="button" className="button" onClick={onClose}>
          {t('ai.close')}
        </button>
      </div>
    </div>
  );
}

/** Who produced the AI suggestions, what is sent, generation with an optional own key, and Auto mode. */
export function AiPanel({ status, preview, progress, busy, error, autoAvailable, walkthrough, onPreview, onClosePreview, onGenerate, onAuto }: AiPanelProps) {
  const [dataPolicy, setDataPolicy] = useState<DataPolicy>('full');
  const [apiKey, setApiKey] = useState('');
  const [model, setModel] = useState<string | null>(null);
  const chosenModel = model ?? status.models.find((candidate) => candidate.isDefault)?.model ?? null;

  return (
    <section className="ai-panel" aria-labelledby="ai-panel-title">
      <h3 id="ai-panel-title" className="step-panel__title">
        {t('ai.title')}
      </h3>
      <RunSummary status={status} />
      {status.canGenerate ? (
        <form
          className="answer-form"
          onSubmit={(event) => {
            event.preventDefault();
            const key = apiKey.trim();
            setApiKey('');
            onGenerate(dataPolicy, chosenModel, key === '' ? null : key);
          }}
        >
          <p className="panel__hint">
            {status.configured ? t('ai.provider', { provider: status.configured.provider, model: status.configured.model }) : t('ai.noProvider')}
          </p>
          <fieldset disabled={busy}>
            <legend>{t('ai.dataPolicy')}</legend>
            {policies.map((policy) => (
              <label key={policy} className="answer-form__choice">
                <input
                  type="radio"
                  name="dataPolicy"
                  value={policy}
                  checked={dataPolicy === policy}
                  onChange={() => {
                    setDataPolicy(policy);
                  }}
                />
                <span>{t(`ai.dataPolicy.${policy}`)}</span>
              </label>
            ))}
            {status.models.length > 1 && (
              <label className="answer-form__field">
                {t('ai.model')}
                <select
                  value={chosenModel ?? ''}
                  onChange={(event) => {
                    setModel(event.target.value);
                  }}
                >
                  {status.models.map((candidate) => (
                    <option key={candidate.model} value={candidate.model}>
                      {modelLabel(candidate)}
                    </option>
                  ))}
                </select>
                <span className="panel__hint">{t('ai.modelHint')}</span>
              </label>
            )}
            <label className="answer-form__field">
              {t('ai.key')}
              <input
                type="password"
                autoComplete="off"
                value={apiKey}
                onChange={(event) => {
                  setApiKey(event.target.value);
                }}
              />
              <span className="panel__hint">{t('ai.keyHint')}</span>
            </label>
          </fieldset>
          <div className="ai-panel__actions">
            <button
              type="button"
              className="button"
              disabled={busy}
              onClick={() => {
                onPreview(dataPolicy, chosenModel);
              }}
            >
              {t('ai.preview')}
            </button>
            <button type="submit" className="button button--primary" disabled={busy || (!status.configured && apiKey.trim() === '')}>
              {t('ai.generate')}
            </button>
          </div>
        </form>
      ) : (
        <p className="panel__hint">{t('ai.locked')}</p>
      )}
      {progress && (
        <p className="panel__hint" aria-live="polite">
          {t('ai.generating', { done: progress.done, total: progress.total })}
        </p>
      )}
      {autoAvailable && (
        <div className="ai-panel__auto">
          <button type="button" className="button" disabled={busy} onClick={onAuto}>
            {t('ai.auto')}
          </button>
          <span className="panel__hint">{t(walkthrough ? 'ai.autoHint.explore' : 'ai.autoHint.build')}</span>
        </div>
      )}
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
      {preview && <PreviewDialog preview={preview} onClose={onClosePreview} />}
    </section>
  );
}
