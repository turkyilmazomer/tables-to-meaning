import { lazy, Suspense } from 'react';
import type { InstanceGraph } from '../api/knowledgeGraph';
import type { Ontology, Sample } from '../api/types';
import { t } from '../i18n';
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
}

const maxInferredListed = 20;

interface InstancesContentProps {
  ontology: Ontology;
  instances: InstanceGraph | null;
  selectedClassId: string | null;
  onSelectClass: (classId: string | null) => void;
  onSelectInference: (tripleId: string) => void;
}

function InstancesContent({ ontology, instances, selectedClassId, onSelectClass, onSelectInference }: InstancesContentProps) {
  const concepts = ontology.classes.filter((ontClass) => ontClass.role === 'concept');
  const labels = new Map((instances?.nodes ?? []).map((node) => [node.iri, node.label]));
  const inferred = (instances?.edges ?? []).filter((edge) => edge.inferred);

  const body = () => {
    if (!selectedClassId) return <div className="empty-state">{t('instances.selectClass')}</div>;
    if (!instances) return <div className="empty-state">{t('kg.loading')}</div>;
    if (instances.nodes.length === 0) return <div className="empty-state">{t('instances.none')}</div>;
    return (
      <>
        <Suspense fallback={<div className="empty-state">{t('graph.building')}</div>}>
          <InstanceGraphView graph={instances} label={t('instances.title')} onSelectInference={onSelectInference} />
        </Suspense>
        <div className="instances-footer">
          <p className="instances-legend">
            {instances.total > instances.nodes.length && <span>{t('instances.capped', { shown: instances.nodes.length, total: instances.total })} · </span>}
            <span className="graph-legend__item graph-legend__item--declared">{t('instances.asserted')}</span>
            <span className="graph-legend__item graph-legend__item--inferred">{t('instances.inferred')}</span>
          </p>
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
      {body()}
    </>
  );
}

/** Center panel: sample picker before a session, then the ontology graph. */
export function GraphPanel(props: GraphPanelProps) {
  const { samples, samplesError, sessionActive, ontology, error, expired, selectedClassId, highlightedEdgeIds, highlightedNodeIds, onSelectSample, onUpload, onSelectClass } = props;
  const { instancesAvailable = false, view = 'concepts', onViewChange, instances = null, onSelectInference, hint = null } = props;
  const showInstances = instancesAvailable && view === 'instances';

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
    const toggle = instancesAvailable && onViewChange && (
      <div className="graph-view-toggle" role="group" aria-label={t('instances.view')}>
        {(['concepts', 'instances'] as const).map((candidate) => (
          <button
            key={candidate}
            type="button"
            className={`chip${view === candidate ? ' chip--active' : ''}`}
            aria-pressed={view === candidate}
            onClick={() => {
              onViewChange(candidate);
            }}
          >
            {t(`instances.${candidate}`)}
          </button>
        ))}
      </div>
    );
    if (showInstances) {
      return (
        <>
          {toggle}
          <InstancesContent
            ontology={ontology}
            instances={instances}
            selectedClassId={selectedClassId}
            onSelectClass={onSelectClass}
            onSelectInference={onSelectInference ?? (() => undefined)}
          />
        </>
      );
    }
    return (
      <>
        {toggle}
        {hint && !toggle && <p className="graph-panel__hint">{hint}</p>}
        <Suspense fallback={<div className="empty-state">{t('graph.building')}</div>}>
          <OntologyGraph
            ontology={ontology}
            selectedClassId={selectedClassId}
            highlightedEdgeIds={highlightedEdgeIds}
            highlightedNodeIds={highlightedNodeIds}
            onSelectClass={onSelectClass}
            label={t('graph.title')}
          />
        </Suspense>
        <div className="graph-legend graph-legend--ontology" aria-hidden="true">
          <span className="graph-legend__item graph-legend__item--concept">{t('graph.legend.concept')}</span>
          <span className="graph-legend__item graph-legend__item--value-list">{t('graph.legend.valueList')}</span>
          <span className="graph-legend__item graph-legend__item--declared">{t('graph.legend.declared')}</span>
          <span className="graph-legend__item graph-legend__item--found">{t('graph.legend.found')}</span>
          <span className="graph-legend__item graph-legend__item--chain">{t('graph.legend.chain')}</span>
        </div>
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
