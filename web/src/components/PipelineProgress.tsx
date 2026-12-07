import { pipelineStages } from '../api/types';
import { formatNumber, isMessageKey, t } from '../i18n';
import type { PipelineState } from '../state/pipelineReducer';

interface PipelineProgressProps {
  pipeline: PipelineState;
  connectionLost: boolean;
}

function describeCounts(counts: Record<string, number>): string {
  return Object.entries(counts)
    .map(([name, value]) => {
      const key = `count.${name}`;
      return isMessageKey(key) ? t(key, { value: formatNumber(value) }) : null;
    })
    .filter((text): text is string => text !== null)
    .join(' · ');
}

/** Live status of the six pipeline stages, driven by Server-Sent Events. */
export function PipelineProgress({ pipeline, connectionLost }: PipelineProgressProps) {
  return (
    <div className="pipeline-progress">
      <ol className="stage-list" aria-label={t('pipeline.title')}>
        {pipelineStages.map((stage) => {
          const state = pipeline.stages[stage];
          const summary = describeCounts(state.counts);
          return (
            <li key={stage} className={`stage-list__item stage-list__item--${state.status}`}>
              <span className="stage-list__marker" aria-hidden="true" />
              <span className="stage-list__text">
                <span className="stage-list__name">{t(`stage.${stage}`)}</span>
                <span className="visually-hidden"> ({t(`stageStatus.${state.status}`)})</span>
                {summary && <span className="stage-list__summary">{summary}</span>}
              </span>
            </li>
          );
        })}
      </ol>
      {pipeline.error && (
        <p role="alert" className="pipeline-progress__error">
          {t('pipeline.failed', { message: pipeline.error })}
        </p>
      )}
      {connectionLost && (
        <p role="alert" className="pipeline-progress__error">
          {t('pipeline.connectionLost')}
        </p>
      )}
    </div>
  );
}
