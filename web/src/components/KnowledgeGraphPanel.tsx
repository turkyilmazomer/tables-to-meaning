import { useState } from 'react';
import { artifactNames, type ArtifactName, type KnowledgeGraphState, type QualityGroup, type QualityReport } from '../api/knowledgeGraph';
import { formatNumber, t } from '../i18n';
import { ArtifactDialog } from './ArtifactDialog';

interface KnowledgeGraphPanelProps {
  sessionId: string;
  state: KnowledgeGraphState | null;
  quality: QualityReport | null;
  error: string | null;
}

const maxRowsShown = 10;

function StatusLine({ state }: { state: KnowledgeGraphState }) {
  if (state.status === 'notStarted') return <p className="panel__hint">{t('kg.notStarted')}</p>;
  if (state.status === 'queued' || state.status === 'running') {
    return (
      <p className="panel__hint" aria-live="polite">
        {t('kg.building', { done: state.stages.length, total: 5 })}
      </p>
    );
  }
  if (state.status === 'failed') {
    return (
      <p role="alert" className="decision-card__error">
        {state.message}
      </p>
    );
  }
  return (
    <>
      <p className="kg-panel__counts">
        {t('kg.counts', {
          ontology: formatNumber(state.ontologyTriples),
          asserted: formatNumber(state.assertedTriples),
          inferred: formatNumber(state.inferredTriples),
          limit: formatNumber(state.limit),
        })}
      </p>
      {state.limitReached && (
        <p role="alert" className="reveal__warning">
          {state.message}
        </p>
      )}
    </>
  );
}

function Finding({ group }: { group: QualityGroup }) {
  const where = group.column ? `${group.classLabel} · ${group.column}` : `${group.classLabel} · ${group.path}`;
  const detail =
    group.filledShare !== null
      ? t('quality.usuallyFilled', { share: formatNumber((group.filledShare * 100), { maximumFractionDigits: 1 }) })
      : t(`constraintSource.${group.source}`);
  return (
    <li className={`quality-finding quality-finding--${group.severity}`}>
      <p className="quality-finding__title">
        <span className={`badge badge--${group.severity}`}>{t(`severity.${group.severity}`)}</span> <strong>{where}</strong>{' '}
        <span className="facts__type">{t('quality.count', { count: group.count })}</span>
      </p>
      <p className="panel__hint">{detail}</p>
      {group.note && <p className="reveal__explanation">{group.note}</p>}
      <details>
        <summary>{t('quality.rows', { table: group.table })}</summary>
        <ul className="quality-finding__rows">
          {group.rows.slice(0, maxRowsShown).map((row) => (
            <li key={`${row.key}:${row.value ?? ''}`}>
              <code>{row.key}</code>
              {row.value !== null && <> · {row.value}</>}
            </li>
          ))}
          {group.count > maxRowsShown && <li className="panel__hint">{t('quality.more', { count: group.count - maxRowsShown })}</li>}
        </ul>
      </details>
    </li>
  );
}

/** The knowledge graph built after step 3: build status, artifacts and the quality panel (SHACL findings). */
export function KnowledgeGraphPanel({ sessionId, state, quality, error }: KnowledgeGraphPanelProps) {
  const [artifact, setArtifact] = useState<ArtifactName | null>(null);
  const built = state?.status === 'completed';
  const declared = quality?.groups.filter((group) => !group.inferredFromData) ?? [];
  const inferred = quality?.groups.filter((group) => group.inferredFromData) ?? [];
  return (
    <section className="kg-panel" aria-labelledby="kg-panel-title">
      <h3 id="kg-panel-title" className="step-panel__title">
        {t('kg.title')}
      </h3>
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
      {state && <StatusLine state={state} />}
      {built && (
        <div className="kg-panel__artifacts" role="group" aria-label={t('kg.artifacts')}>
          {artifactNames.map((name) => (
            <button
              key={name}
              type="button"
              className="chip"
              onClick={() => {
                setArtifact(name);
              }}
            >
              {name}
            </button>
          ))}
        </div>
      )}
      {quality && (
        <>
          <h4 className="reveal__heading">{t('quality.title')}</h4>
          <p className="panel__hint">
            {t('quality.summary', { violations: quality.violations, warnings: quality.warnings, constraints: quality.constraints })}
          </p>
          {quality.partialGraph && <p className="reveal__warning">{t('quality.partial')}</p>}
          {quality.groups.length === 0 ? (
            <p className="panel__hint">{t('quality.none')}</p>
          ) : (
            <>
              {declared.length > 0 && (
                <section aria-labelledby="quality-declared">
                  <h5 id="quality-declared" className="quality-section__title">
                    {t('quality.declared')}
                  </h5>
                  <ul className="quality-list">
                    {declared.map((group) => (
                      <Finding key={group.constraintId} group={group} />
                    ))}
                  </ul>
                </section>
              )}
              {inferred.length > 0 && (
                <section aria-labelledby="quality-inferred">
                  <h5 id="quality-inferred" className="quality-section__title">
                    {t('quality.inferredFromData')}
                  </h5>
                  <p className="quality-finding__note">{t('quality.inferredNote')}</p>
                  <ul className="quality-list">
                    {inferred.map((group) => (
                      <Finding key={group.constraintId} group={group} />
                    ))}
                  </ul>
                </section>
              )}
            </>
          )}
        </>
      )}
      {artifact && (
        <ArtifactDialog
          sessionId={sessionId}
          name={artifact}
          onClose={() => {
            setArtifact(null);
          }}
        />
      )}
    </section>
  );
}
