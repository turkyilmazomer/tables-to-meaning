import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { claudeCodeCommand, cursorInstallUrl, mcpEndpoint, vscodeInstallUrl, watchIdOf } from '../api/agent';
import type { AnswerView } from '../api/query';
import { answer, traceOntology } from '../test/queryFixtures';
import { assistantGuideUrl, assistantMessage, AssistantPanel } from './AssistantPanel';
import { setLocale } from '../i18n';
import { mergeAnswer, WatchView } from './WatchView';

// The watch page test checks the list and the trace card; the graph itself (Cytoscape) is covered by its own tests.
vi.mock('./OntologyGraph', () => ({ OntologyGraph: () => <div data-testid="graph" /> }));

/** A stand-in for the browser's EventSource that the test drives. */
class FakeEventSource {
  static last: FakeEventSource | null = null;
  readonly listeners = new Map<string, (event: MessageEvent<string>) => void>();
  closed = false;

  constructor(readonly url: string) {
    FakeEventSource.last = this;
  }

  addEventListener(type: string, listener: (event: MessageEvent<string>) => void) {
    this.listeners.set(type, listener);
  }

  removeEventListener(type: string) {
    this.listeners.delete(type);
  }

  close() {
    this.closed = true;
  }

  emit(type: string, data: unknown) {
    this.listeners.get(type)?.(new MessageEvent(type, { data: JSON.stringify(data) }));
  }
}

const json = (body: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }));

const agentAnswer = (id: string, question: string, attempts = 1): AnswerView => ({
  ...answer,
  id,
  question,
  source: 'agent',
  ontology: { ...answer.ontology, freshness: 'agent', trace: { ...answer.ontology.trace, question, attempts: Array.from({ length: attempts }, () => ({ sqlTemplate: 'SELECT 1', sql: 'SELECT 1', error: null })) } },
});

describe('Ask your AI assistant', () => {
  afterEach(() => {
    FakeEventSource.last = null;
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('creates a code with one click, shows a ready message to copy, and revokes it', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((_input, init) => {
      const method = init?.method ?? 'GET';
      if (method === 'POST') return json({ code: 'abcDEF123_secret-code0' });
      if (method === 'DELETE') return Promise.resolve(new Response(null, { status: 204 }));
      return json({ active: false });
    });
    const writeText = vi.fn(() => Promise.resolve());
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    render(<AssistantPanel sessionId="s1" />);

    expect(screen.getByRole('heading', { name: 'Ask your AI assistant' })).toBeInTheDocument();
    expect(screen.getByText(mcpEndpoint())).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Claude', selected: true })).toBeInTheDocument();
    expect(screen.getByText(/Choose Add custom connector/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Official setup guide/ })).toHaveAttribute('href', expect.stringContaining('support.claude.com') as string);
    await userEvent.click(screen.getByRole('button', { name: 'Create a connection code' }));

    const message = await screen.findByRole('textbox', { name: 'Message for your assistant' });
    expect(message).toHaveValue('Connect to Tables to Meaning with this connection code: abcDEF123_secret-code0. Then answer this question about the database: ');
    await userEvent.type(message, 'Which genre sells most?');
    await userEvent.click(screen.getByRole('button', { name: 'Copy the message' }));
    expect(writeText).toHaveBeenCalledWith(expect.stringMatching(/abcDEF123_secret-code0\. Then answer this question about the database: Which genre sells most\?$/));
    expect(await screen.findByRole('button', { name: 'Copied' })).toBeInTheDocument();
    expect(screen.getByText(/ends with this session \(24 hours\)/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Revoke' }));

    await waitFor(() => {
      expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    });
    expect(fetchMock).toHaveBeenCalledWith('/api/sessions/s1/agent/code', { method: 'DELETE' });
  });

  it('lets the assistant build when the user allows it, which is the default before step 3', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((_input, init) =>
      (init?.method ?? 'GET') === 'POST' ? json({ code: 'buildCODE123_secret00' }) : json({ active: false, canBuild: false }),
    );
    render(<AssistantPanel sessionId="s1" queriesReady={false} />);

    expect(screen.getByText(/it can build this ontology with you in steps 1 to 4/)).toBeInTheDocument();
    expect(screen.queryByText(/Your ontology is ready/)).not.toBeInTheDocument();
    expect(screen.getByText(/that data goes to your assistant's account/)).toBeInTheDocument();
    const allow = screen.getByRole('checkbox', { name: /Let the assistant make decisions/ });
    expect(allow).toBeChecked();
    await userEvent.click(allow);
    expect(screen.getByText(/needs steps 1 to 3 completed/)).toBeInTheDocument();
    await userEvent.click(allow);
    await userEvent.click(screen.getByRole('button', { name: 'Create a connection code' }));

    const message = await screen.findByRole('textbox', { name: 'Message for your assistant' });
    expect((message as HTMLTextAreaElement).value).toMatch(/buildCODE123_secret00\. Then build the ontology of this database with me/);
    const post = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST');
    expect(post?.[1]?.body).toBe(JSON.stringify({ canBuild: true }));
  });

  it('writes the message and the guide link in Turkish, naming no single assistant', () => {
    setLocale('tr');
    try {
      expect(assistantMessage('KOD')).toBe("Tables to Meaning'e şu bağlantı koduyla bağlan: KOD. Sonra bu veritabanı hakkında şu soruyu cevapla: ");
      expect(assistantGuideUrl()).toMatch(/README\.tr\.md#kendi-ai-asistaninla-sor$/);
    } finally {
      setLocale('en');
    }
    expect(assistantMessage('KOD')).not.toMatch(/Claude|ChatGPT|Gemini/);
    expect(assistantGuideUrl('en')).toMatch(/README\.md#ask-your-ai-assistant$/);
  });

  it('offers a new code when one is active and shows the server error when creating fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation((_input, init) =>
      init?.method === 'POST' ? json({ title: 'Too many requests.', code: 'limit.rate' }, 429) : json({ active: true }),
    );
    render(<AssistantPanel sessionId="s1" />);

    await userEvent.click(await screen.findByRole('button', { name: 'Create a new code' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(/Too many requests/);
    expect(screen.getByRole('button', { name: 'Revoke' })).toBeInTheDocument();
  });

  it('shows an agent query live on the watch page and merges a repair into the same question', async () => {
    vi.stubGlobal('EventSource', FakeEventSource);
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => json({ title: 'Chinook', description: 'Music', ontology: traceOntology, answers: [] }));
    render(<WatchView watchId="watch-12345" />);

    expect(await screen.findByText(/Waiting for your assistant's first query/)).toBeInTheDocument();
    await waitFor(() => {
      expect(FakeEventSource.last?.url).toBe('/api/watch/watch-12345/events');
    });
    act(() => {
      FakeEventSource.last?.emit('answer', agentAnswer('a1', 'Which genre sells most?'));
    });
    expect(await screen.findByRole('heading', { name: 'Which genre sells most?' })).toBeInTheDocument();
    act(() => {
      FakeEventSource.last?.emit('answer', agentAnswer('a1', 'Which genre sells most?', 2));
    });

    expect(await screen.findByText('2 SQL attempts (repaired)')).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: /Which genre sells most\?/ })).toHaveLength(1);
    expect(screen.getByText(/Written by your own AI assistant through the MCP tools/)).toBeInTheDocument();
  });

  it('says when a watch page has expired', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => json({ title: 'gone', code: 'agent.contextExpired' }, 404));
    render(<WatchView watchId="watch-12345" />);

    expect(await screen.findByRole('alert')).toHaveTextContent(/expired or does not exist/);
  });

  it('builds one-click install links in the formats VS Code and Cursor read', () => {
    const endpoint = 'https://ontology.omerturkyilmaz.com/mcp';

    const vscode = vscodeInstallUrl(endpoint);
    const cursor = new URL(cursorInstallUrl(endpoint));

    expect(vscode.startsWith('vscode:mcp/install?')).toBe(true);
    expect(JSON.parse(decodeURIComponent(vscode.slice('vscode:mcp/install?'.length)))).toEqual({ name: 'tables-to-meaning', type: 'http', url: endpoint });
    expect(cursor.protocol).toBe('cursor:');
    expect(cursor.searchParams.get('name')).toBe('tables-to-meaning');
    expect(JSON.parse(atob(cursor.searchParams.get('config') ?? ''))).toEqual({ url: endpoint });
    expect(claudeCodeCommand(endpoint)).toBe(`claude mcp add --transport http tables-to-meaning ${endpoint}`);
  });

  it('has a tab per assistant, with one-click installs and the configuration for the editors', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => json({ active: false }));
    render(<AssistantPanel sessionId="s1" />);

    await userEvent.click(screen.getByRole('tab', { name: 'ChatGPT' }));
    expect(screen.getByText(/turn on developer mode/)).toBeInTheDocument();
    await userEvent.keyboard('{ArrowRight}');
    expect(screen.getByRole('tab', { name: 'Code editors', selected: true })).toHaveFocus();

    expect(screen.getByRole('link', { name: 'Install in VS Code' })).toHaveAttribute('href', vscodeInstallUrl(mcpEndpoint()));
    expect(screen.getByRole('link', { name: 'Install in Cursor' })).toHaveAttribute('href', cursorInstallUrl(mcpEndpoint()));
    expect(screen.getByText(claudeCodeCommand(mcpEndpoint()))).toBeInTheDocument();
    expect(screen.getByText(/"mcpServers"/)).toHaveTextContent(mcpEndpoint());
    await userEvent.click(screen.getByRole('tab', { name: 'Others' }));
    for (const name of ['Gemini', 'Mistral Le Chat', 'Microsoft Copilot Studio']) {
      expect(screen.getByText(name)).toBeInTheDocument();
    }
  });

  it('reads watch addresses and merges answers by id', () => {
    expect(watchIdOf('/watch/XE0-PSxKYNbOefJYd90nxg')).toBe('XE0-PSxKYNbOefJYd90nxg');
    expect(watchIdOf('/watch/../../x')).toBeNull();
    expect(watchIdOf('/')).toBeNull();
    const first = agentAnswer('a1', 'one');
    expect(mergeAnswer([first], agentAnswer('a2', 'two')).map((item) => item.id)).toEqual(['a1', 'a2']);
    expect(mergeAnswer([first], agentAnswer('a1', 'one', 3))[0]?.ontology.trace.attempts).toHaveLength(3);
  });
});
