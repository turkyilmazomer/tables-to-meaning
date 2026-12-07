import { useEffect, useState } from 'react';
import { claudeCodeCommand, createAgentCode, cursorInstallUrl, fetchAgentCode, mcpEndpoint, revokeAgentCode, vscodeInstallUrl } from '../api/agent';
import { getLocale, t } from '../i18n';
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

type Copied = 'address' | 'message' | 'command' | null;

/**
 * "Ask your AI assistant", once step 3 is completed: the MCP address with one line on adding it, a connection code made
 * with one click and a ready message to paste into any assistant. The code lives only in this component's memory, ends
 * with the session (24 hours) and can be revoked.
 */
export function AssistantPanel({ sessionId }: AssistantPanelProps) {
  const [message, setMessage] = useState<string | null>(null);
  const [active, setActive] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState<Copied>(null);
  const endpoint = mcpEndpoint();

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
      <ol className="assistant-panel__steps">
        <li>
          <span>{t('agent.step.address')}</span>
          <span className="agent-connect__row">
            <code className="agent-connect__value">{endpoint}</code>
            <button type="button" className="button button--small" onClick={() => { copy(endpoint, 'address'); }}>
              {copied === 'address' ? t('agent.copied') : t('agent.copy')}
            </button>
          </span>
          <span className="assistant-panel__hint">
            {t('agent.claudeAi')}{' '}
            <a href={assistantGuideUrl()} target="_blank" rel="noopener noreferrer">
              {t('agent.guide')}
            </a>
          </span>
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
      <details className="assistant-panel__editors">
        <summary>{t('agent.install')}</summary>
        <div className="agent-connect__actions">
          <a className="button button--small" href={vscodeInstallUrl(endpoint)}>
            {t('agent.installVsCode')}
          </a>
          <a className="button button--small" href={cursorInstallUrl(endpoint)}>
            {t('agent.installCursor')}
          </a>
        </div>
        <span className="agent-connect__row">
          <code className="agent-connect__value">{claudeCodeCommand(endpoint)}</code>
          <button type="button" className="button button--small" onClick={() => { copy(claudeCodeCommand(endpoint), 'command'); }}>
            {copied === 'command' ? t('agent.copied') : t('agent.copy')}
          </button>
        </span>
      </details>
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
