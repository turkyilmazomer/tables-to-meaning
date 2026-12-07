import { guidedSteps, type GuidedStep, type SessionOverview } from '../api/guided';
import { t } from '../i18n';
import { Icon } from './Icon';

interface StepBarProps {
  overview: SessionOverview;
  viewedStep: GuidedStep | null;
  onSelect: (step: GuidedStep) => void;
}

/** The six guided steps; completed and current steps can be opened, later ones are locked. */
export function StepBar({ overview, viewedStep, onSelect }: StepBarProps) {
  return (
    <ol className="step-bar" aria-label={t('steps.title')}>
      {guidedSteps.map((step, index) => {
        const status = overview.steps.find((candidate) => candidate.step === step)?.status ?? 'locked';
        const openable = status === 'completed' || status === 'current';
        const next = status === 'current' && viewedStep !== null && viewedStep !== step;
        return (
          <li key={step}>
            <button
              type="button"
              className={`step-bar__item step-bar__item--${status}${viewedStep === step ? ' step-bar__item--viewed' : ''}${next ? ' step-bar__item--next' : ''}`}
              disabled={!openable}
              aria-current={viewedStep === step ? 'step' : undefined}
              aria-label={`${t(`guidedStep.${step}`)} (${t(`stepStatus.${status}`)})`}
              title={t(`guidedStep.${step}`)}
              onClick={() => {
                onSelect(step);
              }}
            >
              <span className="step-bar__number">{status === 'completed' ? <Icon name="check" size={12} /> : index + 1}</span>
              <span className="step-bar__name">{t(`guidedStepShort.${step}`)}</span>
            </button>
          </li>
        );
      })}
    </ol>
  );
}
