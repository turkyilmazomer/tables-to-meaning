import { t } from '../i18n';
import { Icon, type IconName } from './Icon';

export type MobileView = 'steps' | 'graph' | 'detail';

const views: readonly MobileView[] = ['steps', 'graph', 'detail'];
const tabIcons: Readonly<Record<MobileView, IconName>> = { steps: 'steps', graph: 'graph', detail: 'panel' };

interface MobileTabsProps {
  view: MobileView;
  onChange: (view: MobileView) => void;
  /** Something new is waiting in the details (a card or an answer) while another tab is shown. */
  detailBadge?: boolean;
}

/** The bottom tab bar of narrow screens: steps, graph, details. On tablets the steps stay beside, so that tab hides. */
export function MobileTabs({ view, onChange, detailBadge = false }: MobileTabsProps) {
  return (
    <nav className="mobile-tabs" aria-label={t('mobile.tabs')}>
      {views.map((candidate) => (
        <button
          key={candidate}
          type="button"
          className={`mobile-tabs__tab mobile-tabs__tab--${candidate}${view === candidate ? ' mobile-tabs__tab--active' : ''}`}
          aria-pressed={view === candidate}
          onClick={() => {
            onChange(candidate);
          }}
        >
          <span className="mobile-tabs__icon" aria-hidden="true">
            <Icon name={tabIcons[candidate]} size={20} />
          </span>
          {t(`mobile.${candidate}`)}
          {candidate === 'detail' && detailBadge && view !== 'detail' && <span className="mobile-tabs__badge" aria-label={t('mobile.new')} />}
        </button>
      ))}
    </nav>
  );
}
