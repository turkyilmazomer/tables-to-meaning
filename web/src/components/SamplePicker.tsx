import type { Sample } from '../api/types';
import { t } from '../i18n';
import { sampleLang, sampleText } from '../i18n/sampleContent';
import { HowItWorks } from './HowItWorks';
import { UploadCard } from './UploadCard';

/** The sample a newcomer should open first: a familiar domain with readable names and declared relationships. */
export const recommendedSampleId = 'chinook';

/** The recommended sample first, the others in their catalogue order. */
export function orderSamples(samples: readonly Sample[]): Sample[] {
  return [...samples].sort((a, b) => Number(b.id === recommendedSampleId) - Number(a.id === recommendedSampleId));
}

interface SamplePickerProps {
  samples: Sample[] | null;
  error: string | null;
  onSelect: (sample: Sample) => void;
  /** The Build path: upload a database of your own. */
  onUpload?: (file: File) => void;
}

/** Cards for the bundled sample databases (Explore path). */
export function SamplePicker({ samples, error, onSelect, onUpload }: SamplePickerProps) {
  if (error) {
    return <p role="alert">{t('samples.error', { message: error })}</p>;
  }
  if (!samples) {
    return <p className="panel__hint">{t('samples.loading')}</p>;
  }

  return (
    <>
    <section className="sample-picker" aria-labelledby="samples-title">
      <h2 id="samples-title" className="sample-picker__title">
        {t('samples.title')}
      </h2>
      <p className="panel__hint">{t('samples.intro')}</p>
      <ul className="sample-picker__list">
        {orderSamples(samples).map((sample) => (
          <li key={sample.id} className={sample.id === recommendedSampleId ? 'sample-picker__recommended' : undefined}>
            <button
              type="button"
              className={`sample-card${sample.id === recommendedSampleId ? ' sample-card--recommended' : ''}`}
              onClick={() => {
                onSelect(sample);
              }}
              aria-label={t('samples.open', { title: sample.title })}
            >
              {sample.id === recommendedSampleId && <span className="sample-card__ribbon">{t('samples.recommended')}</span>}
              <span className="sample-card__title">
                {sample.title}
                {sample.synthetic && <span className="badge badge--muted"> {t('samples.synthetic')}</span>}
              </span>
              {sample.id === recommendedSampleId && <span className="sample-card__why">{t('samples.recommendedWhy')}</span>}
              <span className="sample-card__description" lang={sampleLang(sample.description)}>
                {sampleText(sample.description)}
              </span>
              <span className="sample-card__license">
                {t('samples.license', { license: sample.license, attribution: sample.attribution })}
              </span>
            </button>
          </li>
        ))}
        {onUpload && (
          <li>
            <UploadCard onUpload={onUpload} />
          </li>
        )}
      </ul>
    </section>
    <HowItWorks />
    </>
  );
}
