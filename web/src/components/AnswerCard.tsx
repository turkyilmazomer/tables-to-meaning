import type { AnswerView } from '../api/query';
import type { Ontology } from '../api/types';
import { t } from '../i18n';
import { sampleText } from '../i18n/sampleContent';
import { Icon } from './Icon';
import { Comparison, contribution, TraceStages, useStages, VerdictChip } from './QueryTraceView';

interface AnswerCardProps {
  answer: AnswerView;
  ontology: Ontology | null;
  busy: boolean;
  /** Called with the trace stage shown (the graph highlights the path from stage 2). */
  stage: number;
  onReplay: () => void;
  onAskAgain: () => void;
  onClose: () => void;
  /** The details panel is widened so the comparison sits side by side. */
  wide?: boolean;
  onToggleWide?: () => void;
}

/**
 * The answer to a question as a journey: the question, the concepts it was linked to, the path in the ontology, the
 * SQL and the guard, the result, and how the schema-only answer compares (with what the ontology gave the query).
 */
export function AnswerCard({ answer, ontology, busy, stage, onReplay, onAskAgain, onClose, wide = false, onToggleWide }: AnswerCardProps) {
  const schemaOnly = answer.schemaOnly;
  const gave = schemaOnly ? contribution(answer.ontology, schemaOnly, ontology) : null;
  return (
    <article className="decision-card answer-card inspector" aria-labelledby="answer-card-title">
      <header className="inspector__head answer-card__head">
        <div className="answer-card__heading">
          <p className="section-label">{t('query.answerEyebrow')}</p>
          <h3 id="answer-card-title" className="decision-card__title">
            {sampleText(answer.question)}
          </h3>
        </div>
        <button type="button" className="icon-button" aria-label={t('query.close')} title={t('query.close')} onClick={onClose}>
          <Icon name="close" size={16} />
        </button>
        <div className="answer-card__summary">
          <VerdictChip title={t('query.withOntology')} view={answer.ontology} />
          {schemaOnly && <VerdictChip title={t('query.schemaOnly')} view={schemaOnly} />}
          <span className="answer-card__actions">
            <button type="button" className="button button--small" onClick={onReplay}>
              {t('query.replay')}
            </button>
            {answer.questionId && answer.ontology.freshness === 'stale' && (
              <button type="button" className="button button--small" disabled={busy} onClick={onAskAgain}>
                {t('query.again')}
              </button>
            )}
          </span>
        </div>
      </header>
      <TraceStages view={answer.ontology} ontology={ontology} stage={stage} />
      {schemaOnly && gave && stage >= 4 && (
        <div className="answer-card__compare">
          {onToggleWide && (
            <button type="button" className="button button--small answer-card__wide" aria-pressed={wide} onClick={onToggleWide}>
              {wide ? t('query.stacked') : t('query.sideBySide')}
            </button>
          )}
          <Comparison
            left={answer.ontology}
            right={schemaOnly}
            leftTitle={t('query.withOntology')}
            rightTitle={t('query.schemaOnly')}
            intro={
              <div className="contribution">
                {gave.summary && <p className="contribution__summary">{gave.summary}</p>}
                {gave.items.length > 0 && (
                  <>
                    <p className="contribution__title">{t('query.gave.title')}</p>
                    <ul className="contribution__list">
                      {gave.items.map((item) => (
                        <li key={item}>{item}</li>
                      ))}
                    </ul>
                  </>
                )}
              </div>
            }
          />
        </div>
      )}
    </article>
  );
}

export { useStages };
