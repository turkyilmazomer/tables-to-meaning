import { lazy, Suspense, useCallback, useEffect, useState } from 'react';
import { fetchExample, fetchWatch, watchEvents, type WatchView as WatchData } from '../api/agent';
import type { AnswerView } from '../api/query';
import { pathHighlights } from '../guided/queryFormat';
import { t } from '../i18n';
import { sampleText } from '../i18n/sampleContent';
import { useAgentFeed } from '../state/useAgentFeed';
import { BrandMark } from './BrandMark';
import { Icon } from './Icon';
import { AnswerCard, useStages } from './AnswerCard';
import { LanguageSwitch } from './LanguageSwitch';
import { ThemeSwitch } from './ThemeSwitch';

const OntologyGraph = lazy(async () => ({ default: (await import('./OntologyGraph')).OntologyGraph }));

/** Adds an answer or replaces the one with the same id (a repair of the same question). */
export function mergeAnswer(answers: AnswerView[], answer: AnswerView): AnswerView[] {
  return answers.some((existing) => existing.id === answer.id)
    ? answers.map((existing) => (existing.id === answer.id ? answer : existing))
    : [...answers, answer];
}

interface WatchViewProps {
  /** The watch page of an agent's sample context, live. */
  watchId?: string;
  /** Instead: the read-only example of a sample, with prepared answers and no live feed. */
  exampleId?: string;
}

/**
 * The read-only watch page of a sample context: the queries an agent runs through the MCP tools appear here live, with
 * the same trace as in the app (concepts, the path in the graph, SQL, result). Nothing can be changed from here.
 */
export function WatchView({ watchId, exampleId }: WatchViewProps) {
  const [data, setData] = useState<WatchData | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    const load = watchId ? fetchWatch(watchId, controller.signal) : fetchExample(exampleId ?? '', controller.signal);
    load
      .then((loaded) => {
        setData(loaded);
        setSelectedId((watchId ? loaded.answers.at(-1) : loaded.answers.at(0))?.id ?? null);
      })
      .catch((reason: unknown) => {
        if (!controller.signal.aborted) setError(reason instanceof Error ? reason.message : String(reason));
      });
    return () => {
      controller.abort();
    };
  }, [watchId, exampleId]);

  const onAnswer = useCallback((answer: AnswerView) => {
    setData((current) => (current ? { ...current, answers: mergeAnswer(current.answers, answer) } : current));
    setSelectedId(answer.id);
  }, []);
  useAgentFeed(data && watchId ? watchEvents(watchId) : null, onAnswer);

  const selected = data?.answers.find((answer) => answer.id === selectedId) ?? null;
  const { stage, replay } = useStages(selected ? `${selected.id}:${String(selected.ontology.trace.attempts.length)}` : '');
  const highlights = selected && stage >= 2 ? pathHighlights(selected.ontology.trace.paths) : null;

  return (
    <div className="watch-shell">
      <header className="app-header">
        <div className="app-header__top">
          <div className="app-header__brand">
            <h1 className="app-title">
              <a className="app-title__home" href="/" title={t('session.backToStart')}>
                <BrandMark />
                {t('app.title')}
              </a>
              <span className="app-title__sample">
                {' · '}
                {t(watchId ? 'watch.title' : 'example.title')}
                {data && ` · ${data.title}`}
              </span>
            </h1>
            <p className="app-tagline">{t(watchId ? 'watch.tagline' : 'example.tagline')}</p>
          </div>
          <div className="app-header__actions">
            <a className="button button--primary watch-shell__try" href={watchId ? '/' : `/app?sample=${exampleId ?? 'chinook'}`}>
              {t(watchId ? 'watch.tryApp' : 'example.trySample')}
              <Icon name="arrow" size={14} />
            </a>
            <LanguageSwitch />
            <ThemeSwitch />
          </div>
        </div>
      </header>
      {error && (
        <p role="alert" className="watch-shell__error">
          {t('watch.expired')}
        </p>
      )}
      {data && (
        <div className="watch-shell__body">
          <aside className="panel watch-shell__list" aria-labelledby="watch-list-title">
            <h2 id="watch-list-title" className="step-panel__title">
              {t('watch.questions')}
            </h2>
            {data.answers.length === 0 ? (
              <p className="panel__hint">{t('watch.waiting')}</p>
            ) : (
              <ul className="item-list">
                {(watchId ? [...data.answers].reverse() : data.answers).map((answer) => (
                  <li key={answer.id}>
                    <button
                      type="button"
                      className={`item-list__item${answer.id === selectedId ? ' item-list__item--selected' : ''}`}
                      aria-pressed={answer.id === selectedId}
                      onClick={() => {
                        setSelectedId(answer.id);
                      }}
                    >
                      <span className={`item-marker item-marker--${answer.ontology.trace.outcome === 'answered' ? 'matched' : 'differs'}`} aria-hidden="true" />
                      <span className="item-list__text">
                        <span className="item-list__name">{sampleText(answer.question)}</span>
                        {answer.ontology.trace.attempts.length > 1 && (
                          <span className="item-list__caption">{t('watch.attempts', { count: answer.ontology.trace.attempts.length })}</span>
                        )}
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </aside>
          <main className="panel panel--graph watch-shell__graph">
            <Suspense fallback={<div className="empty-state">{t('graph.building')}</div>}>
              <OntologyGraph
                ontology={data.ontology}
                selectedClassId={null}
                highlightedEdgeIds={highlights?.edgeIds ?? []}
                highlightedNodeIds={highlights?.nodeIds}
                onSelectClass={() => undefined}
                label={t('graph.title')}
              />
            </Suspense>
          </main>
          <aside className="panel watch-shell__detail">
            {selected ? (
              <AnswerCard
                answer={selected}
                ontology={data.ontology}
                busy={false}
                stage={stage}
                onReplay={replay}
                onAskAgain={() => undefined}
                onClose={() => {
                  setSelectedId(null);
                }}
              />
            ) : (
              <p className="panel__hint">{t('watch.pick')}</p>
            )}
          </aside>
        </div>
      )}
    </div>
  );
}
