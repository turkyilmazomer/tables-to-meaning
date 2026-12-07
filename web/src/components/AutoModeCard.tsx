import { t } from '../i18n';
import { Icon } from './Icon';

interface AutoModeCardProps {
  busy: boolean;
  /** The sample has a walkthrough (Explore): Auto mode applies its answers instead of the suggestions. */
  walkthrough: boolean;
  onAuto: () => void;
}

/** Auto mode under the complete button: one click fills steps 1–4, so nobody has to answer every item by hand. */
export function AutoModeCard({ busy, walkthrough, onAuto }: AutoModeCardProps) {
  const hint = t(walkthrough ? 'ai.autoHint.explore' : 'ai.autoHint.build');
  return (
    <div className="auto-card">
      <button type="button" className="button button--quiet auto-card__button" disabled={busy} aria-describedby="auto-card-hint" onClick={onAuto}>
        <Icon name="wand" size={14} />
        {t('ai.autoAll')}
      </button>
      <details className="auto-card__more">
        <summary>{t('ai.autoWhat')}</summary>
        <p id="auto-card-hint">{hint}</p>
      </details>
    </div>
  );
}
