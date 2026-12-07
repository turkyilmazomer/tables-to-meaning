import { ApiError, problemMessage, readProblem } from './client';
import { base, send } from './guided';
import type { AnswerView } from './query';
import type { Ontology } from './types';

/** The MCP endpoint of this server, as an agent connects to it. */
export function mcpEndpoint(origin: string = globalThis.location.origin): string {
  return `${origin}/mcp`;
}

/** Whether the session has a connection code. */
export function fetchAgentCode(sessionId: string, signal?: AbortSignal): Promise<{ active: boolean }> {
  return send<{ active: boolean }>(`${base(sessionId)}/agent/code`, { signal });
}

/** Creates a connection code (replacing the previous one); it is shown once and never stored by the server. */
export function createAgentCode(sessionId: string): Promise<{ code: string }> {
  return send<{ code: string }>(`${base(sessionId)}/agent/code`, { method: 'POST' });
}

/** Revokes the session's connection code. */
export async function revokeAgentCode(sessionId: string): Promise<void> {
  const response = await fetch(`${base(sessionId)}/agent/code`, { method: 'DELETE' });
  if (!response.ok) {
    throw new ApiError(problemMessage(await readProblem(response), response.statusText), response.status);
  }
}

/** The live answers of an agent in a session. */
export const sessionAgentEvents = (sessionId: string) => `${base(sessionId)}/agent/events`;

/** What the read-only watch page of a sample context shows. */
export interface WatchView {
  title: string;
  description: string;
  ontology: Ontology;
  answers: AnswerView[];
}

export function fetchWatch(watchId: string, signal?: AbortSignal): Promise<WatchView> {
  return send<WatchView>(`/api/watch/${encodeURIComponent(watchId)}`, { signal });
}

/** The live answers of a watch page. */
export const watchEvents = (watchId: string) => `/api/watch/${encodeURIComponent(watchId)}/events`;

/** The watch id in a /watch/{id} address, or null. */
export function watchIdOf(pathname: string): string | null {
  const match = /^\/watch\/([\w-]{8,64})\/?$/.exec(pathname);
  return match ? (match[1] ?? null) : null;
}
