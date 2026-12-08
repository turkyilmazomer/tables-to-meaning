import type { QuestionsView } from '../api/query';
import type { Ontology } from '../api/types';
import { decisionOf } from '../guided/queryFormat';
import { t } from '../i18n';
import { sampleText } from '../i18n/sampleContent';

/** What Break it runs: a prepared scenario of a ready-made question, or a change to one element of an asked question. */
export type BreakTarget = { kind: 'scenario'; questionId: string; scenarioId: string } | { kind: 'edit'; askedId: string; elementId: string };

interface BreakItPanelProps {
  questions: QuestionsView | null;
  ontology: Ontology | null;
  selectedAskedId: string | null;
  busy: boolean;
  error: string | null;
  /** A change was just kept as the user's decision. */
  kept?: boolean;
  onSelectAsked: (askedId: string) => void;
  onRun: (target: BreakTarget) => void;
}

/** Step 6, left panel: prepared changes, and the elements an asked question depends on. */
export function BreakItPanel({ questions, ontology, selectedAskedId, busy, error, kept = false, onSelectAsked, onRun }: BreakItPanelProps) {
  const scenarios = (questions?.scenarios ?? []).flatMap((scenario) =>
    scenario.questionIds.map((questionId) => ({
      scenario,
      questionId,
      question: questions?.questions.find((candidate) => candidate.id === questionId)?.question ?? questionId,
    })),
  );
  const asked = questions?.history ?? [];
  const selected = asked.find((answer) => answer.id === selectedAskedId) ?? null;
  const trace = selected?.ontology.trace;
  const dependencies = trace
    ? [...new Set([...trace.links.map((link) => link.elementId), ...trace.paths.flatMap((path) => path.steps.map((step) => step.propertyId))])].filter(
        (elementId) => decisionOf(ontology, elementId) !== null,
      )
    : [];
  const label = (elementId: string) =>
    trace?.links.find((link) => link.elementId === elementId)?.label ??
    ontology?.objectProperties.find((property) => property.id === elementId)?.label ??
    elementId;

  return (
    <section className="step-panel break-panel" aria-labelledby="break-panel-title">
      <h3 id="break-panel-title" className="step-panel__title">
        {t('guidedStep.breakIt')}
      </h3>
      <p className="panel__hint">{t('breakIt.intro')}</p>
      {scenarios.length > 0 && (
        <>
          <h4 className="query-panel__heading">{t('breakIt.scenarios')}</h4>
          <ul className="item-list">
            {scenarios.map(({ scenario, questionId, question }) => (
              <li key={`${scenario.id}:${questionId}`}>
                <button
                  type="button"
                  className="item-list__item"
                  disabled={busy}
                  onClick={() => {
                    onRun({
                      kind: 'scenario',
                      questionId,
                      scenarioId: scenario.id,
                    });
                  }}
                >
                  <span className="item-list__text">
                    <span className="item-list__name">{sampleText(scenario.title)}</span>
                    <span className="item-list__caption">{sampleText(question)}</span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      <h4 className="query-panel__heading">{t('breakIt.question')}</h4>
      {asked.length === 0 ? (
        <p className="facts__meta">{t('breakIt.empty')}</p>
      ) : (
        <label className="answer-form__field">
          {t('breakIt.choose')}
          <select
            value={selectedAskedId ?? ''}
            onChange={(event) => {
              onSelectAsked(event.target.value);
            }}
          >
            <option value="" disabled>
              {t('breakIt.choose')}
            </option>
            {[...asked].reverse().map((answer) => (
              <option key={answer.id} value={answer.id}>
                {sampleText(answer.question)}
              </option>
            ))}
          </select>
        </label>
      )}
      {selected && dependencies.length > 0 && (
        <>
          <h4 className="query-panel__heading">{t('breakIt.dependencies')}</h4>
          <ul className="item-list">
            {dependencies.map((elementId) => (
              <li key={elementId}>
                <button
                  type="button"
                  className="item-list__item"
                  disabled={busy}
                  onClick={() => {
                    onRun({ kind: 'edit', askedId: selected.id, elementId });
                  }}
                >
                  <span className="item-list__text">
                    <span className="item-list__name">{label(elementId)}</span>
                    <span className="item-list__caption">{t('breakIt.change')}</span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      {kept && (
        <p role="status" className="break-kept">
          {t('breakIt.kept')}
        </p>
      )}
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
    </section>
  );
}
