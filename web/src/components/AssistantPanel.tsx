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

/**
 * The message a user pastes into their assistant: connect with the code, then answer a question (appended by the user),
 * or, with a code that allows building, build the ontology.
 */
export function assistantMessage(code: string, canBuild = false): string {
  return t(canBuild ? 'agent.messageBuild' : 'agent.message', { code });
}

interface AssistantPanelProps {
  sessionId: string;
  /** Steps 1 to 3 are completed, so the assistant can read the ontology and run queries. */
  queriesReady?: boolean;
}

type Copied = 'message' | null;

/**
 * "Ask your AI assistant": how to add the app to each assistant, a connection code made with one click (optionally
 * letting the assistant build the ontology in steps 1 to 4) and a ready message to paste into any assistant. The code
 * lives only in this component's memory, ends with the session (24 hours) and can be revoked.
 */
export function AssistantPanel({ sessionId, queriesReady = true }: AssistantPanelProps) {
  const [message, setMessage] = useState<string | null>(null);
  const [active, setActive] = useState(false);
  const [canBuild, setCanBuild] = useState(!queriesReady);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState<Copied>(null);

  useEffect(() => {
    const controller = new AbortController();
    fetchAgentCode(sessionId, controller.signal)
      .then((status) => {
        setActive(status.active);
        if (status.active) setCanBuild(status.canBuild);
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
      const created = await createAgentCode(sessionId, canBuild);
      setMessage(assistantMessage(created.code, canBuild));
      setActive(true);
      setCopied(null);
    });

  return (
    <section className="assistant-panel" aria-labelledby="assistant-panel-title">
      <h3 id="assistant-panel-title" className="assistant-panel__title">
        {t('agent.title')}
      </h3>
      <p className="assistant-panel__lead">{t(queriesReady ? 'agent.lead' : 'agent.leadBuild')}</p>
      <p className="assistant-panel__note">{t('agent.dataNote')}</p>
      <ol className="connect-steps assistant-panel__steps">
        <li>
          <span>{t('agent.step.add')}</span>
          <AssistantConnect idPrefix="app-connect" />
        </li>
        <li>
          <span>{t('agent.step.code')}</span>
          <label className="assistant-panel__build">
            <input
              type="checkbox"
              checked={canBuild}
              disabled={busy}
              onChange={(event) => {
                setCanBuild(event.target.checked);
                setMessage(null);
              }}
            />
            <span>
              <strong>{t('agent.canBuild')}</strong>
              <span>{t('agent.canBuildHint')}</span>
            </span>
          </label>
          {!queriesReady && !canBuild && <p className="notice">{t('agent.needsSteps')}</p>}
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
  /** Steps 1 to 3 are completed (the line then says the assistant can query; before, that it can build). */
  queriesReady?: boolean;
}

/** One line at the top of the steps panel; the panel itself opens on the right. */
export function AssistantBanner({ open, onOpen, queriesReady = true }: AssistantBannerProps) {
  return (
    <button type="button" className={`assistant-banner${open ? ' assistant-banner--open' : ''}`} aria-pressed={open} onClick={onOpen}>
      <Icon name="plug" size={16} />
      <span className="assistant-banner__text">
        <strong>{t('agent.title')}</strong>
        <span>{t(queriesReady ? 'agent.bannerLine' : 'agent.bannerLineBuild')}</span>
      </span>
      <Icon name="chevron" size={14} />
    </button>
  );
}
