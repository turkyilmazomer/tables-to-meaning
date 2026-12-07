import type { ReactNode } from 'react';
import { guidedSteps } from '../api/guided';
import { t } from '../i18n';
import type { PipelineState } from '../state/pipelineReducer';
import { PipelineProgress } from './PipelineProgress';

interface PipelinePanelProps {
  pipeline: PipelineState | null;
  connectionLost: boolean;
  /** Step bar and step panel, once the guided flow is available. */
  guided: ReactNode;
}

/** Left panel: pipeline progress while it runs, then the viewed step. */
export function PipelinePanel({ pipeline, connectionLost, guided }: PipelinePanelProps) {
  const completed = pipeline?.status === 'completed';
  return (
    <aside className="panel panel--pipeline" aria-labelledby="pipeline-title">
      <h2 id="pipeline-title" className="visually-hidden">
        {t('steps.title')}
      </h2>
      {!pipeline && <p className="panel__hint">{t('pipeline.hint')}</p>}
      {pipeline && !completed && <PipelineProgress pipeline={pipeline} connectionLost={connectionLost} />}
      {guided ?? (
        <ol className="step-list">
          {guidedSteps.map((step, index) => (
            <li key={step} className="step-list__item" aria-disabled="true">
              <span className="step-list__number">{index + 1}</span>
              {t(`guidedStep.${step}`)}
            </li>
          ))}
        </ol>
      )}
    </aside>
  );
}
