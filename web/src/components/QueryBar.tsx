import { useId, useState, type SyntheticEvent } from 'react';
import { t } from '../i18n';
import { Icon } from './Icon';
import { KeyField } from './KeyField';

interface QueryBarProps {
  /** Questions are open (step 5 reached). */
  enabled: boolean;
  busy: boolean;
  /** The server has a model of its own: no key is needed. */
  serverModel: boolean;
  /** Free questions left today with the server's model. */
  remaining?: { remaining: number; limit: number } | null;
  apiKey: string;
  onApiKey: (value: string) => void;
  onAsk: (question: string, ablation: boolean) => void;
  /** Shown inside the steps panel on narrow screens rather than under the columns. */
  inline?: boolean;
}

/**
 * The one place to type a question of your own (step 5): the question, whether to also answer without the ontology,
 * and the user's API key when the server has no model. Ready-made questions need none of this.
 */
export function QueryBar({ enabled, busy, serverModel, remaining = null, apiKey, onApiKey, onAsk, inline = false }: QueryBarProps) {
  const [text, setText] = useState('');
  const [compare, setCompare] = useState(true);
  const [keyOpen, setKeyOpen] = useState(false);
  const inputId = useId();
  const keyId = useId();
  const hasKey = serverModel || apiKey.trim().length > 0;
  const canAsk = enabled && hasKey && !busy && text.trim().length > 0;

  const handleSubmit = (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!hasKey) {
      setKeyOpen(true);
      return;
    }
    if (!canAsk) return;
    onAsk(text.trim(), compare);
    setText('');
  };

  const placeholder = () => {
    if (!enabled) return t('query.unavailable');
    return hasKey ? t('query.placeholder') : t('query.barNeedsKey');
  };

  return (
    <form className={`query-bar${inline ? ' query-bar--inline' : ''}`} onSubmit={handleSubmit} aria-label={t('query.label')}>
      <div className="query-bar__row">
        <label htmlFor={inputId} className="visually-hidden">
          {t('query.label')}
        </label>
        <input
          id={inputId}
          className="query-bar__input"
          type="text"
          maxLength={300}
          value={text}
          placeholder={placeholder()}
          disabled={!enabled}
          onChange={(event) => {
            setText(event.target.value);
          }}
        />
        <button className="query-bar__submit" type="submit" disabled={!enabled || busy || text.trim().length === 0}>
          <Icon name="arrow" size={15} />
          {t('query.submit')}
        </button>
      </div>
      {enabled && (
        <div className="query-bar__options">
          <label className="query-bar__option">
            <input
              type="checkbox"
              checked={compare}
              onChange={(event) => {
                setCompare(event.target.checked);
              }}
            />
            {t('query.compare')}
          </label>
          {serverModel && remaining && <span className="query-bar__note">{t('query.ownServer', remaining)}</span>}
          {!serverModel && (
            <button
              type="button"
              className={`button button--small query-bar__key${apiKey.trim().length > 0 ? ' query-bar__key--set' : ''}`}
              aria-expanded={keyOpen}
              aria-controls={keyId}
              onClick={() => {
                setKeyOpen(!keyOpen);
              }}
            >
              {apiKey.trim().length > 0 ? t('query.keySet') : t('query.keyAdd')}
            </button>
          )}
        </div>
      )}
      {!serverModel && keyOpen && (
        <div id={keyId} className="query-bar__key-panel">
          <KeyField apiKey={apiKey} onChange={onApiKey} need={t('key.need.questions')} />
        </div>
      )}
    </form>
  );
}
