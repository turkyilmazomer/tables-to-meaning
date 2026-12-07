import type { SessionOverview, StepView } from '../api/guided';
import { guidedSteps } from '../api/guided';
import { nextAction, stepTerms } from '../guided/guide';
import { decisionSteps } from '../state/useGuided';
import { t } from '../i18n';
import { BehindTheScenes } from './BehindTheScenes';
import { Term } from './Term';

interface StepGuideProps {
  step: StepView;
  overview: SessionOverview;
  /** Hides the tips (remembered); the help button in the header shows them again. */
  onHide: () => void;
  /** For the download links of "Behind the scenes". */
  sessionId?: string | null;
  mappingAvailable?: boolean;
}

/**
 * "How to do it" for the viewed step: how to go about it, the words it uses and what happens behind the scenes. The
 * decision steps show their task and next action in the step panel; questions and Break it show them here.
 */
export function StepGuide({ step, overview, onHide, sessionId = null, mappingAvailable = false }: StepGuideProps) {
  const action = nextAction(step, overview);
  const number = guidedSteps.indexOf(step.step) + 1;
  const decision = decisionSteps.includes(step.step);
  return (
    <section className="step-guide" aria-labelledby="step-guide-title">
      <p className="step-guide__eyebrow">{t('guide.stepOf', { number, total: guidedSteps.length })}</p>
      <h3 id="step-guide-title" className="step-guide__title">
        {decision ? t('guide.howTitle') : t(`guide.task.${step.step}`)}
      </h3>
      <ol className="step-guide__how">
        {(['1', '2', '3'] as const).map((line) => (
          <li key={line}>{t(`guide.how.${step.step}.${line}`)}</li>
        ))}
      </ol>
      {!decision && (
        <p className="step-guide__next" aria-live="polite">
          <strong>{t('guide.nextLabel')}</strong> {t(action.key, action.values)}
        </p>
      )}
      <div className="step-guide__terms">
        <span className="step-guide__terms-label">{t('guide.terms')}</span>
        {stepTerms[step.step].map((term) => (
          <Term key={term} id={term} />
        ))}
      </div>
      <BehindTheScenes step={step.step} sessionId={sessionId} mappingAvailable={mappingAvailable} />
      <button type="button" className="button button--link step-guide__hide" onClick={onHide}>
        {t('guide.hide')}
      </button>
    </section>
  );
}
