import { useEffect, useState } from 'react';
import type { QueryPath, QueryRows, QueryTrace, TraceView } from '../api/query';
import type { Ontology } from '../api/types';
import { errorText, t } from '../i18n';
import { diffSql, type DiffToken } from '../guided/sqlDiff';
import { formatValue, highlightPhrases, pathCandidates, pathText } from '../guided/queryFormat';

/** The four stages of a trace: concepts, path, query, result. */
export const traceStages = 4;
const stageDelayMs = 450;
const maxRowsShown = 20;

function reducedMotion(): boolean {
  return typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
}

/** Reveals the stages one after another (all at once when the user prefers reduced motion); restarts when `key` changes. */
export function useStages(key: string): { stage: number; replay: () => void } {
  const [run, setRun] = useState(0);
  const [progress, setProgress] = useState({
    key: '',
    run: 0,
    stage: traceStages,
  });
  const reduced = reducedMotion();

  useEffect(() => {
    if (reduced) return;
    const timers = Array.from({ length: traceStages - 1 }, (_, index) =>
      window.setTimeout(
        () => {
          setProgress({ key, run, stage: index + 2 });
        },
        stageDelayMs * (index + 1),
      ),
    );
    return () => {
      timers.forEach((timer) => {
        window.clearTimeout(timer);
      });
    };
  }, [key, run, reduced]);

  const current = progress.key === key && progress.run === run ? progress.stage : 1;
  return {
    stage: reduced ? traceStages : current,
    replay: () => {
      setRun((value) => value + 1);
    },
  };
}

export function ResultTable({ rows }: { rows: QueryRows }) {
  return (
    <div className="result-table">
      <p className="facts__meta">
        {t('query.rows', { count: rows.rows.length })}
        {rows.truncated && <> · {t('query.truncated', { count: rows.rows.length })}</>}
      </p>
      <table>
        <thead>
          <tr>
            {rows.columns.map((column) => (
              <th key={column} scope="col">
                {column}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.rows.slice(0, maxRowsShown).map((row, index) => (
            <tr key={index}>
              {row.map((value, column) => (
                <td key={column}>{formatValue(value)}</td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function Verdict({ view }: { view: TraceView }) {
  if (!view.verdict) return null;
  return (
    <p className={`verdict verdict--${view.verdict.correct ? 'correct' : 'wrong'}`}>
      {view.verdict.correct ? `✓ ${t('query.correct')}` : `✗ ${t('query.wrong')}`}
      {view.verdict.reason && <span className="verdict__reason"> · {view.verdict.reason}</span>}
    </p>
  );
}

export function Freshness({ view }: { view: TraceView }) {
  const model = view.trace.usage?.servedModels[0] ?? view.trace.usage?.model ?? '';
  const text = () => {
    if (view.freshness === 'stale') return t('freshness.stale', { list: view.changedElements.join(', ') });
    if (view.freshness === 'current' && view.trace.condition === 'schemaOnly') return t('freshness.currentSchemaOnly');
    return t(`freshness.${view.freshness}`, { model });
  };
  return <p className={`freshness freshness--${view.freshness}`}>{text()}</p>;
}

/** What happened when the trace did not end with rows. */
export function Outcome({ trace }: { trace: QueryTrace }) {
  if (trace.outcome === 'notCovered') {
    const terms = trace.unlinked.filter((term) => term.essential).map((term) => term.text);
    return <p className="query-outcome">{terms.length > 0 ? t('query.notCovered', { terms: terms.join(', ') }) : t('query.notCoveredNone')}</p>;
  }

  if (trace.outcome === 'failed') return <p className="query-outcome">{t('query.failed', { message: trace.message ?? '' })}</p>;
  if (trace.outcome === 'declined') return <p className="query-outcome">{t('query.declined')}</p>;
  return null;
}

const keywordsBeforeBracket = new Set(['from', 'join', 'in', 'as', 'on', 'and', 'or', 'where', 'select', 'not', 'exists', 'union', 'then', 'else', 'when']);

/**
 * Whether a token is written after a space: not around a dot, not after an opening bracket, not before a closing
 * bracket or a comma, and not between a function name and its bracket.
 */
function spaced(tokens: DiffToken[], index: number): boolean {
  const previous = tokens[index - 1]?.text;
  const current = tokens[index]?.text ?? '';
  if (previous === undefined || previous === '.' || previous === '(' || current === '.' || current === ',' || current === ')') return false;
  return !(current === '(' && /^[A-Za-z_]\w*$/.test(previous) && !keywordsBeforeBracket.has(previous.toLowerCase()));
}

export function SqlBlock({ tokens, sql }: { tokens?: DiffToken[]; sql?: string | null }) {
  return (
    <pre className="sql-block">
      <code>
        {tokens
          ? tokens.map((token, index) => (
              <span key={index} className={token.kind === 'changed' ? 'sql-block__changed' : undefined}>
                {spaced(tokens, index) ? ' ' : ''}
                {token.text}
              </span>
            ))
          : sql}
      </code>
    </pre>
  );
}

interface TraceStagesProps {
  view: TraceView;
  ontology: Ontology | null;
  stage: number;
}

/** The trace of one answer, stage by stage. */
export function TraceStages({ view, ontology, stage }: TraceStagesProps) {
  const trace = view.trace;
  const ontologyCondition = trace.condition === 'ontology';
  return (
    <div className="trace">
      <Freshness view={view} />
      {ontologyCondition && (
        <section className="trace__stage">
          <h4>{t('query.stage.concepts')}</h4>
          <p className="trace__question">
            {highlightPhrases(trace.question, trace.links).map((part, index) =>
              part.link ? (
                <mark key={index} className={`concept concept--${part.link.kind}`} title={`${t(`linkKind.${part.link.kind}`)}: ${part.link.label}`}>
                  {part.text}
                </mark>
              ) : (
                <span key={index}>{part.text}</span>
              ),
            )}
          </p>
          <ul className="chips">
            {trace.links.map((link) => (
              <li key={`${link.text}:${link.elementId}`} className={`chip chip--static concept--${link.kind}`}>
                {link.label} <span className="chip__kind">{t(`linkKind.${link.kind}`)}</span>
              </li>
            ))}
          </ul>
        </section>
      )}
      {ontologyCondition && stage >= 2 && trace.outcome !== 'notCovered' && (
        <section className="trace__stage">
          <h4>{t('query.stage.path')}</h4>
          {trace.paths.length === 0 && <p className="facts__meta">{t('query.noPath')}</p>}
          <ul className="trace__paths">
            {trace.paths.map((path) => (
              <li key={`${path.fromClassId}->${path.toClassId}`}>
                <PathLine path={path} ontology={ontology} />
              </li>
            ))}
          </ul>
        </section>
      )}
      {(stage >= 3 || !ontologyCondition) && (
        <section className="trace__stage">
          <h4>{t('query.stage.sql')}</h4>
          {trace.sql && <SqlBlock sql={trace.sql} />}
          {trace.metricIds.length > 0 && <p className="facts__meta">{t('query.metrics', { list: trace.metricIds.join(', ') })}</p>}
          {trace.attempts.length > 1 && (
            <details>
              <summary>{t('query.attempts', { count: trace.attempts.length })}</summary>
              <ol className="trace__attempts">
                {trace.attempts.map((attempt, index) => (
                  <li key={index}>
                    <SqlBlock sql={attempt.sql ?? attempt.sqlTemplate} />
                    {attempt.error && <p className="decision-card__error">{errorText(attempt.errorCode?.code, attempt.errorCode?.parameters, attempt.error)}</p>}
                  </li>
                ))}
              </ol>
            </details>
          )}
          <Outcome trace={trace} />
        </section>
      )}
      {stage >= traceStages && (
        <section className="trace__stage">
          <h4>{t('query.stage.result')}</h4>
          {trace.result && <ResultTable rows={trace.result} />}
          <Verdict view={view} />
          {trace.explanation && (
            <details>
              <summary>{t('query.explanation')}</summary>
              <p>{trace.explanation}</p>
            </details>
          )}
          {trace.usage && (
            <p className="facts__meta">
              {t('query.usage', {
                model: trace.usage.model,
                calls: trace.usage.calls,
                input: trace.usage.inputTokens,
                output: trace.usage.outputTokens,
              })}
            </p>
          )}
        </section>
      )}
    </div>
  );
}

interface ComparisonProps {
  left: TraceView;
  right: TraceView;
  leftTitle: string;
  rightTitle: string;
}

/** Two traces side by side: the query difference and both results. */
export function Comparison({ left, right, leftTitle, rightTitle }: ComparisonProps) {
  const diff = diffSql(left.trace.sql ?? '', right.trace.sql ?? '');
  return (
    <section className="comparison" aria-label={t('query.diff')}>
      <h4>{t('query.diff')}</h4>
      <div className="comparison__columns">
        {[
          { title: leftTitle, view: left, tokens: diff.left },
          { title: rightTitle, view: right, tokens: diff.right },
        ].map((side) => (
          <div key={side.title} className="comparison__side">
            <h5>{side.title}</h5>
            <Freshness view={side.view} />
            {side.view.trace.sql ? <SqlBlock tokens={side.tokens} /> : <Outcome trace={side.view.trace} />}
            {side.view.trace.result && <ResultTable rows={side.view.trace.result} />}
            <Verdict view={side.view} />
          </div>
        ))}
      </div>
    </section>
  );
}

/** One planned path: the path the query used, or every equally short alternative when the query does not show which. */
function PathLine({ path, ontology }: { path: QueryPath; ontology: Ontology | null }) {
  if (path.count === 0) return <>{`${path.fromClassId} · ${path.toClassId}: ${t('query.unreachable')}`}</>;
  if (path.count === 1) return <>{pathText(ontology, path)}</>;
  if (!path.alternatives?.length) {
    return (
      <>
        {pathText(ontology, path)}
        <span className="facts__meta"> ({t('query.ambiguous', { count: path.count })})</span>
      </>
    );
  }

  if (path.resolved) {
    return (
      <>
        {pathText(ontology, path)}
        <span className="facts__meta"> ({t('query.ambiguousUsed', { count: path.count })})</span>
      </>
    );
  }

  return (
    <>
      <span className="facts__meta">{t('query.ambiguousUnknown', { count: path.count })}</span>
      <ol className="trace__alternatives">
        {pathCandidates(path).map((steps) => (
          <li key={steps.map((step) => step.propertyId).join('/')}>{pathText(ontology, path, steps)}</li>
        ))}
      </ol>
    </>
  );
}
