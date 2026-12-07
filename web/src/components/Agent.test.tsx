import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { mcpEndpoint, watchIdOf } from '../api/agent';
import type { AnswerView } from '../api/query';
import { answer, traceOntology } from '../test/queryFixtures';
import { agentGuideUrl, ClaudeConnectPanel } from './ClaudeConnectPanel';
import { mergeAnswer, WatchView } from './WatchView';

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

describe('Ask with your own agent', () => {
  afterEach(() => {
    FakeEventSource.last = null;
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('creates a connection code shown once with a warning, and revokes it', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((_input, init) => {
      const method = init?.method ?? 'GET';
      if (method === 'POST') return json({ code: 'abcDEF123_secret-code0' });
      if (method === 'DELETE') return Promise.resolve(new Response(null, { status: 204 }));
      return json({ active: false });
    });
    render(<ClaudeConnectPanel sessionId="s1" />);

    expect(screen.getByText(mcpEndpoint())).toBeInTheDocument();
    expect(screen.getByText(/needs no code/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Create a connection code' }));
    expect(await screen.findByText('abcDEF123_secret-code0')).toBeInTheDocument();
    expect(screen.getByText(/Paste it only into your own agent/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Revoke the code' }));

    await waitFor(() => {
      expect(screen.queryByText('abcDEF123_secret-code0')).not.toBeInTheDocument();
    });
    expect(fetchMock).toHaveBeenCalledWith('/api/sessions/s1/agent/code', { method: 'DELETE' });
    expect(screen.getByRole('link', { name: /Setup for claude.ai/ })).toHaveAttribute('href', agentGuideUrl('en'));
    expect(agentGuideUrl('tr')).toMatch(/README\.tr\.md#claudeunla-sor$/);
  });

  it('says when a code is already active and shows the server error when creating fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation((_input, init) =>
      init?.method === 'POST' ? json({ title: 'Too many requests.', code: 'limit.rate' }, 429) : json({ active: true }),
    );
    render(<ClaudeConnectPanel sessionId="s1" />);

    expect(await screen.findByText(/A connection code is active/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Create a new code' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(/Too many requests/);
  });

  it('shows an agent query live on the watch page and merges a repair into the same question', async () => {
    vi.stubGlobal('EventSource', FakeEventSource);
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => json({ title: 'Chinook', description: 'Music', ontology: traceOntology, answers: [] }));
    render(<WatchView watchId="watch-12345" />);

    expect(await screen.findByText(/Waiting for your agent's first query/)).toBeInTheDocument();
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

    expect(await screen.findByText('2 attempt(s)')).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: /Which genre sells most\?/ })).toHaveLength(1);
    expect(screen.getByText(/Written by your own agent through the MCP tools/)).toBeInTheDocument();
  });

  it('says when a watch page has expired', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => json({ title: 'gone', code: 'agent.contextExpired' }, 404));
    render(<WatchView watchId="watch-12345" />);

    expect(await screen.findByRole('alert')).toHaveTextContent(/expired or does not exist/);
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
