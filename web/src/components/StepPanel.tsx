import type { SessionOverview, StepItem, StepView } from '../api/guided';
import { nextAction } from '../guided/guide';
import { t } from '../i18n';
import { EnglishContentNote } from './LanguageSwitch';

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
  /** The tips are hidden: offer to show them again. */
  onShowTips?: () => void;
}

function itemMarker(item: StepItem): { className: string; label: string } {
  if (item.status === 'pending') return { className: 'pending', label: t('itemStatus.pending') };
  if (item.status === 'skipped') return { className: 'skipped', label: t('itemStatus.skipped') };
  if (item.firstAnswerMatched === true) return { className: 'matched', label: t('itemStatus.matched') };
  if (item.firstAnswerMatched === false) return { className: 'differs', label: t('itemStatus.differs') };
  return { className: 'decided', label: t('itemStatus.decided') };
}

function itemCaption(item: StepItem): string | null {
  const relationship = item.relationship;
  if (relationship) return `${relationship.fromLabel} → ${relationship.toLabel}`;
  if (item.metric) return item.metric.custom ? t('metric.custom') : (item.answer?.metric?.label ?? item.metric.template?.label ?? null);
  return null;
}

/** Intro, score and items of the viewed step, plus the button that completes it. */
export function StepPanel({ step, selectedTarget, busy, onSelect, onComplete, onAddMetric, overview, onShowTips }: StepPanelProps) {
  const metrics = step.step === 'defineMetrics';
  const counter = step.counter;
  const allAnswered = counter.answered === counter.total;
  const action = overview ? nextAction(step, overview) : null;
  const counterText = t(counter.basis === 'walkthrough' ? 'counter.walkthrough' : 'counter.suggestion', {
    matched: counter.matched,
    compared: counter.compared,
  });

  return (
    <section className="step-panel" aria-labelledby="step-panel-title">
      <h3 id="step-panel-title" className="step-panel__title">
        {t(`guidedStep.${step.step}`)}
      </h3>
      {action && (
        <p className={`step-panel__next${action.canComplete ? ' step-panel__next--ready' : ''}`} aria-live="polite">
          <strong>{t('guide.nextLabel')}</strong> {t(action.key, action.values)}
          {onShowTips && (
            <>
              {' '}
              <button type="button" className="button button--link" onClick={onShowTips}>
                {t('guide.show')}
              </button>
            </>
          )}
        </p>
      )}
      {step.intro && (
        <>
          <EnglishContentNote />
          <p className="panel__hint" lang="en">
            {step.intro}
          </p>
        </>
      )}
      <p className="step-panel__counter" aria-live="polite">
        {counterText}
        {counter.skipped > 0 && <> · {t('counter.skipped', { count: counter.skipped })}</>}
        <> · {t('counter.answered', { answered: counter.answered, total: counter.total })}</>
      </p>
      {metrics && step.items.length === 0 && <p className="panel__hint">{t('metric.empty')}</p>}
      <ul className="item-list">
        {step.items.map((item) => {
          const marker = itemMarker(item);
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
                <span className={`item-marker item-marker--${marker.className}`} aria-hidden="true" />
                <span className="item-list__text">
                  <span className="item-list__name">{item.targetId}</span>
                  {caption && <span className="item-list__caption">{caption}</span>}
                </span>
                {item.mark && <span className={`badge impact-badge impact-badge--${item.mark.kind}`}>{t(`impact.kind.${item.mark.kind}`)}</span>}
                <span className="visually-hidden"> ({marker.label})</span>
              </button>
            </li>
          );
        })}
      </ul>
      {metrics && step.status === 'current' && onAddMetric && (
        <button type="button" className="button step-panel__add" disabled={busy} onClick={onAddMetric}>
          {t('metric.add')}
        </button>
      )}
      {step.status === 'current' ? (
        <button type="button" className={`button button--primary step-panel__complete${allAnswered && !busy ? ' button--attention' : ''}`} disabled={!allAnswered || busy} onClick={onComplete}>
          {t('step.complete')}
        </button>
      ) : (
        <p className="panel__hint">{t('step.completedReadOnly')}</p>
      )}
    </section>
  );
}
