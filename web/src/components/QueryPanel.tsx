import { useState, type SyntheticEvent } from 'react';
import type { AskRequest, QuestionsView } from '../api/query';
import { t } from '../i18n';

interface KeyFieldProps {
  apiKey: string;
  onChange: (value: string) => void;
}

/** A key the user brings: kept in memory only and sent with the requests that need it. */
export function KeyField({ apiKey, onChange }: KeyFieldProps) {
  return (
    <label className="answer-form__field">
      {t('query.key')}
      <input
        type="password"
        autoComplete="off"
        value={apiKey}
        onChange={(event) => {
          onChange(event.target.value);
        }}
      />
    </label>
  );
}

interface QueryPanelProps {
  questions: QuestionsView | null;
  selectedAnswerId: string | null;
  busy: boolean;
  error: string | null;
  apiKey: string;
  canContinue: boolean;
  onApiKey: (value: string) => void;
  onAsk: (request: AskRequest) => void;
  onShowAnswer: (id: string) => void;
  onContinue: () => void;
}

/** Step 5, left panel: ready-made questions (no AI call), the user's own question, and the questions asked so far. */
export function QueryPanel({ questions, selectedAnswerId, busy, error, apiKey, canContinue, onApiKey, onAsk, onShowAnswer, onContinue }: QueryPanelProps) {
  const [text, setText] = useState('');
  const [compare, setCompare] = useState(true);
  const serverModel = questions?.freeText.serverModel ?? false;
  const canAsk = text.trim().length > 0 && !busy && (serverModel || apiKey.trim().length > 0);

  const submit = (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (canAsk) onAsk({ question: text.trim(), ablation: compare });
  };

  return (
    <section className="step-panel query-panel" aria-labelledby="query-panel-title">
      <h3 id="query-panel-title" className="step-panel__title">
        {t('guidedStep.askQuestions')}
      </h3>
      <p className="panel__hint">{t('query.intro')}</p>
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
      {questions && questions.questions.length > 0 && (
        <>
          <h4 className="query-panel__heading">{t('query.ready')}</h4>
          <p className="panel__hint">{t('query.readyHint')}</p>
          <ul className="item-list">
            {questions.questions.map((question) => (
              <li key={question.id}>
                <button
                  type="button"
                  className="item-list__item"
                  disabled={busy}
                  onClick={() => {
                    onAsk({ questionId: question.id, ablation: true });
                  }}
                >
                  <span className="item-list__text">
                    <span className="item-list__name">{question.question}</span>
                    {question.precomputed && <span className="item-list__caption">{t('query.precomputed')}</span>}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      <h4 className="query-panel__heading">{t('query.own')}</h4>
      <p className="panel__hint">
        {serverModel
          ? t('query.ownServer', {
              remaining: questions?.freeText.remaining ?? 0,
              limit: questions?.freeText.limit ?? 0,
            })
          : t('query.ownKey')}
      </p>
      <form className="answer-form" onSubmit={submit}>
        {!serverModel && <KeyField apiKey={apiKey} onChange={onApiKey} />}
        <label className="answer-form__field">
          {t('query.label')}
          <textarea
            rows={2}
            maxLength={300}
            value={text}
            placeholder={t('query.placeholder')}
            onChange={(event) => {
              setText(event.target.value);
            }}
          />
        </label>
        <label className="answer-form__choice">
          <input
            type="checkbox"
            checked={compare}
            onChange={(event) => {
              setCompare(event.target.checked);
            }}
          />
          {t('query.compare')}
        </label>
        <button type="submit" className="button button--primary" disabled={!canAsk}>
          {t('query.ask')}
        </button>
      </form>
      {questions && questions.history.length > 0 && (
        <>
          <h4 className="query-panel__heading">{t('query.asked')}</h4>
          <ul className="item-list">
            {[...questions.history].reverse().map((answer) => (
              <li key={answer.id}>
                <button
                  type="button"
                  className={`item-list__item${selectedAnswerId === answer.id ? ' item-list__item--selected' : ''}`}
                  aria-pressed={selectedAnswerId === answer.id}
                  onClick={() => {
                    onShowAnswer(answer.id);
                  }}
                >
                  <span className="item-list__text">
                    <span className="item-list__name">{answer.question}</span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      {canContinue && (
        <button type="button" className="button button--primary step-panel__complete" disabled={busy} onClick={onContinue}>
          {t('query.continue')}
        </button>
      )}
    </section>
  );
}
