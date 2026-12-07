import { useEffect, useState, type SyntheticEvent } from 'react';
import { fetchStep, type DecisionValue, type GuidedStep } from '../api/guided';
import type { BreakView, DecisionChange } from '../api/query';
import type { Ontology } from '../api/types';
import { t } from '../i18n';
import { formatAnswer } from '../guided/format';
import { ImpactList } from './ImpactList';
import { KeyField } from './KeyField';
import { Comparison } from './QueryTraceView';

interface ChangeEditorProps {
  sessionId: string;
  step: GuidedStep;
  targetId: string;
  busy: boolean;
  onRun: (change: DecisionChange) => void;
}

/** Edits one decision for a what-if run, starting from the session's current answer. */
export function ChangeEditor({ sessionId, step, targetId, busy, onRun }: ChangeEditorProps) {
  const [current, setCurrent] = useState<DecisionValue | null>(null);
  const [text, setText] = useState('');
  const [chain, setChain] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    fetchStep(sessionId, step, controller.signal)
      .then((view) => {
        const answer = view.items.find((item) => item.targetId === targetId)?.answer ?? null;
        setCurrent(answer);
        setText(answer?.metric?.expression ?? answer?.relationship?.name ?? answer?.name?.label ?? '');
        setChain(answer?.relationship?.inferChain ?? false);
      })
      .catch(() => {
        setCurrent(null);
      });
    return () => {
      controller.abort();
    };
  }, [sessionId, step, targetId]);

  const value = (): Partial<DecisionValue> | null => {
    if (current?.metric) return { metric: { ...current.metric, expression: text, result: null } };
    if (current?.relationship)
      return {
        relationship: {
          ...current.relationship,
          name: text,
          inferChain: chain,
        },
      };
    if (current?.name) return { name: { ...current.name, label: text } };
    return null;
  };

  const submit = (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    const changed = value();
    if (changed) onRun({ step, targetId, value: changed });
  };

  const fieldLabel = current?.metric ? t('breakIt.expression') : current?.relationship ? t('breakIt.relationshipName') : t('breakIt.label');
  return (
    <form className="answer-form" onSubmit={submit}>
      <p className="facts__meta">
        {t(`guidedStep.${step}`)} · {targetId}
      </p>
      <label className="answer-form__field">
        {fieldLabel}
        {current?.metric ? (
          <textarea
            rows={3}
            value={text}
            onChange={(event) => {
              setText(event.target.value);
            }}
          />
        ) : (
          <input
            value={text}
            onChange={(event) => {
              setText(event.target.value);
            }}
          />
        )}
      </label>
      {current?.relationship && (
        <label className="answer-form__choice">
          <input
            type="checkbox"
            checked={chain}
            onChange={(event) => {
              setChain(event.target.checked);
            }}
          />
          {t('breakIt.chain')}
        </label>
      )}
      <button type="submit" className="button button--primary" disabled={busy || current === null}>
        {t('breakIt.try')}
      </button>
    </form>
  );
}

interface BreakResultProps {
  result: BreakView;
  busy: boolean;
  apiKey: string;
  onApiKey: (value: string) => void;
  onRetry: () => void;
  onKeep: () => void;
  onDiscard: () => void;
  /** The decisions that were changed for this run. */
  changes?: DecisionChange[];
}

/** One changed decision: where it is and its new value. */
function ChangeLine({ change }: { change: DecisionChange }) {
  const value = { role: null, name: null, relationship: null, ...change.value };
  return (
    <li className="break-change">
      <span className="break-change__where">
        {t(`guidedStep.${change.step}`)} · <code>{change.targetId}</code>
      </span>
      <span className="break-change__value">{formatAnswer(value)}</span>
    </li>
  );
}

/**
 * Before and after a what-if change: the change itself, whether the result changed, the two queries and results, and
 * what it does to later decisions. Nothing is saved unless the user keeps the change and confirms it.
 */
export function BreakResult({ result, busy, apiKey, onApiKey, onRetry, onKeep, onDiscard, changes = [] }: BreakResultProps) {
  const [confirming, setConfirming] = useState(false);
  return (
    <div className="break-result">
      {changes.length > 0 && (
        <section className="inspector__section" aria-labelledby="break-change-title">
          <h4 id="break-change-title" className="section-label">
            {t('breakIt.theChange')}
          </h4>
          <ul className="break-changes">
            {changes.map((change) => (
              <ChangeLine key={`${change.step}:${change.targetId}`} change={change} />
            ))}
          </ul>
          {result.changedElements.length > 0 && <p className="facts__meta">{t('breakIt.changed', { list: result.changedElements.join(', ') })}</p>}
        </section>
      )}
      {result.after ? (
        <section className="inspector__section">
          <p className={`break-result__verdict break-result__verdict--${result.resultChanged ? 'changed' : 'same'}`} role="status">
            {result.resultChanged ? t('breakIt.resultChanged') : t('breakIt.resultSame')}
          </p>
          <p className="facts__meta">{result.resultChanged ? t('breakIt.resultChangedWhy') : t('breakIt.resultSameWhy')}</p>
          <Comparison left={result.before} right={result.after} leftTitle={t('breakIt.before')} rightTitle={t('breakIt.after')} />
        </section>
      ) : (
        <div className="answer-form">
          <p className="panel__hint">{t('breakIt.needsModel')}</p>
          <KeyField apiKey={apiKey} onChange={onApiKey} need={t('key.need.breakIt')} />
          <button type="button" className="button button--primary" disabled={busy || apiKey.trim().length === 0} onClick={onRetry}>
            {t('breakIt.try')}
          </button>
        </div>
      )}
      {changes.length === 0 && result.changedElements.length > 0 && <p className="facts__meta">{t('breakIt.changed', { list: result.changedElements.join(', ') })}</p>}
      <section className="inspector__section">
        <h4 className="section-label">{t('breakIt.marks')}</h4>
        <ImpactList marks={result.marks} />
      </section>
      {confirming ? (
        <div className="break-confirm" role="alertdialog" aria-labelledby="break-confirm-text">
          <p id="break-confirm-text">{t('breakIt.confirm')}</p>
          <div className="answer-card__actions">
            <button type="button" className="button button--danger" disabled={busy} onClick={onKeep}>
              {t('breakIt.confirmKeep')}
            </button>
            <button
              type="button"
              className="button"
              disabled={busy}
              onClick={() => {
                setConfirming(false);
              }}
            >
              {t('breakIt.cancel')}
            </button>
          </div>
        </div>
      ) : (
        <div className="answer-card__actions break-result__actions">
          <button type="button" className="button button--primary" disabled={busy} onClick={onDiscard}>
            {t('breakIt.discard')}
          </button>
          <button
            type="button"
            className="button"
            disabled={busy}
            onClick={() => {
              setConfirming(true);
            }}
          >
            {t('breakIt.keep')}
          </button>
        </div>
      )}
    </div>
  );
}

interface BreakCardProps {
  sessionId: string;
  ontology: Ontology | null;
  title: string;
  edit: { step: GuidedStep; targetId: string } | null;
  result: BreakView | null;
  busy: boolean;
  apiKey: string;
  onApiKey: (value: string) => void;
  onRun: (change: DecisionChange | null) => void;
  onKeep: () => void;
  onDiscard: () => void;
  changes?: DecisionChange[];
}

/** Step 6, right panel: the change being tried and its result. */
export function BreakCard({ sessionId, title, edit, result, busy, apiKey, onApiKey, onRun, onKeep, onDiscard, changes = [] }: BreakCardProps) {
  return (
    <article className="decision-card break-card" aria-labelledby="break-card-title">
      <h3 id="break-card-title" className="decision-card__title">
        {title}
      </h3>
      {edit && !result && <ChangeEditor sessionId={sessionId} step={edit.step} targetId={edit.targetId} busy={busy} onRun={onRun} />}
      {result && (
        <BreakResult
          result={result}
          busy={busy}
          apiKey={apiKey}
          onApiKey={onApiKey}
          onRetry={() => {
            onRun(null);
          }}
          onKeep={onKeep}
          onDiscard={onDiscard}
          changes={changes}
        />
      )}
    </article>
  );
}
