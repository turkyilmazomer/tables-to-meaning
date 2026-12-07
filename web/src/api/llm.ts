import { ApiError } from './client';

/** AI suggestion DTOs (see TablesToMeaning.Api/Contracts/LlmContracts.cs). */

export type DataPolicy = 'full' | 'schemaOnly';

export interface LlmProvider {
  provider: string;
  model: string;
}

export interface LlmRun {
  provider: string;
  requestedModel: string;
  servedModels: string[];
  promptVersion: string;
  dataPolicy: DataPolicy;
  generatedAt: string;
  inputTokens: number;
  outputTokens: number;
}

/** A model a run can use; prices are USD per million tokens (0 when free or unknown). */
export interface LlmModel {
  model: string;
  inputPricePerMillion: number;
  outputPricePerMillion: number;
  isDefault: boolean;
}

export interface LlmStatus {
  configured: LlmProvider | null;
  run: LlmRun | null;
  aiTables: number;
  aiReferences: number;
  canGenerate: boolean;
  models: LlmModel[];
}

export interface LlmPreview {
  provider: LlmProvider | null;
  dataPolicy: DataPolicy;
  system: string;
  tables: { table: string; user: string; estimatedInputTokens: number }[];
  estimatedInputTokens: number;
  estimatedOutputTokens: number;
  estimatedCostUsd: number;
}

export interface LlmEvent {
  type: 'llm.table' | 'llm.completed' | 'llm.failed';
  table: string | null;
  done: number;
  total: number;
  servedModel: string | null;
  errors: number;
  message: string | null;
  run: LlmRun | null;
}

const base = (sessionId: string) => `/api/sessions/${encodeURIComponent(sessionId)}/llm`;

async function get<T>(url: string, signal?: AbortSignal): Promise<T> {
  const response = await fetch(url, { headers: { Accept: 'application/json' }, signal });
  if (!response.ok) {
    const problem = (await response.json().catch(() => ({}))) as { title?: string };
    throw new ApiError(problem.title ?? response.statusText, response.status);
  }
  return (await response.json()) as T;
}

export function fetchLlmStatus(sessionId: string, signal?: AbortSignal): Promise<LlmStatus> {
  return get<LlmStatus>(base(sessionId), signal);
}

export function fetchLlmPreview(sessionId: string, dataPolicy: DataPolicy, model: string | null, signal?: AbortSignal): Promise<LlmPreview> {
  const query = new URLSearchParams({ dataPolicy });
  if (model) query.set('model', model);
  return get<LlmPreview>(`${base(sessionId)}/preview?${query.toString()}`, signal);
}

/** Parses the `data:` lines of complete Server-Sent Events in a buffer; returns the events and the unparsed rest. */
export function parseServerSentEvents(buffer: string): { events: LlmEvent[]; rest: string } {
  const blocks = buffer.split('\n\n');
  const rest = blocks.pop() ?? '';
  const events = blocks
    .map((block) =>
      block
        .split('\n')
        .filter((line) => line.startsWith('data:'))
        .map((line) => line.slice('data:'.length).trimStart())
        .join('\n'),
    )
    .filter((data) => data !== '')
    .map((data) => JSON.parse(data) as LlmEvent);
  return { events, rest };
}

/**
 * Generates AI suggestions and reports progress. A key the user brings is sent in a header for this request only;
 * it is never stored in the browser.
 */
export async function generateLlmSuggestions(
  sessionId: string,
  dataPolicy: DataPolicy,
  model: string | null,
  apiKey: string | null,
  onEvent: (event: LlmEvent) => void,
): Promise<void> {
  const headers = new Headers({ Accept: 'text/event-stream', 'Content-Type': 'application/json' });
  if (apiKey) headers.set('X-Llm-Api-Key', apiKey);
  const response = await fetch(`${base(sessionId)}/suggestions`, { method: 'POST', headers, body: JSON.stringify({ dataPolicy, model }) });
  if (!response.ok || !response.body) {
    throw new ApiError(response.statusText, response.status);
  }

  const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
  let buffer = '';
  for (;;) {
    const { value, done } = await reader.read();
    if (done) break;
    const parsed = parseServerSentEvents((buffer + value).replaceAll('\r\n', '\n'));
    buffer = parsed.rest;
    parsed.events.forEach(onEvent);
  }
}
