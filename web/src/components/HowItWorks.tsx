import { t } from '../i18n';
import { technicalDocsUrl } from './BehindTheScenes';

/** The start screen's explanation: what the app does, the three-part journey and the two paths. */
export function HowItWorks() {
  return (
    <section className="how-it-works" aria-labelledby="how-title">
      <h2 id="how-title" className="how-it-works__title">
        {t('how.title')}
      </h2>
      <p className="how-it-works__lead">{t('how.lead')}</p>
      <ol className="how-it-works__steps">
        {(['1', '2', '3'] as const).map((step) => (
          <li key={step} className="how-it-works__step">
            <span className="how-it-works__number" aria-hidden="true">
              {step}
            </span>
            <span>
              <strong>{t(`how.step${step}.title`)}</strong> {t(`how.step${step}.text`)}
            </span>
          </li>
        ))}
      </ol>
      <dl className="how-it-works__paths">
        <div>
          <dt>{t('how.explore.title')}</dt>
          <dd>{t('how.explore.text')}</dd>
        </div>
        <div>
          <dt>{t('how.build.title')}</dt>
          <dd>{t('how.build.text')}</dd>
        </div>
      </dl>
      <p className="how-it-works__technical">
        <a href={technicalDocsUrl(null)} target="_blank" rel="noopener noreferrer">
          {t('how.technical')}
        </a>
      </p>
    </section>
  );
}
