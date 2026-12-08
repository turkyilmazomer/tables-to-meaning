import { ApiError, problemMessage, readProblem } from './client';
import { base, send } from './guided';
import type { AnswerView } from './query';
import type { Ontology } from './types';

/** The MCP endpoint of this server, as an agent connects to it. */
export function mcpEndpoint(origin: string = globalThis.location.origin): string {
  return `${origin}/mcp`;
}

/** The name the server gets in an editor's MCP list. */
export const serverName = 'tables-to-meaning';

/**
 * A VS Code install link: VS Code's URL handler takes `vscode:mcp/install?` followed by the URL-encoded JSON of the
 * server (its name and configuration) and asks the user to confirm.
 */
export function vscodeInstallUrl(endpoint: string): string {
  return `vscode:mcp/install?${encodeURIComponent(JSON.stringify({ name: serverName, type: 'http', url: endpoint }))}`;
}

/** A Cursor install link: the server's mcp.json configuration, base64-encoded, with its name (Cursor's documented format). */
export function cursorInstallUrl(endpoint: string): string {
  return `cursor://anysphere.cursor-deeplink/mcp/install?name=${serverName}&config=${encodeURIComponent(btoa(JSON.stringify({ url: endpoint })))}`;
}

/** The Claude Code command that adds the server. */
export function claudeCodeCommand(endpoint: string): string {
  return `claude mcp add --transport http ${serverName} ${endpoint}`;
}

/** Whether the session has a connection code, and whether it lets the assistant make decisions. */
export interface AgentCodeStatus {
  active: boolean;
  canBuild: boolean;
}

/** Whether the session has a connection code. */
export function fetchAgentCode(sessionId: string, signal?: AbortSignal): Promise<AgentCodeStatus> {
  return send<AgentCodeStatus>(`${base(sessionId)}/agent/code`, { signal });
}

/**
 * Creates a connection code (replacing the previous one and closing what it opened); it is shown once and never stored
 * by the server. With canBuild the assistant may also make decisions in steps 1 to 4.
 */
export function createAgentCode(sessionId: string, canBuild = false): Promise<{ code: string }> {
  return send<{ code: string }>(`${base(sessionId)}/agent/code`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ canBuild }),
  });
}

/** Revokes the session's connection code. */
export async function revokeAgentCode(sessionId: string): Promise<void> {
  const response = await fetch(`${base(sessionId)}/agent/code`, { method: 'DELETE' });
  if (!response.ok) {
    throw new ApiError(problemMessage(await readProblem(response), response.statusText), response.status);
  }
}

/** The live answers and decisions of an agent in a session. */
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

/** The read-only example of a sample: its walkthrough ontology and a few prepared answers. */
export function fetchExample(sampleId: string, signal?: AbortSignal): Promise<WatchView> {
  return send<WatchView>(`/api/example/${encodeURIComponent(sampleId)}`, { signal });
}

/** The live answers of a watch page. */
export const watchEvents = (watchId: string) => `/api/watch/${encodeURIComponent(watchId)}/events`;

/** The watch id in a /watch/{id} address, or null. */
export function watchIdOf(pathname: string): string | null {
  const match = /^\/watch\/([\w-]{8,64})\/?$/.exec(pathname);
  return match ? (match[1] ?? null) : null;
}
