import { useEffect, useState } from 'react';
import { createAgentCode, fetchAgentCode, mcpEndpoint, revokeAgentCode } from '../api/agent';
import { getLocale, t } from '../i18n';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';

/** The setup guide in the UI language. */
export function agentGuideUrl(locale = getLocale()): string {
  return locale === 'tr' ? `${repositoryUrl}/blob/main/README.tr.md#claudeunla-sor` : `${repositoryUrl}/blob/main/README.md#ask-with-your-own-agent`;
}

interface ClaudeConnectPanelProps {
  sessionId: string;
}

/**
 * Step 5: connect your own agent (Claude or another MCP client) to this session. The connection code is shown once,
 * kept only in this component's memory, and can be revoked; the samples need no code at all.
 */
export function ClaudeConnectPanel({ sessionId }: ClaudeConnectPanelProps) {
  const [code, setCode] = useState<string | null>(null);
  const [active, setActive] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState<'address' | 'code' | null>(null);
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

  const copy = (text: string, what: 'address' | 'code') => {
    // The clipboard exists only on secure pages (https or localhost); elsewhere the value stays visible to copy by hand.
    if (!('clipboard' in navigator)) return;
    void navigator.clipboard.writeText(text).then(() => {
      setCopied(what);
    });
  };

  return (
    <section className="agent-connect" aria-labelledby="agent-connect-title">
      <h4 id="agent-connect-title" className="query-panel__heading">
        {t('agent.title')}
      </h4>
      <p className="panel__hint">{t('agent.intro')}</p>
      <div className="agent-connect__row">
        <code className="agent-connect__value">{endpoint}</code>
        <button type="button" className="button button--small" onClick={() => { copy(endpoint, 'address'); }}>
          {copied === 'address' ? t('agent.copied') : t('agent.copy')}
        </button>
      </div>
      <p className="panel__hint">{t('agent.samplesNoCode')}</p>
      {code ? (
        <div className="agent-connect__code" role="status">
          <p className="agent-connect__label">{t('agent.codeLabel')}</p>
          <div className="agent-connect__row">
            <code className="agent-connect__value agent-connect__value--secret">{code}</code>
            <button type="button" className="button button--small" onClick={() => { copy(code, 'code'); }}>
              {copied === 'code' ? t('agent.copied') : t('agent.copy')}
            </button>
          </div>
          <p className="agent-connect__warning">{t('agent.codeWarning')}</p>
          <p className="panel__hint">{t('agent.codeHowTo')}</p>
        </div>
      ) : (
        active && <p className="panel__hint">{t('agent.codeActive')}</p>
      )}
      <div className="agent-connect__actions">
        <button
          type="button"
          className="button"
          disabled={busy}
          onClick={() =>
            void act(async () => {
              const created = await createAgentCode(sessionId);
              setCode(created.code);
              setActive(true);
              setCopied(null);
            })
          }
        >
          {active ? t('agent.newCode') : t('agent.createCode')}
        </button>
        {active && (
          <button
            type="button"
            className="button"
            disabled={busy}
            onClick={() =>
              void act(async () => {
                await revokeAgentCode(sessionId);
                setCode(null);
                setActive(false);
              })
            }
          >
            {t('agent.revoke')}
          </button>
        )}
      </div>
      {error && (
        <p role="alert" className="decision-card__error">
          {error}
        </p>
      )}
      <a href={agentGuideUrl()} target="_blank" rel="noopener noreferrer">
        {t('agent.guide')}
      </a>
    </section>
  );
}
