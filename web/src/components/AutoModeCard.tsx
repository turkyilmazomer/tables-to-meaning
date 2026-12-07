import { t } from '../i18n';

interface AutoModeCardProps {
  busy: boolean;
  /** The sample has a walkthrough (Explore): Auto mode applies its answers instead of the suggestions. */
  walkthrough: boolean;
  onAuto: () => void;
}

/** Auto mode at the top of the step: one click fills steps 1–4, so nobody has to answer every item by hand. */
export function AutoModeCard({ busy, walkthrough, onAuto }: AutoModeCardProps) {
  return (
    <div className="ai-panel__auto auto-card">
      <button type="button" className="button button--primary" disabled={busy} onClick={onAuto}>
        {t('ai.autoAll')}
      </button>
      <span className="panel__hint">{t(walkthrough ? 'ai.autoHint.explore' : 'ai.autoHint.build')}</span>
    </div>
  );
}
