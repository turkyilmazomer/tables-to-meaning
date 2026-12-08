import type { ReactNode } from 'react';
import { guidedSteps, type SessionOverview, type StepItem, type StepView } from '../api/guided';
import { nextAction } from '../guided/guide';
import { t } from '../i18n';
import { sampleLang, sampleText } from '../i18n/sampleContent';
import { Icon, type IconName } from './Icon';

interface StepPanelProps {
  step: StepView;
  selectedTarget: string | null;
  busy: boolean;
  onSelect: (targetId: string) => void;
  onComplete: () => void;
  /** Step 4: start writing a metric of the user's own. */
  onAddMetric?: () => void;
  /** The session's steps, for the next action. */
  overview?: SessionOverview;
  /** A secondary action under the complete button (Auto mode). */
  footer?: ReactNode;
}

type MarkerKind = 'pending' | 'skipped' | 'matched' | 'differs' | 'decided' | 'assistant';

const markerIcons: Readonly<Record<MarkerKind, IconName>> = {
  pending: 'circle',
  skipped: 'eye',
  assistant: 'plug',
  matched: 'check',
  differs: 'diamond',
  decided: 'check',
};

function markerKind(item: StepItem): MarkerKind {
  if (item.status === 'pending') return 'pending';
  if (item.status === 'skipped') return 'skipped';
  if (item.byAssistant === true) return 'assistant';
  if (item.firstAnswerMatched === true) return 'matched';
  if (item.firstAnswerMatched === false) return 'differs';
  return 'decided';
}

function itemCaption(item: StepItem): string | null {
  const relationship = item.relationship;
  if (relationship) return `${relationship.fromLabel} → ${relationship.toLabel}`;
  if (item.metric) return item.metric.custom ? t('metric.custom') : (item.answer?.metric?.label ?? item.metric.template?.label ?? null);
  return null;
}

/**
 * The viewed step: where the user is (step, task, progress), what to do next, the items with their state, and the
 * button that completes the step. The head and the foot stay in view while the items scroll.
 */
export function StepPanel({ step, selectedTarget, busy, onSelect, onComplete, onAddMetric, overview, footer }: StepPanelProps) {
  const metrics = step.step === 'defineMetrics';
  const counter = step.counter;
  const allAnswered = counter.answered === counter.total;
  const left = counter.total - counter.answered;
  const action = overview ? nextAction(step, overview) : null;
  const counterText = t(counter.basis === 'walkthrough' ? 'counter.walkthrough' : 'counter.suggestion', {
    matched: counter.matched,
    compared: counter.compared,
  });

  return (
    <section className="step-panel" aria-labelledby="step-panel-title">
      <header className="step-panel__head">
        <p className="step-panel__eyebrow">
          {t('guide.stepOf', { number: guidedSteps.indexOf(step.step) + 1, total: guidedSteps.length })} · {t(`guidedStep.${step.step}`)}
        </p>
        <h3 id="step-panel-title" className="step-panel__title">
          {t(`guide.task.${step.step}`)}
        </h3>
        {counter.total > 0 && (
          <div className="step-progress">
            <progress className="step-progress__bar" max={counter.total} value={counter.answered} aria-label={t(`guidedStep.${step.step}`)} />
            <p className="step-progress__text" aria-live="polite">
              {t('counter.answered', { answered: counter.answered, total: counter.total })}
              {counter.compared > 0 && <> · {counterText}</>}
              {counter.skipped > 0 && <> · {t('counter.skipped', { count: counter.skipped })}</>}
            </p>
          </div>
        )}
        {action && (
          <p className={`step-panel__next${action.canComplete ? ' step-panel__next--ready' : ''}`} aria-live="polite">
            <Icon name={action.canComplete ? 'check' : 'arrow'} size={14} />
            <span>
              <strong>{t('guide.nextLabel')}</strong> {t(action.key, action.values)}
            </span>
          </p>
        )}
      </header>
      {step.intro && (
        <details className="step-panel__intro">
          <summary>{t('step.introSummary')}</summary>
          <p lang={sampleLang(step.intro)}>{sampleText(step.intro)}</p>
        </details>
      )}
      {metrics && step.items.length === 0 && <p className="panel__hint">{t('metric.empty')}</p>}
      <ul className="item-list item-list--steps">
        {step.items.map((item) => {
          const kind = markerKind(item);
          const caption = itemCaption(item);
          return (
            <li key={item.targetId}>
              <button
                type="button"
                className={`item-list__item${selectedTarget === item.targetId ? ' item-list__item--selected' : ''}`}
                aria-pressed={selectedTarget === item.targetId}
                onClick={() => {
                  onSelect(item.targetId);
                }}
              >
                <span className={`item-marker item-marker--${kind}`}>
                  <Icon name={markerIcons[kind]} size={14} />
                </span>
                <span className="item-list__text">
                  <span className="item-list__name">{item.targetId}</span>
                  {caption && <span className="item-list__caption">{caption}</span>}
                </span>
                {item.mark && <span className={`badge impact-badge impact-badge--${item.mark.kind}`}>{t(`impact.kind.${item.mark.kind}`)}</span>}
                <span className="visually-hidden"> ({t(`itemStatus.${kind}`)})</span>
              </button>
            </li>
          );
        })}
      </ul>
      <footer className="step-panel__foot">
        {metrics && step.status === 'current' && onAddMetric && (
          <button type="button" className="button step-panel__add" disabled={busy} onClick={onAddMetric}>
            {t('metric.add')}
          </button>
        )}
        {step.status === 'current' ? (
          <>
            <button
              type="button"
              className={`button button--primary step-panel__complete${allAnswered && !busy ? ' button--attention' : ''}`}
              disabled={!allAnswered || busy}
              aria-describedby="step-panel-left"
              onClick={onComplete}
            >
              {t('step.complete')}
            </button>
            <p id="step-panel-left" className="step-panel__left">
              {allAnswered ? t('step.readyToComplete') : t('step.itemsLeft', { count: left })}
            </p>
          </>
        ) : (
          <p className="step-panel__left">{t('step.completedReadOnly')}</p>
        )}
        {footer}
      </footer>
    </section>
  );
}
