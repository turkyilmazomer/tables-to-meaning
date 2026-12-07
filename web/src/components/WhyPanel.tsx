import type { Premise, Why } from '../api/knowledgeGraph';
import { isMessageKey, t } from '../i18n';
import { Icon } from './Icon';

interface WhyPanelProps {
  why: Why | null;
  loading: boolean;
  error: string | null;
  onExplain: (tripleId: string) => void;
  onClose: () => void;
}

const prefixes: readonly (readonly [string, string])[] = [
  ['http://www.w3.org/1999/02/22-rdf-syntax-ns#', 'rdf:'],
  ['http://www.w3.org/2000/01/rdf-schema#', 'rdfs:'],
  ['http://www.w3.org/2002/07/owl#', 'owl:'],
  ['http://www.w3.org/2004/02/skos/core#', 'skos:'],
  ['http://www.w3.org/2001/XMLSchema#', 'xsd:'],
];

/** A readable label: the server's label, or the IRI with a standard vocabulary prefix (rdf:type, owl:TransitiveProperty). */
export function label(why: Why, iri: string): string {
  const known = why.labels[iri];
  if (known && known !== iri) return known;
  const prefix = prefixes.find(([namespace]) => iri.startsWith(namespace));
  return prefix ? prefix[1] + iri.slice(prefix[0].length) : iri;
}

/** The rule's explanation from the UI resources, with the parameters as labels. */
export function ruleExplanation(why: Why): string {
  const values = Object.fromEntries(Object.entries(why.parameters).map(([name, iri]) => [name, label(why, iri)]));
  const key = `rule.${why.rule}.explanation`;
  return isMessageKey(key) ? t(key, values) : why.rule;
}

function ruleTitle(rule: string): string {
  const key = `rule.${rule}.title`;
  return isMessageKey(key) ? t(key) : rule;
}

function Triple({ why, triple }: { why: Why; triple: Premise['triple'] }) {
  return (
    <span className="triple">
      <span className="triple__part">{label(why, triple.subject)}</span>
      <em className="triple__predicate">{label(why, triple.predicate)}</em>
      <span className="triple__part">{triple.isLiteral ? `"${triple.value}"` : label(why, triple.value)}</span>
    </span>
  );
}

function PremiseItem({ why, premise, onExplain }: { why: Why; premise: Premise; onExplain: (tripleId: string) => void }) {
  return (
    <li className={`derivation__step why-premise why-premise--${premise.origin}`}>
      <span className={`source-tag source-tag--origin-${premise.origin}`}>{t(`origin.${premise.origin}`)}</span>
      <Triple why={why} triple={premise.triple} />
      {premise.source && (
        <p className="why-premise__source">
          <span className="visually-hidden">{t('why.source', { table: premise.source.table, key: premise.source.key, column: premise.source.column ?? '—' })}</span>
          <span className="chip chip--static" aria-hidden="true">
            {premise.source.table}
          </span>
          <span className="chip chip--static" aria-hidden="true">
            {t('why.row', { key: premise.source.key })}
          </span>
          {premise.source.column && (
            <span className="chip chip--static" aria-hidden="true">
              {t('why.column', { column: premise.source.column })}
            </span>
          )}
        </p>
      )}
      {premise.decision && <p className="why-premise__decision">{t('why.decision', { step: t(`guidedStep.${premise.decision.step}`), target: premise.decision.targetId })}</p>}
      {premise.origin === 'inferred' && (
        <button
          type="button"
          className="button button--small"
          onClick={() => {
            onExplain(premise.triple.id);
          }}
        >
          {t('why.explainPremise')}
        </button>
      )}
    </li>
  );
}

/**
 * "Why?": a derivation read top to bottom: the premises (rows of the database, statements of the ontology, earlier
 * inferences), the rule that combined them, and the inferred statement. Only what the server returns is shown.
 */
export function WhyPanel({ why, loading, error, onExplain, onClose }: WhyPanelProps) {
  return (
    <article className="decision-card why-panel inspector" aria-labelledby="why-title">
      <header className="inspector__head why-panel__head">
        <div>
          <p className="section-label">{t('why.eyebrow')}</p>
          <h3 id="why-title" className="decision-card__title">
            {t('why.title')}
          </h3>
        </div>
        <button type="button" className="icon-button" aria-label={t('ai.close')} title={t('ai.close')} onClick={onClose}>
          <Icon name="close" size={16} />
        </button>
      </header>
      {loading && <p className="panel__hint">{t('kg.loading')}</p>}
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
      {why && (
        <ol className="derivation">
          <li className="derivation__group">
            <h4 className="section-label">{t('why.premises')}</h4>
            <ul className="why-premises">
              {why.premises.map((premise) => (
                <PremiseItem key={premise.triple.id} why={why} premise={premise} onExplain={onExplain} />
              ))}
            </ul>
          </li>
          <li className="derivation__group derivation__rule">
            <h4 className="section-label">{t('why.rule')}</h4>
            <p className="derivation__rule-title">
              {ruleTitle(why.rule)} <code className="source-tag source-tag--rule">{why.rule}</code>
            </p>
            <p className="reveal__explanation">{ruleExplanation(why)}</p>
            {why.ruleDefinition && (
              <details className="why-panel__definition">
                <summary>{t('why.definition')}</summary>
                <pre className="metric-check__sql">{why.ruleDefinition}</pre>
              </details>
            )}
          </li>
          <li className="derivation__group derivation__conclusion">
            <h4 className="section-label">{t('why.conclusion')}</h4>
            <p className="why-panel__triple">
              <Triple why={why} triple={why.triple} />
            </p>
          </li>
        </ol>
      )}
    </article>
  );
}
