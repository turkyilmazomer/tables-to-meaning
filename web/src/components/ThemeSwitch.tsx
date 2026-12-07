import { t } from '../i18n';
import { setTheme, themeChoices, useTheme, type ThemeChoice } from '../state/theme';
import { Icon, type IconName } from './Icon';

const icons: Readonly<Record<ThemeChoice, IconName>> = { system: 'monitor', light: 'sun', dark: 'moon' };

/** System / light / dark: the choice is remembered in this browser. */
export function ThemeSwitch() {
  const current = useTheme();
  return (
    <div className="theme-switch" role="group" aria-label={t('theme.label')}>
      {themeChoices.map((choice) => (
        <button
          key={choice}
          type="button"
          className={`theme-switch__option${current === choice ? ' theme-switch__option--active' : ''}`}
          aria-pressed={current === choice}
          title={t(`theme.${choice}`)}
          onClick={() => {
            setTheme(choice);
          }}
        >
          <Icon name={icons[choice]} label={t(`theme.${choice}`)} size={15} />
        </button>
      ))}
    </div>
  );
}
