import { useState, type SyntheticEvent } from 'react';
import { t } from '../i18n';

interface QueryBarProps {
  /** Questions can be asked (step 5 is open and a model is available). */
  enabled: boolean;
  busy: boolean;
  onAsk: (question: string) => void;
  /** Why the bar is disabled (defaults to "questions open in step 5"). */
  disabledHint?: string;
}

/** Bottom bar for natural-language questions (step 5). */
export function QueryBar({ enabled, busy, onAsk, disabledHint }: QueryBarProps) {
  const [text, setText] = useState('');
  const handleSubmit = (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    const question = text.trim();
    if (!enabled || busy || question.length === 0) return;
    onAsk(question);
    setText('');
  };

  return (
    <form className="query-bar" onSubmit={handleSubmit} aria-label={t('query.label')}>
      <label htmlFor="query-input" className="visually-hidden">
        {t('query.label')}
      </label>
      <input
        id="query-input"
        className="query-bar__input"
        type="text"
        maxLength={300}
        value={text}
        placeholder={enabled ? t('query.placeholder') : (disabledHint ?? t('query.unavailable'))}
        disabled={!enabled}
        onChange={(event) => {
          setText(event.target.value);
        }}
      />
      <button className="query-bar__submit" type="submit" disabled={!enabled || busy || text.trim().length === 0}>
        {t('query.submit')}
      </button>
    </form>
  );
}
