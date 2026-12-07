import { useState, type ReactNode, type SyntheticEvent } from 'react';
import type { AskRequest, QuestionsView } from '../api/query';
import { t } from '../i18n';
import { KeyField } from './KeyField';
import { EnglishContentNote } from './LanguageSwitch';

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
  /** Connecting the user's own agent (MCP). */
  agent?: ReactNode;
}

/** Step 5, left panel: ready-made questions (no AI call), the user's own question, and the questions asked so far. */
export function QueryPanel({ questions, selectedAnswerId, busy, error, apiKey, canContinue, onApiKey, onAsk, onShowAnswer, onContinue, agent = null }: QueryPanelProps) {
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
        <div className="ready-questions">
          <h4 className="query-panel__heading">{t('query.ready')}</h4>
          <p className="panel__hint">{t('query.readyHint')}</p>
          <EnglishContentNote />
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
        </div>
      )}
      <h4 className="query-panel__heading">{t('query.own')}</h4>
      {serverModel && (
        <p className="panel__hint">
          {t('query.ownServer', {
            remaining: questions?.freeText.remaining ?? 0,
            limit: questions?.freeText.limit ?? 0,
          })}
        </p>
      )}
      <form className="answer-form" onSubmit={submit}>
        {!serverModel && <KeyField apiKey={apiKey} onChange={onApiKey} need={t('key.need.questions')} />}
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
                    {answer.source === 'agent' && <span className="item-list__caption">{t('agent.fromAgent')}</span>}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      {agent}
      {canContinue && (
        <button type="button" className="button button--primary step-panel__complete" disabled={busy} onClick={onContinue}>
          {t('query.continue')}
        </button>
      )}
    </section>
  );
}
