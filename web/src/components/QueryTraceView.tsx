import { useEffect, useState, type ReactNode } from 'react';
import type { QueryPath, QueryRows, QueryTrace, TraceView } from '../api/query';
import type { Ontology } from '../api/types';
import { errorText, t } from '../i18n';
import { sampleLang, sampleText } from '../i18n/sampleContent';
import { diffSql, type DiffToken } from '../guided/sqlDiff';
import { layoutSql, sqlTokens } from '../guided/sqlFormat';
import { formatValue, highlightPhrases, pathCandidates, pathText } from '../guided/queryFormat';

/** The four stages of a trace: concepts, path, query, result. */
export const traceStages = 4;
const stageDelayMs = 450;
const maxRowsShown = 20;

function reducedMotion(): boolean {
  return typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
}

/** Reveals the stages one after another (all at once when the user prefers reduced motion); restarts when `key` changes. */
/** The question as the model received it, with the phrases it linked to the ontology marked. */
function MarkedQuestion({ trace }: { trace: QueryTrace }) {
  return (
    <p className="trace__question" lang="en">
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
  );
}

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

export function SqlBlock({ tokens, sql }: { tokens?: DiffToken[]; sql?: string | null }) {
  const laid = tokens ?? (sql ? sqlTokens(sql) : null);
  return (
    <pre className="sql-block">
      <code>
        {laid
          ? layoutSql(laid).map(({ token, before }, index) => (
              <span key={index}>
                {before}
                <span className={token.kind === 'changed' ? 'sql-block__changed' : /^[A-Za-z]+$/.test(token.text) && sqlKeywords.has(token.text.toLowerCase()) ? 'sql-block__keyword' : undefined}>
                  {token.text}
                </span>
              </span>
            ))
          : sql}
      </code>
    </pre>
  );
}

const sqlKeywords = new Set(['select', 'from', 'where', 'join', 'left', 'inner', 'outer', 'cross', 'on', 'group', 'order', 'by', 'having', 'limit', 'as', 'and', 'or', 'not', 'in', 'is', 'null', 'distinct', 'with', 'recursive', 'union', 'all', 'case', 'when', 'then', 'else', 'end', 'desc', 'asc', 'count', 'sum', 'avg', 'min', 'max', 'exists', 'between', 'like']);

/** One stage on the timeline of a trace. */
function Stage({ number, reached, title, meta, children }: { number: number; reached: boolean; title: string; meta?: string | null; children: ReactNode }) {
  return (
    <li className={`trace__stage${reached ? ' trace__stage--reached' : ''}`}>
      <span className="trace__dot" aria-hidden="true">
        {number}
      </span>
      <h4 className="trace__title">
        {title}
        {meta && <span className="trace__meta">{meta}</span>}
      </h4>
      {children}
    </li>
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
  const ran = trace.result !== null;
  return (
    <div className="trace">
      <Freshness view={view} />
      <ol className="trace__timeline">
        {ontologyCondition && (
          <Stage number={1} reached title={t('query.stage.conceptsTitle')} meta={t('query.linkedCount', { count: trace.links.length })}>
            {sampleLang(trace.question) === 'en' ? (
              <MarkedQuestion trace={trace} />
            ) : (
              <>
                <p className="trace__question" lang={sampleLang(trace.question)}>
                  {sampleText(trace.question)}
                </p>
                <details className="trace__original">
                  <summary>{t('query.askedInEnglish')}</summary>
                  <MarkedQuestion trace={trace} />
                </details>
              </>
            )}
            <ul className="chips">
              {trace.links.map((link) => (
                <li key={`${link.text}:${link.elementId}`} className={`chip chip--static concept--${link.kind}`}>
                  {link.label} <span className="chip__kind">{t(`linkKind.${link.kind}`)}</span>
                </li>
              ))}
            </ul>
          </Stage>
        )}
        {ontologyCondition && stage >= 2 && trace.outcome !== 'notCovered' && (
          <Stage number={2} reached title={t('query.stage.pathTitle')} meta={trace.paths.length > 0 ? t('query.pathOnGraph') : null}>
            {trace.paths.length === 0 && <p className="facts__meta">{t('query.noPath')}</p>}
            <ul className="trace__paths">
              {trace.paths.map((path) => (
                <li key={`${path.fromClassId}->${path.toClassId}`}>
                  <PathLine path={path} ontology={ontology} />
                </li>
              ))}
            </ul>
          </Stage>
        )}
        {(stage >= 3 || !ontologyCondition) && (
          <Stage number={ontologyCondition ? 3 : 1} reached title={t('query.stage.sqlTitle')} meta={trace.usage ? t('query.usageShort', { model: trace.usage.servedModels[0] ?? trace.usage.model, calls: trace.usage.calls }) : null}>
            {trace.sql && <SqlBlock sql={trace.sql} />}
            {trace.metricIds.length > 0 && <p className="facts__meta">{t('query.metrics', { list: trace.metricIds.join(', ') })}</p>}
            {ran && (
              <p className="trace__guard">
                <span className="trace__guard-mark" aria-hidden="true">
                  ✓
                </span>
                {t('query.guardPassed')}
              </p>
            )}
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
          </Stage>
        )}
        {stage >= traceStages && (
          <Stage number={ontologyCondition ? 4 : 2} reached title={t('query.stage.resultTitle')} meta={trace.result ? t('query.rows', { count: trace.result.rows.length }) : null}>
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
          </Stage>
        )}
      </ol>
    </div>
  );
}

interface ComparisonProps {
  left: TraceView;
  right: TraceView;
  leftTitle: string;
  rightTitle: string;
}

/** A verdict as a short chip: correct, wrong, or no gold answer to compare with. */
export function VerdictChip({ title, view }: { title: string; view: TraceView }) {
  const state = view.verdict ? (view.verdict.correct ? 'correct' : 'wrong') : view.trace.outcome === 'answered' ? 'answered' : 'none';
  return (
    <span className={`verdict-chip verdict-chip--${state}`}>
      <span aria-hidden="true">{state === 'correct' ? '✓' : state === 'wrong' ? '✗' : '•'}</span> {title}
      <span className="visually-hidden">: {t(`query.verdictState.${state}`)}</span>
    </span>
  );
}

/**
 * What the ontology gave the query, from the trace only: the concepts and certified metrics it linked and the join
 * path it planned; then how the two verdicts compare.
 */
export function contribution(left: TraceView, right: TraceView, ontology: Ontology | null): { items: string[]; summary: string | null } {
  const trace = left.trace;
  const concepts = trace.links.filter((link) => link.kind === 'concept' || link.kind === 'valueClass').map((link) => link.label);
  const items = [
    ...(concepts.length > 0 ? [t('query.gave.concepts', { list: [...new Set(concepts)].join(', ') })] : []),
    ...(trace.metricIds.length > 0 ? [t('query.gave.metrics', { list: trace.metricIds.join(', ') })] : []),
    ...trace.paths.filter((path) => path.count === 1 || path.resolved === true).map((path) => t('query.gave.path', { path: pathText(ontology, path) })),
  ];
  const l = left.verdict?.correct;
  const r = right.verdict?.correct;
  let summary: string | null = null;
  if (l === true && r === false) summary = t('query.compareSummary.onlyOntology');
  else if (l === false && r === true) summary = t('query.compareSummary.onlySchema');
  else if (l === true && r === true) summary = t('query.compareSummary.both');
  else if (l === false && r === false) summary = t('query.compareSummary.neither');
  return { items, summary };
}

interface ComparisonProps {
  left: TraceView;
  right: TraceView;
  leftTitle: string;
  rightTitle: string;
  ontology?: Ontology | null;
  /** Shown before the two sides (what the ontology contributed, or what a change did). */
  intro?: ReactNode;
}

/** Two traces compared: the verdicts first, then the query difference and both results. */
export function Comparison({ left, right, leftTitle, rightTitle, intro = null }: ComparisonProps) {
  const diff = diffSql(left.trace.sql ?? '', right.trace.sql ?? '');
  return (
    <section className="comparison" aria-label={t('query.diff')}>
      <h4 className="section-label">{t('query.diff')}</h4>
      <div className="comparison__verdicts">
        <VerdictChip title={leftTitle} view={left} />
        <VerdictChip title={rightTitle} view={right} />
      </div>
      {intro}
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
