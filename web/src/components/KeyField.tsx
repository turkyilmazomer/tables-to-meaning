import { useId } from 'react';
import { t } from '../i18n';

/** Anthropic Console pages for a separate key and its spend limit (checked December 2026). */
export const consoleKeysUrl = 'https://platform.claude.com/settings/keys';
export const consoleSpendLimitsUrl = 'https://platform.claude.com/spending/spend-limits';

interface KeyFieldProps {
  apiKey: string;
  onChange: (value: string) => void;
  /** What the key is needed for here, and what works without it. */
  need: string;
}

/**
 * A Claude API key the user brings. It lives in React state only (never in localStorage, sessionStorage or a cookie)
 * and goes with the requests that need it. The note says exactly that, and suggests a separate key with a spend limit.
 */
export function KeyField({ apiKey, onChange, need }: KeyFieldProps) {
  const noteId = useId();
  return (
    <div className="key-field">
      <label className="answer-form__field">
        {t('key.label')}
        <span className="key-field__need">{need}</span>
        <input
          type="password"
          name="claude-api-key"
          autoComplete="off"
          spellCheck={false}
          data-1p-ignore="true"
          data-lpignore="true"
          aria-describedby={noteId}
          value={apiKey}
          onChange={(event) => {
            onChange(event.target.value);
          }}
        />
      </label>
      {apiKey.length > 0 && (
        <button
          type="button"
          className="button button--link key-field__forget"
          onClick={() => {
            onChange('');
          }}
        >
          {t('key.forget')}
        </button>
      )}
      <ul id={noteId} className="key-field__note">
        <li>{t('key.where')}</li>
        <li>{t('key.memory')}</li>
        <li>
          {t('key.advice')}{' '}
          <a href={consoleKeysUrl} target="_blank" rel="noopener noreferrer">
            {t('key.createLink')}
          </a>
          {' · '}
          <a href={consoleSpendLimitsUrl} target="_blank" rel="noopener noreferrer">
            {t('key.limitLink')}
          </a>
        </li>
      </ul>
    </div>
  );
}
