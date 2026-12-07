import { errorText } from '../i18n';
import type { Ontology, Sample, Schema } from './types';

/** A problem response: the server's English title, and the error code with its parameters when it has one. */
export interface Problem {
  title?: string;
  code?: string;
  parameters?: Record<string, string>;
}

/** The text to show for a problem response: its code worded in the UI's language, else the title, else the fallback. */
export function problemMessage(problem: Problem, fallback: string): string {
  return errorText(problem.code, problem.parameters, problem.title ?? fallback);
}

/** Reads a failed response's problem body (or nothing, when it is not JSON). */
export async function readProblem(response: Response): Promise<Problem> {
  try {
    return (await response.json()) as Problem;
  } catch {
    return {};
  }
}

/** An API error with the server's problem text (in the UI's language when it has a code). */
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
    throw new ApiError(problemMessage(await readProblem(response), response.statusText), response.status);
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
