import { afterEach, describe, expect, it, vi } from 'vitest';
import { fetchLlmPreview, generateLlmSuggestions, parseServerSentEvents, type LlmEvent } from './llm';

afterEach(() => {
  vi.unstubAllGlobals();
});

function stream(chunks: string[]): ReadableStream<Uint8Array> {
  const encoder = new TextEncoder();
  return new ReadableStream({
    start(controller) {
      chunks.forEach((chunk) => {
        controller.enqueue(encoder.encode(chunk));
      });
      controller.close();
    },
  });
}

const table = '{"type":"llm.table","table":"Genre","done":1,"total":2,"servedModel":"m","errors":0,"message":null,"run":null}';
const completed = '{"type":"llm.completed","table":null,"done":0,"total":0,"servedModel":null,"errors":0,"message":null,"run":null}';

describe('llm api', () => {
  it('parses complete events and keeps the unfinished rest', () => {
    const { events, rest } = parseServerSentEvents(`event: llm.table\ndata: ${table}\n\nevent: llm.completed\ndata: {"type"`);

    expect(events.map((event) => event.table)).toEqual(['Genre']);
    expect(rest).toBe('event: llm.completed\ndata: {"type"');
  });

  it('streams progress from a POST and never sends a key of the user', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(stream([`event: llm.table\r\ndata: ${table}\r\n\r\nevent: llm.com`, `pleted\r\ndata: ${completed}\r\n\r\n`]), { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);
    const events: LlmEvent[] = [];

    await generateLlmSuggestions('s 1', 'schemaOnly', 'claude-opus-5-5', (event) => events.push(event));

    expect(events.map((event) => event.type)).toEqual(['llm.table', 'llm.completed']);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/sessions/s%201/llm/suggestions');
    expect(new Headers(init.headers).has('X-Llm-Api-Key')).toBe(false);
    expect(init.body).toBe(JSON.stringify({ dataPolicy: 'schemaOnly', model: 'claude-opus-5-5' }));
  });

  it('reports HTTP failures', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(stream([]), { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);
    await generateLlmSuggestions('s', 'full', null, vi.fn());
    expect(fetchMock).toHaveBeenCalledOnce();

    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({ title: 'Session not found or expired.' }), { status: 404 })));
    await expect(fetchLlmPreview('s', 'full', null)).rejects.toThrow('Session not found or expired.');
  });

  it('asks for the preview of the chosen model', async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(new Response(JSON.stringify({ tables: [] }), { status: 200 })));
    vi.stubGlobal('fetch', fetchMock);

    await fetchLlmPreview('s', 'schemaOnly', 'claude-opus-5-5');
    await fetchLlmPreview('s', 'full', null);

    expect(fetchMock.mock.calls.map((call) => call[0] as string)).toEqual([
      '/api/sessions/s/llm/preview?dataPolicy=schemaOnly&model=claude-opus-5-5',
      '/api/sessions/s/llm/preview?dataPolicy=full',
    ]);
  });
});
