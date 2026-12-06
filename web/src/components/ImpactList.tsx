import type { ImpactMark } from '../api/guided';
import { t } from '../i18n';

/** "Review: Genre was classified differently". */
export function markText(mark: ImpactMark): string {
  return t('impact.mark', {
    kind: t(`impact.kind.${mark.kind}`),
    reason: t(`impact.reason.${mark.reason}`, { target: mark.causeTargetId }),
  });
}

/** What a change in a completed step did to later items. */
export function ImpactList({ marks }: { marks: ImpactMark[] }) {
  if (marks.length === 0) return <p className="panel__hint">{t('impact.none')}</p>;
  return (
    <div className="impact-list" role="status">
      <p>{t('impact.title')}</p>
      <ul>
        {marks.map((mark) => (
          <li key={`${mark.step}:${mark.targetId}`} className={`impact impact--${mark.kind}`}>
            <span className="impact__step">{t(`guidedStep.${mark.step}`)}</span> · <strong>{mark.targetId}</strong> — {markText(mark)}
          </li>
        ))}
      </ul>
    </div>
  );
}
