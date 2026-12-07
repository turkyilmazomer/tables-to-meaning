import type { Ontology, Sample, Schema } from './types';

/** An API error with the server's problem title when available. */
export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

async function request<T>(url: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('Accept', 'application/json');
  const response = await fetch(url, { ...init, headers });
  if (!response.ok) {
    let title = response.statusText;
    try {
      const problem = (await response.json()) as { title?: string };
      title = problem.title ?? title;
    } catch {
      // Body was not JSON; keep the status text.
    }
    throw new ApiError(title, response.status);
  }
  return (await response.json()) as T;
}

export function fetchSamples(signal?: AbortSignal): Promise<Sample[]> {
  return request<Sample[]>('/api/samples', { signal });
}

export async function createSession(sampleId: string, signal?: AbortSignal): Promise<string> {
  const body = await request<{ sessionId: string }>('/api/sessions', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ sampleId }),
    signal,
  });
  return body.sessionId;
}

/** What the server says about an uploaded database: its session and whether the knowledge graph will be cut off. */
export interface UploadedSession {
  sessionId: string;
  estimatedTriples: number;
  tripleLimit: number;
  willTruncate: boolean;
}

/** Uploads a SQLite database (Build path); the server checks it before the session starts. */
export function uploadDatabase(file: File, signal?: AbortSignal): Promise<UploadedSession> {
  const form = new FormData();
  form.append('file', file);
  return request<UploadedSession>('/api/sessions/upload', { method: 'POST', body: form, signal });
}

export function fetchSchema(sessionId: string, signal?: AbortSignal): Promise<Schema> {
  return request<Schema>(`/api/sessions/${encodeURIComponent(sessionId)}/schema`, { signal });
}

export function fetchOntology(sessionId: string, signal?: AbortSignal): Promise<Ontology> {
  return request<Ontology>(`/api/sessions/${encodeURIComponent(sessionId)}/ontology`, { signal });
}
