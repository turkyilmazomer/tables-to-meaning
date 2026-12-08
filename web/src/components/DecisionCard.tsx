import type { DecisionValue, GuidedStep, ImpactMark, MetricCheck, MetricFacts, MetricValue, StepItem } from '../api/guided';
import { formatNumber, t } from '../i18n';
import { roleLabel } from '../guided/format';
import { ClassifyForm, MetricForm, NameForm, RelationshipForm } from './AnswerForms';
import { ImpactList, markText } from './ImpactList';
import { RevealPanel } from './RevealPanel';
import { ontologyStatements } from '../guided/ontologyTerms';

interface DecisionCardProps {
  step: GuidedStep;
  item: StepItem;
  editable: boolean;
  busy: boolean;
  error: string | null;
  onSubmit: (answer: Partial<DecisionValue>) => void;
  onSkip: () => void;
  /** Computes a metric definition without saving it (step 4). */
  onCheck?: (grain: string, expression: string) => Promise<MetricCheck>;
  /** The step is completed: changing the answer recomputes later steps. */
  completed?: boolean;
  /** What the last change of this item did to later items. */
  impact?: ImpactMark[] | null;
  /** Keeps a marked decision as it is. */
  onDismiss?: () => void;
}

const noCheck = (): Promise<MetricCheck> => Promise.resolve({ value: null, sql: null, error: null });

/** The label a metric item is known by: the answer's, the rule's or a choice's, else its id. */
export function metricTitle(item: StepItem): string {
  return item.answer?.metric?.label ?? item.metric?.template?.label ?? item.metric?.choices[0]?.label ?? item.targetId;
}

function Facts({ item }: { item: StepItem }) {
  if (item.metric) {
    return <p className="facts__meta">{item.metric.custom ? t('metric.customNote') : t('metric.ruleNote')}</p>;
  }
  if (item.relationship) {
    const facts = item.relationship;
    return (
      <dl className="facts">
        <div>
          <dt>{t('facts.connects')}</dt>
          <dd>
            {facts.fromLabel} → {facts.toLabel}
          </dd>
        </div>
        <div>
          <dt>{item.kind === 'linkTable' ? t('facts.linkColumns') : t('facts.foreignKey')}</dt>
          <dd>
            <code>{facts.columns.join(', ')}</code>
          </dd>
        </div>
        {facts.selfReference && <p className="facts__note">{t('facts.selfReference')}</p>}
        {facts.targetIsEnumeration && <p className="facts__note">{t('facts.enumerationTarget')}</p>}
        {facts.inferred && <p className="facts__note">{t('facts.inferred')}</p>}
      </dl>
    );
  }
  const table = item.table;
  if (!table) return null;
  return (
    <div className="facts">
      <p className="facts__meta">
        {t('detail.rows', { value: formatNumber(table.rowCount) })}
        {table.role !== 'concept' && <> · {roleLabel(table.role)}</>}
      </p>
      <table className="source-table">
        <tbody>
          {table.columns.map((column) => (
            <tr key={column.name}>
              <th scope="row">
                <code>{column.name}</code>
              </th>
              <td className="facts__type">{column.declaredType}</td>
              <td>
                {column.primaryKey && <span className="badge">{t('column.primaryKey')}</span>}
                {column.foreignKey && <span className="badge badge--muted">{t('column.foreignKey')}</span>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {table.outgoing.length > 0 && <p className="facts__meta">{t('facts.references', { list: table.outgoing.join('; ') })}</p>}
      {table.incoming.length > 0 && <p className="facts__meta">{t('facts.referencedBy', { list: table.incoming.join(', ') })}</p>}
    </div>
  );
}

/**
 * Says whose answer the form holds. After "show the suggestion" (or Auto mode) the form is filled in from a suggestion:
 * the label keeps that apart from a decision the user made, until the user changes it.
 */
function DecisionHeading({ item }: { item: StepItem }) {
  const reveal = item.reveal;
  const appliedMatch = reveal ? (reveal.appliedSource === 'llm' ? reveal.llmMatch : reveal.suggestionMatch) : null;
  const filledIn = item.status === 'skipped' && appliedMatch?.isMatch === true && item.byAssistant !== true;
  const tag = () => {
    if (item.status === 'pending') return null;
    if (item.byAssistant === true) return <span className="source-tag source-tag--assistant">{t('decision.byAssistant')}</span>;
    if (filledIn) return <span className="source-tag source-tag--suggestion">{t(reveal?.appliedSource === 'llm' ? 'decision.filledIn.llm' : 'decision.filledIn.rule')}</span>;
    if (item.status === 'skipped') return <span className="source-tag source-tag--suggestion">{t('decision.notScored')}</span>;
    return <span className="source-tag source-tag--you">{t('decision.you')}</span>;
  };
  return (
    <div className="decision-card__heading">
      <h4 className="section-label">{t('decision.heading')}</h4>
      {tag()}
      {filledIn && <p className="decision-card__filled">{t('decision.filledIn.note')}</p>}
    </div>
  );
}

/** Decide → see our suggestion → read the walkthrough note. */
export function DecisionCard({ step, item, editable, busy, error, onSubmit, onSkip, onCheck = noCheck, completed = false, impact = null, onDismiss }: DecisionCardProps) {
  const pending = item.status === 'pending';
  const formProps = {
    current: item.answer,
    disabled: !editable || busy,
    submitLabel: pending ? t('form.submit') : t('form.update'),
    onSubmit,
  };
  const statements = ontologyStatements(item.targetId, item.answer, item.relationship);

  return (
    <article className="decision-card inspector" aria-labelledby="decision-card-title">
      <header className="inspector__head">
        <p className="section-label">{t(`inspector.kind.${item.kind}`)}</p>
        <h3 id="decision-card-title" className="decision-card__title">
          {item.metric ? metricTitle(item) : item.targetId}
        </h3>
        {item.mark && (
          <div className={`impact impact--${item.mark.kind}`} role="status">
            {markText(item.mark)}{' '}
            {onDismiss && item.status !== 'pending' && (
              <button type="button" className="button button--small" disabled={busy} onClick={onDismiss}>
                {t('impact.dismiss')}
              </button>
            )}
          </div>
        )}
        {completed && editable && <p className="inspector__note">{t('step.editCompleted')}</p>}
      </header>
      <section className="inspector__section" aria-labelledby="inspector-source">
        <h4 id="inspector-source" className="section-label">
          {t('inspector.source')}
        </h4>
        <Facts item={item} />
      </section>
      <section className="inspector__section inspector__section--decision">
        {pending && editable && !item.metric?.custom && <p className="decision-card__your-turn">{t('decision.yourTurn')}</p>}
        <DecisionHeading item={item} />
        <div key={`${item.targetId}:${item.status}`}>
          {step === 'classifyTables' && <ClassifyForm {...formProps} />}
          {step === 'nameConcepts' && <NameForm {...formProps} suggestedColumnLabels={item.reveal?.llmSuggestion?.proposedValue.name?.columnLabels ?? null} />}
          {step === 'defineRelationships' && item.relationship && <RelationshipForm {...formProps} facts={item.relationship} />}
          {step === 'defineMetrics' && item.metric && <MetricForm {...formProps} facts={item.metric} onCheck={onCheck} />}
        </div>
        {pending && editable && !item.metric?.custom && (
          <button type="button" className="button decision-card__skip" disabled={busy} onClick={onSkip}>
            {t('form.showSuggestion')}
          </button>
        )}
        {error && (
          <p role="alert" className="decision-card__error">
            {error}
          </p>
        )}
        {item.status === 'skipped' && <p className="inspector__note">{t('reveal.skippedNote')}</p>}
      </section>
      {item.reveal && !item.metric?.custom && (
        <section className="inspector__section" aria-labelledby="inspector-why">
          <h4 id="inspector-why" className="section-label">
            {t('inspector.why')}
          </h4>
          <RevealPanel reveal={item.reveal} />
        </section>
      )}
      {!pending && statements.length > 0 && (
        <section className="inspector__section" aria-labelledby="inspector-becomes">
          <h4 id="inspector-becomes" className="section-label">
            {t('inspector.becomes')}
          </h4>
          <dl className="becomes">
            {statements.map((statement) => (
              <div key={`${statement.term}:${statement.text}`} className="becomes__row">
                <dt>
                  <code>{statement.term}</code>
                </dt>
                <dd>{statement.text}</dd>
              </div>
            ))}
          </dl>
        </section>
      )}
      {impact && (
        <section className="inspector__section">
          <ImpactList marks={impact} />
        </section>
      )}
    </article>
  );
}

interface NewMetricCardProps {
  facts: MetricFacts;
  busy: boolean;
  error: string | null;
  onAdd: (metric: MetricValue) => void;
  onCheck: (grain: string, expression: string) => Promise<MetricCheck>;
  onCancel: () => void;
}

/** A metric of the user's own: same form, added as a new item (not scored). */
export function NewMetricCard({ facts, busy, error, onAdd, onCheck, onCancel }: NewMetricCardProps) {
  return (
    <article className="decision-card" aria-labelledby="new-metric-title">
      <h3 id="new-metric-title" className="decision-card__title">
        {t('metric.addTitle')}
      </h3>
      <p className="facts__meta">{t('metric.customNote')}</p>
      <MetricForm
        current={null}
        disabled={busy}
        submitLabel={t('metric.add')}
        facts={facts}
        onCheck={onCheck}
        onSubmit={(answer) => {
          if (answer.metric) onAdd(answer.metric);
        }}
      />
      <button type="button" className="button decision-card__skip" onClick={onCancel}>
        {t('ai.close')}
      </button>
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
    </article>
  );
}
