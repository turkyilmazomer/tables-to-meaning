import { useState } from 'react';
import type { AskRequest, QuestionsView } from '../api/query';
import { t } from '../i18n';
import { sampleText } from '../i18n/sampleContent';
import { Icon } from './Icon';

/** How many ready-made questions show before "Show all" (questions with a measured difference always show). */
export const shownQuestions = 5;

interface QueryPanelProps {
  questions: QuestionsView | null;
  selectedAnswerId: string | null;
  busy: boolean;
  error: string | null;
  canContinue: boolean;
  onAsk: (request: AskRequest) => void;
  onShowAnswer: (id: string) => void;
  onContinue: () => void;
  /** The question bar, when it is shown here (narrow screens) rather than under the columns. */
  /** Questions where the ontology made the measured difference. */
  differenceIds?: ReadonlySet<string>;
  /** The sample was measured and no ready-made question showed a difference. */
  noDifference?: boolean;
  /** Opens the panel for asking with your own AI assistant over MCP. */
  onOpenAssistant?: () => void;
}

/** Step 5, left panel: ready-made questions (no AI call), where to ask your own, and the questions asked so far. */
export function QueryPanel({ questions, selectedAnswerId, busy, error, canContinue, onAsk, onShowAnswer, onContinue, differenceIds = new Set<string>(), noDifference = false, onOpenAssistant }: QueryPanelProps) {
  const [showAll, setShowAll] = useState(false);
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
          {noDifference && <p className="notice">{t('query.noDifference')}</p>}
          <ul className="item-list">
            {questions.questions.filter((question, index) => showAll || index < shownQuestions || differenceIds.has(question.id)).map((question) => (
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
                    <span className="item-list__name">{sampleText(question.question)}</span>
                    {differenceIds.has(question.id) && <span className="item-list__caption item-list__caption--difference">{t('query.differs')}</span>}
                  </span>
                </button>
              </li>
            ))}
          </ul>
          {questions.questions.length > shownQuestions && (
            <button
              type="button"
              className="button button--quiet button--small ready-questions__more"
              aria-expanded={showAll}
              onClick={() => {
                setShowAll(!showAll);
              }}
            >
              {showAll ? t('query.showFewer') : t('query.showAll', { count: questions.questions.length })}
            </button>
          )}
        </div>
      )}
      <div className="query-panel__own">
        <h4 className="query-panel__heading">{t('query.own')}</h4>
        <p className="query-panel__own-text">{t('query.ownWithAssistant')}</p>
        {onOpenAssistant && (
          <button type="button" className="button" onClick={onOpenAssistant}>
            <Icon name="plug" size={14} />
            {t('query.openAssistant')}
          </button>
        )}
      </div>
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
                    <span className="item-list__name">{sampleText(answer.question)}</span>
                    {answer.source === 'agent' && <span className="item-list__caption">{t('agent.fromAgent')}</span>}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      {canContinue && (
        <div className="query-panel__continue">
          <button type="button" className="button button--primary step-panel__complete" disabled={busy} onClick={onContinue}>
            {t('query.continue')}
          </button>
        </div>
      )}
    </section>
  );
}
