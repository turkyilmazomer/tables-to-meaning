import { lazy, Suspense, useId, useMemo, useRef, useState, type ReactNode } from 'react';
import type { InstanceGraph } from '../api/knowledgeGraph';
import type { Ontology, Sample } from '../api/types';
import { t } from '../i18n';
import { GraphOutline } from './GraphOutline';
import { GraphToolbar, type GraphMode } from './GraphToolbar';
import type { EdgeKind, GraphControls } from './OntologyGraph';
import { SamplePicker } from './SamplePicker';

// Cytoscape + ELK are large; load them only when a graph is shown.
const OntologyGraph = lazy(async () => ({ default: (await import('./OntologyGraph')).OntologyGraph }));
const InstanceGraphView = lazy(async () => ({ default: (await import('./InstanceGraphView')).InstanceGraphView }));

export type GraphView = 'concepts' | 'instances';

interface GraphPanelProps {
  samples: Sample[] | null;
  samplesError: string | null;
  sessionActive: boolean;
  ontology: Ontology | null;
  error: string | null;
  expired: boolean;
  selectedClassId: string | null;
  highlightedEdgeIds: string[];
  /** Classes to highlight (the path of a query trace). */
  highlightedNodeIds?: string[];
  onSelectSample: (sample: Sample) => void;
  /** The Build path: upload a database of your own. */
  onUpload?: (file: File) => void;
  onSelectClass: (classId: string | null) => void;
  /** The knowledge graph is built, so individuals can be shown. */
  instancesAvailable?: boolean;
  view?: GraphView;
  onViewChange?: (view: GraphView) => void;
  instances?: InstanceGraph | null;
  onSelectInference?: (tripleId: string) => void;
  /** A line explaining what the graph shows at this point. */
  hint?: string | null;
  /** Edges of the open "Why?" in the Data view. */
  whyTripleIds?: string[];
}

const maxInferredListed = 20;
const edgeKinds: readonly EdgeKind[] = ['declared', 'found', 'chain'];
/** Rows drawn at first: more than this and the fitted graph becomes too small to read. */
export const instancesShownFirst = 30;

/** The first {@link limit} rows of the graph and only the relationships among them. */
export function firstInstances(graph: InstanceGraph, limit: number): InstanceGraph {
  if (graph.nodes.length <= limit) return graph;
  const nodes = graph.nodes.slice(0, limit);
  const kept = new Set(nodes.map((node) => node.iri));
  return { ...graph, nodes, edges: graph.edges.filter((edge) => kept.has(edge.source) && kept.has(edge.target)) };
}

interface InstancesContentProps {
  ontology: Ontology;
  instances: InstanceGraph | null;
  selectedClassId: string | null;
  onSelectClass: (classId: string | null) => void;
  onSelectInference: (tripleId: string) => void;
  toggle: ReactNode;
  whyTripleIds: string[];
}

function InstancesContent({ ontology, instances, selectedClassId, onSelectClass, onSelectInference, toggle, whyTripleIds }: InstancesContentProps) {
  const [showAll, setShowAll] = useState(false);
  const [shownFor, setShownFor] = useState(selectedClassId);
  if (shownFor !== selectedClassId) {
    setShownFor(selectedClassId);
    setShowAll(false);
  }
  const concepts = ontology.classes.filter((ontClass) => ontClass.role === 'concept');
  const loaded = instances?.nodes.length ?? 0;
  const shown = instances && !showAll ? firstInstances(instances, instancesShownFirst) : instances;
  const labels = new Map((shown?.nodes ?? []).map((node) => [node.iri, node.label]));
  const inferred = (shown?.edges ?? []).filter((edge) => edge.inferred);

  const body = () => {
    if (!selectedClassId) return <div className="empty-state">{t('instances.selectClass')}</div>;
    if (!instances || !shown) return <div className="empty-state">{t('kg.loading')}</div>;
    if (instances.nodes.length === 0) return <div className="empty-state">{t('instances.none')}</div>;
    return (
      <>
        <Suspense fallback={<div className="empty-state">{t('graph.building')}</div>}>
          <InstanceGraphView graph={shown} label={t('instances.title')} onSelectInference={onSelectInference} highlightedTripleIds={whyTripleIds} />
        </Suspense>
        <div className="instances-footer">
          <p className="instances-legend">
            {instances.total > shown.nodes.length && <span>{t('instances.capped', { shown: shown.nodes.length, total: instances.total })} · </span>}
            <span className="graph-legend__item graph-legend__item--declared">{t('instances.asserted')}</span>
            <span className="graph-legend__item graph-legend__item--inferred">{t('instances.inferred')}</span>
          </p>
          {loaded > instancesShownFirst && (
            <button
              type="button"
              className="button button--small"
              onClick={() => {
                setShowAll(!showAll);
              }}
            >
              {showAll ? t('instances.showFewer', { count: instancesShownFirst }) : t('instances.showMore', { count: loaded })}
            </button>
          )}
          {inferred.length > 0 && (
            <details className="instances-inferred">
              <summary>{t('instances.inferredList', { count: inferred.length })}</summary>
              <ul>
                {inferred.slice(0, maxInferredListed).map((edge) => (
                  <li key={edge.tripleId}>
                    {labels.get(edge.source) ?? edge.source} <em>{edge.propertyLabel}</em> {labels.get(edge.target) ?? edge.target}{' '}
                    <button
                      type="button"
                      className="button button--small"
                      onClick={() => {
                        onSelectInference(edge.tripleId);
                      }}
                    >
                      {t('why.explainPremise')}
                    </button>
                  </li>
                ))}
              </ul>
            </details>
          )}
        </div>
      </>
    );
  };

  return (
    <>
      <div className="graph-panel__bar">
        {toggle}
        <label className="instances-concept">
          {t('instances.concept')}
          <select
            value={selectedClassId ?? ''}
            onChange={(event) => {
              onSelectClass(event.target.value === '' ? null : event.target.value);
            }}
          >
            <option value="">—</option>
            {concepts.map((ontClass) => (
              <option key={ontClass.id} value={ontClass.id}>
                {ontClass.label}
              </option>
            ))}
          </select>
        </label>
      </div>
      <p className="graph-panel__about">{t('instances.about.instances')}</p>
      {body()}
    </>
  );
}

/** Center panel: sample picker before a session, then the ontology graph. */
export function GraphPanel(props: GraphPanelProps) {
  const { samples, samplesError, sessionActive, ontology, error, expired, selectedClassId, highlightedEdgeIds, highlightedNodeIds, onSelectSample, onUpload, onSelectClass } = props;
  const { instancesAvailable = false, view = 'concepts', onViewChange, instances = null, onSelectInference, hint = null, whyTripleIds = [] } = props;
  const showInstances = instancesAvailable && view === 'instances';
  const [mode, setMode] = useState<GraphMode>('graph');
  const [hiddenKinds, setHiddenKinds] = useState<EdgeKind[]>([]);
  const graphHelpId = useId();
  const graphControls = useRef<GraphControls>(null);
  // A stable facade for the toolbar: it calls the graph when clicked, so nothing reads the ref while rendering.
  const controls = useMemo<GraphControls>(
    () => ({
      zoomIn: () => graphControls.current?.zoomIn(),
      zoomOut: () => graphControls.current?.zoomOut(),
      fit: () => graphControls.current?.fit(),
      resetLayout: () => graphControls.current?.resetLayout(),
      focus: (classId) => graphControls.current?.focus(classId),
    }),
    [],
  );

  const content = () => {
    if (!sessionActive) {
      return (
        <div className="graph-panel__picker">
          {expired && (
            <p role="alert" className="graph-panel__notice">
              {t('session.expired')}
            </p>
          )}
          <SamplePicker samples={samples} error={samplesError} onSelect={onSelectSample} onUpload={onUpload} />
        </div>
      );
    }
    if (error) {
      return <p role="alert">{error}</p>;
    }
    if (!ontology) {
      return <div className="empty-state">{t('graph.building')}</div>;
    }
    const toggle = instancesAvailable && onViewChange ? (
      <div className="segmented graph-view-toggle" role="group" aria-label={t('instances.view')}>
        {(['concepts', 'instances'] as const).map((candidate) => (
          <button
            key={candidate}
            type="button"
            className={`segmented__option${view === candidate ? ' segmented__option--active' : ''}`}
            aria-pressed={view === candidate}
            onClick={() => {
              onViewChange(candidate);
            }}
          >
            {t(`instances.${candidate}`)}
          </button>
        ))}
      </div>
    ) : null;
    if (showInstances) {
      return (
        <>
          <InstancesContent
            ontology={ontology}
            instances={instances}
            selectedClassId={selectedClassId}
            onSelectClass={onSelectClass}
            onSelectInference={onSelectInference ?? (() => undefined)}
            toggle={toggle}
            whyTripleIds={whyTripleIds}
          />
        </>
      );
    }
    return (
      <>
        <GraphToolbar
          ontology={ontology}
          mode={mode}
          onModeChange={setMode}
          controls={mode === 'graph' ? controls : null}
          onFind={(classId) => {
            if (mode === 'graph') controls.focus(classId);
            else onSelectClass(classId);
          }}
          viewToggle={toggle}
        />
        <p className="graph-panel__about">{toggle ? t('instances.about.concepts') : hint}</p>
        {mode === 'outline' ? (
          <GraphOutline ontology={ontology} selectedClassId={selectedClassId} highlightedNodeIds={highlightedNodeIds} onSelectClass={onSelectClass} />
        ) : (
          <>
            <p id={graphHelpId} className="visually-hidden">
              {t('graph.keyboardHint')}
            </p>
            <Suspense fallback={<div className="empty-state">{t('graph.building')}</div>}>
              <OntologyGraph
                ontology={ontology}
                selectedClassId={selectedClassId}
                highlightedEdgeIds={highlightedEdgeIds}
                highlightedNodeIds={highlightedNodeIds}
                onSelectClass={onSelectClass}
                label={t('graph.title')}
                controls={graphControls}
                hiddenEdgeKinds={hiddenKinds}
                describedBy={graphHelpId}
              />
            </Suspense>
            <div className="graph-legend graph-legend--ontology">
              <span className="graph-legend__item graph-legend__item--concept">{t('graph.legend.concept')}</span>
              <span className="graph-legend__item graph-legend__item--value-list">{t('graph.legend.valueList')}</span>
              <span className="graph-legend__filters" role="group" aria-label={t('graph.legend.filter')}>
                {edgeKinds.map((kind) => (
                  <label key={kind} className={`graph-legend__item graph-legend__item--${kind}`}>
                    <input
                      type="checkbox"
                      checked={!hiddenKinds.includes(kind)}
                      onChange={() => {
                        setHiddenKinds(hiddenKinds.includes(kind) ? hiddenKinds.filter((hidden) => hidden !== kind) : [...hiddenKinds, kind]);
                      }}
                    />
                    {t(`graph.legend.${kind}`)}
                  </label>
                ))}
              </span>
            </div>
          </>
        )}
      </>
    );
  };

  return (
    <main className="panel panel--graph" aria-labelledby="graph-title">
      <h2 id="graph-title" className="panel__title visually-hidden">
        {t('graph.title')}
      </h2>
      {content()}
    </main>
  );
}
