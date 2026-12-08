import { useEffect, useState } from 'react';
import { createAgentCode, fetchAgentCode, revokeAgentCode } from '../api/agent';
import { getLocale, t } from '../i18n';
import { AssistantConnect } from './AssistantConnect';
import { Icon } from './Icon';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';

/** The setup guide for AI assistants in the UI language. */
export function assistantGuideUrl(locale = getLocale()): string {
  return locale === 'tr' ? `${repositoryUrl}/blob/main/README.tr.md#kendi-ai-asistaninla-sor` : `${repositoryUrl}/blob/main/README.md#ask-your-ai-assistant`;
}

/** The message a user pastes into their assistant: connect with the code, then answer a question (appended by the user). */
export function assistantMessage(code: string): string {
  return t('agent.message', { code });
}

interface AssistantPanelProps {
  sessionId: string;
}

type Copied = 'message' | null;

/**
 * "Ask your AI assistant", once step 3 is completed: how to add the app to each assistant, a connection code made with
 * one click and a ready message to paste into any assistant. The code lives only in this component's memory, ends
 * with the session (24 hours) and can be revoked.
 */
export function AssistantPanel({ sessionId }: AssistantPanelProps) {
  const [message, setMessage] = useState<string | null>(null);
  const [active, setActive] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState<Copied>(null);

  useEffect(() => {
    const controller = new AbortController();
    fetchAgentCode(sessionId, controller.signal)
      .then((status) => {
        setActive(status.active);
      })
      .catch(() => undefined);
    return () => {
      controller.abort();
    };
  }, [sessionId]);

  const act = async (action: () => Promise<void>) => {
    setBusy(true);
    setError(null);
    try {
      await action();
    } catch (reason: unknown) {
      setError(reason instanceof Error ? reason.message : String(reason));
    } finally {
      setBusy(false);
    }
  };

  const copy = (text: string, what: Copied) => {
    // The clipboard exists only on secure pages (https or localhost); elsewhere the text stays visible to copy by hand.
    if (!('clipboard' in navigator)) return;
    void navigator.clipboard.writeText(text).then(() => {
      setCopied(what);
    });
  };

  const create = () =>
    void act(async () => {
      const created = await createAgentCode(sessionId);
      setMessage(assistantMessage(created.code));
      setActive(true);
      setCopied(null);
    });

  return (
    <section className="assistant-panel" aria-labelledby="assistant-panel-title">
      <h3 id="assistant-panel-title" className="assistant-panel__title">
        {t('agent.title')}
      </h3>
      <p className="assistant-panel__lead">{t('agent.lead')}</p>
      <ol className="connect-steps assistant-panel__steps">
        <li>
          <span>{t('agent.step.add')}</span>
          <AssistantConnect idPrefix="app-connect" />
        </li>
        <li>
          <span>{t('agent.step.code')}</span>
          {message === null && (
            <button type="button" className="button button--primary assistant-panel__create" disabled={busy} onClick={create}>
              {active ? t('agent.newCode') : t('agent.createCode')}
            </button>
          )}
        </li>
        <li>
          <span>{t('agent.step.message')}</span>
          {message !== null && (
            <>
              <textarea
                className="assistant-panel__message"
                aria-label={t('agent.messageLabel')}
                rows={5}
                value={message}
                onChange={(event) => {
                  setMessage(event.target.value);
                }}
              />
              <button type="button" className="button button--primary" onClick={() => { copy(message, 'message'); }}>
                {copied === 'message' ? t('agent.copied') : t('agent.copyMessage')}
              </button>
            </>
          )}
        </li>
      </ol>
      {(active || message !== null) && (
        <p className="assistant-panel__expiry">
          {t('agent.expiry')}{' '}
          <button
            type="button"
            className="button button--small"
            disabled={busy}
            onClick={() =>
              void act(async () => {
                await revokeAgentCode(sessionId);
                setMessage(null);
                setActive(false);
              })
            }
          >
            {t('agent.revoke')}
          </button>
        </p>
      )}
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
    </section>
  );
}

interface AssistantBannerProps {
  open: boolean;
  onOpen: () => void;
}

/** One line at the top of the steps once step 3 is completed; the panel itself opens on the right. */
export function AssistantBanner({ open, onOpen }: AssistantBannerProps) {
  return (
    <button type="button" className={`assistant-banner${open ? ' assistant-banner--open' : ''}`} aria-pressed={open} onClick={onOpen}>
      <Icon name="plug" size={16} />
      <span className="assistant-banner__text">
        <strong>{t('agent.title')}</strong>
        <span>{t('agent.bannerLine')}</span>
      </span>
      <Icon name="chevron" size={14} />
    </button>
  );
}
