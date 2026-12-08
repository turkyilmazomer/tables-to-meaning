import { useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { claudeCodeCommand, cursorInstallUrl, mcpEndpoint, serverName, vscodeInstallUrl } from '../api/agent';
import { t, type MessageKey } from '../i18n';
import { Icon } from './Icon';

/** The assistants with a tab of their own; the rest share one. */
const clients = ['claude', 'chatgpt', 'editors', 'others'] as const;
type Client = (typeof clients)[number];

/** Official setup pages (checked 7 December 2026, as listed in the README). */
const sources = {
  claude: 'https://support.claude.com/en/articles/11175166-get-started-with-custom-connectors-using-remote-mcp',
  chatgpt: 'https://help.openai.com/en/articles/12584461-developer-mode-and-mcp-apps-in-chatgpt',
  gemini: 'https://support.google.com/gemini/answer/17209137',
  mistral: 'https://docs.mistral.ai/le-chat/knowledge-integrations/connectors/mcp-connectors',
  copilot: 'https://learn.microsoft.com/en-us/microsoft-copilot-studio/mcp-add-existing-server-to-agent',
} as const;

/** The other assistants: what they need and where their own guide is. */
const others: readonly { name: string; text: MessageKey; source: string }[] = [
  { name: 'Gemini', text: 'connect.others.gemini', source: sources.gemini },
  { name: 'Mistral Le Chat', text: 'connect.others.mistral', source: sources.mistral },
  { name: 'Microsoft Copilot Studio', text: 'connect.others.copilot', source: sources.copilot },
];

/** The editors' mcp.json entry (Cursor's format; VS Code takes the same server under "servers" with type "http"). */
export function editorConfig(endpoint: string): string {
  return JSON.stringify({ mcpServers: { [serverName]: { url: endpoint } } }, null, 2);
}

/** A value to copy, with its button; without a clipboard (non-secure pages) the text stays selectable. */
export function CopyRow({ value, label, block = false }: { value: string; label: string; block?: boolean }) {
  const [copied, setCopied] = useState(false);
  const copy = () => {
    if (!('clipboard' in navigator)) return;
    void navigator.clipboard.writeText(value).then(() => {
      setCopied(true);
    });
  };
  return (
    <div className={`connect-copy${block ? ' connect-copy--block' : ''}`}>
      {block ? <pre className="connect-copy__value">{value}</pre> : <code className="connect-copy__value">{value}</code>}
      <button type="button" className="button button--small connect-copy__button" aria-label={`${t('agent.copy')}: ${label}`} onClick={copy}>
        {copied ? t('agent.copied') : t('agent.copy')}
      </button>
    </div>
  );
}

/** Numbered steps with the numbers in circles, readable on a phone. */
function Steps({ children }: { children: ReactNode }) {
  return <ol className="connect-steps">{children}</ol>;
}

function SourceLink({ href }: { href: string }) {
  return (
    <a className="connect-source" href={href} target="_blank" rel="noopener noreferrer">
      {t('connect.source')}
      <Icon name="arrow" size={13} />
    </a>
  );
}

/** One assistant's panel. */
function ClientPanel({ client, endpoint }: { client: Client; endpoint: string }) {
  switch (client) {
    case 'claude':
      return (
        <>
          <p className="connect-plans">{t('connect.claude.plans')}</p>
          <Steps>
            <li>{t('connect.claude.step1')}</li>
            <li>
              {t('connect.claude.step2')}
              <CopyRow value={endpoint} label={t('connect.address')} />
            </li>
            <li>{t('connect.claude.step3')}</li>
          </Steps>
          <SourceLink href={sources.claude} />
        </>
      );
    case 'chatgpt':
      return (
        <>
          <p className="connect-plans">{t('connect.chatgpt.plans')}</p>
          <Steps>
            <li>{t('connect.chatgpt.step1')}</li>
            <li>
              {t('connect.chatgpt.step2')}
              <CopyRow value={endpoint} label={t('connect.address')} />
            </li>
            <li>{t('connect.chatgpt.step3')}</li>
          </Steps>
          <SourceLink href={sources.chatgpt} />
        </>
      );
    case 'editors':
      return (
        <>
          <p className="connect-plans">{t('connect.editors.plans')}</p>
          <div className="connect-actions">
            <a className="button" href={vscodeInstallUrl(endpoint)}>
              {t('agent.installVsCode')}
            </a>
            <a className="button" href={cursorInstallUrl(endpoint)}>
              {t('agent.installCursor')}
            </a>
          </div>
          <p className="connect-label">{t('connect.editors.config')}</p>
          <CopyRow value={editorConfig(endpoint)} label="mcp.json" block />
          <p className="connect-label">Claude Code</p>
          <CopyRow value={claudeCodeCommand(endpoint)} label="Claude Code" block />
        </>
      );
    case 'others':
      return (
        <>
          <p className="connect-plans">{t('connect.others.plans')}</p>
          <CopyRow value={endpoint} label={t('connect.address')} />
          <ul className="connect-others">
            {others.map((other) => (
              <li key={other.name}>
                <strong>{other.name}</strong>
                <span>{t(other.text)}</span>
                <SourceLink href={other.source} />
              </li>
            ))}
          </ul>
        </>
      );
  }
}

/**
 * How to add the app to an AI assistant as a remote MCP server: a tab per assistant (Claude, ChatGPT, the editors, the
 * rest), each with its own steps, the address to copy and the assistant's official guide.
 */
export function AssistantConnect({ idPrefix = 'connect' }: { idPrefix?: string }) {
  const [client, setClient] = useState<Client>('claude');
  const tabs = useRef<(HTMLButtonElement | null)[]>([]);
  const endpoint = mcpEndpoint();

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const index = clients.indexOf(client);
    const next =
      event.key === 'ArrowRight' ? (index + 1) % clients.length
      : event.key === 'ArrowLeft' ? (index - 1 + clients.length) % clients.length
      : event.key === 'Home' ? 0
      : event.key === 'End' ? clients.length - 1
      : null;
    if (next === null) return;
    event.preventDefault();
    setClient(clients[next] ?? 'claude');
    tabs.current[next]?.focus();
  };

  return (
    <div className="connect">
      <div className="connect-tabs" role="tablist" aria-label={t('connect.tabs')} onKeyDown={onKeyDown}>
        {clients.map((candidate, index) => (
          <button
            key={candidate}
            ref={(element) => {
              tabs.current[index] = element;
            }}
            type="button"
            role="tab"
            id={`${idPrefix}-tab-${candidate}`}
            aria-selected={client === candidate}
            aria-controls={`${idPrefix}-panel`}
            tabIndex={client === candidate ? 0 : -1}
            className={`connect-tab${client === candidate ? ' connect-tab--active' : ''}`}
            onClick={() => {
              setClient(candidate);
            }}
          >
            {t(`connect.tab.${candidate}`)}
          </button>
        ))}
      </div>
      <div className="connect-panel" role="tabpanel" id={`${idPrefix}-panel`} aria-labelledby={`${idPrefix}-tab-${client}`}>
        <ClientPanel client={client} endpoint={endpoint} />
      </div>
    </div>
  );
}
