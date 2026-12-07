import { useState, type SyntheticEvent } from 'react';
import { t } from '../i18n';

interface UploadCardProps {
  onUpload: (file: File) => void;
}

/** The Build path: upload a SQLite file of your own. */
export function UploadCard({ onUpload }: UploadCardProps) {
  const [file, setFile] = useState<File | null>(null);

  const submit = (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (file) onUpload(file);
  };

  return (
    <form className="sample-card upload-card" onSubmit={submit} aria-labelledby="upload-title">
      <span id="upload-title" className="sample-card__title">
        {t('upload.title')}
      </span>
      <span className="sample-card__description">{t('upload.intro')}</span>
      <label className="answer-form__field">
        {t('upload.choose')}
        <input
          type="file"
          accept=".sqlite,.sqlite3,.db,application/vnd.sqlite3,application/x-sqlite3"
          onChange={(event) => {
            setFile(event.target.files?.[0] ?? null);
          }}
        />
      </label>
      <span className="sample-card__license">{t('upload.privacy')}</span>
      <button type="submit" className="button button--primary" disabled={file === null}>
        {t('upload.submit')}
      </button>
    </form>
  );
}
