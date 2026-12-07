import { t } from '../i18n';

interface AutoModeCardProps {
  busy: boolean;
  /** The sample has a walkthrough (Explore): Auto mode applies its answers instead of the suggestions. */
  walkthrough: boolean;
  onAuto: () => void;
}

/** Auto mode, kept in view under the step: it completes steps 1–4 in one go. */
export function AutoModeCard({ busy, walkthrough, onAuto }: AutoModeCardProps) {
  return (
    <div className="ai-panel__auto auto-card">
      <button type="button" className="button" disabled={busy} onClick={onAuto}>
        {t('ai.auto')}
      </button>
      <span className="panel__hint">{t(walkthrough ? 'ai.autoHint.explore' : 'ai.autoHint.build')}</span>
    </div>
  );
}
