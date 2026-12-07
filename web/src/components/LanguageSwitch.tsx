import { getLocale, locales, setLocale, t } from '../i18n';

/** EN / TR switch; the choice is remembered and wins over the browser's language. */
export function LanguageSwitch() {
  const current = getLocale();
  return (
    <div className="language-switch" role="group" aria-label={t('language.label')}>
      {locales.map((locale) => (
        <button
          key={locale}
          type="button"
          lang={locale}
          className={`chip${current === locale ? ' chip--active' : ''}`}
          aria-pressed={current === locale}
          onClick={() => {
            setLocale(locale);
          }}
        >
          {t(`language.${locale}`)}
        </button>
      ))}
    </div>
  );
}

/** Shown in another language above content that is still English (walkthrough notes, sample questions and texts). */
export function EnglishContentNote() {
  return getLocale() === 'en' ? null : <p className="english-note">{t('language.englishContent')}</p>;
}
