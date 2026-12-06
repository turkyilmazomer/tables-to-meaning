import type { AnswerView } from '../api/query';
import type { Ontology } from '../api/types';
import { t } from '../i18n';
import { Comparison, TraceStages, useStages } from './QueryTraceView';

interface AnswerCardProps {
  answer: AnswerView;
  ontology: Ontology | null;
  busy: boolean;
  /** Called with the trace stage shown (the graph highlights the path from stage 2). */
  stage: number;
  onReplay: () => void;
  onAskAgain: () => void;
  onClose: () => void;
}

/** The answer to a question: the query trace, stage by stage, and the comparison with the schema-only answer. */
export function AnswerCard({ answer, ontology, busy, stage, onReplay, onAskAgain, onClose }: AnswerCardProps) {
  return (
    <article className="decision-card answer-card" aria-labelledby="answer-card-title">
      <h3 id="answer-card-title" className="decision-card__title">
        {answer.question}
      </h3>
      <TraceStages view={answer.ontology} ontology={ontology} stage={stage} />
      {answer.schemaOnly && stage >= 4 && (
        <Comparison left={answer.ontology} right={answer.schemaOnly} leftTitle={t('query.withOntology')} rightTitle={t('query.schemaOnly')} />
      )}
      <div className="answer-card__actions">
        <button type="button" className="button" onClick={onReplay}>
          {t('query.replay')}
        </button>
        {answer.questionId && answer.ontology.freshness === 'stale' && (
          <button type="button" className="button" disabled={busy} onClick={onAskAgain}>
            {t('query.again')}
          </button>
        )}
        <button type="button" className="button" onClick={onClose}>
          {t('query.close')}
        </button>
      </div>
    </article>
  );
}

export { useStages };
