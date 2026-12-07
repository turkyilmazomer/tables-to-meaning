import type { Sample } from '../api/types';
import { t } from '../i18n';
import { HowItWorks } from './HowItWorks';
import { UploadCard } from './UploadCard';
import { EnglishContentNote } from './LanguageSwitch';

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
    <HowItWorks />
    <section className="sample-picker" aria-labelledby="samples-title">
      <h2 id="samples-title" className="sample-picker__title">
        {t('samples.title')}
      </h2>
      <p className="panel__hint">{t('samples.intro')}</p>
      <EnglishContentNote />
      <ul className="sample-picker__list">
        {samples.map((sample) => (
          <li key={sample.id}>
            <button
              type="button"
              className="sample-card"
              onClick={() => {
                onSelect(sample);
              }}
              aria-label={t('samples.open', { title: sample.title })}
            >
              <span className="sample-card__title">
                {sample.title}
                {sample.synthetic && <span className="badge badge--muted"> {t('samples.synthetic')}</span>}
              </span>
              <span className="sample-card__description">{sample.description}</span>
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
    </>
  );
}
