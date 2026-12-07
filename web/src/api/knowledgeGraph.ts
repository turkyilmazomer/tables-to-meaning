import { ApiError } from './client';
import type { GuidedStep } from './guided';

/** Knowledge graph DTOs (see TablesToMeaning.Api/Contracts/KnowledgeGraphContracts.cs). */

export type KnowledgeGraphStatus = 'notStarted' | 'queued' | 'running' | 'completed' | 'failed';
export type KnowledgeGraphStage = 'mapping' | 'shapes' | 'materialization' | 'reasoning' | 'validation';
export type Severity = 'violation' | 'warning' | 'info';
export type ConstraintSource =
  | 'notNull'
  | 'declaredType'
  | 'foreignKey'
  | 'functional'
  | 'unique'
  | 'profileUsuallyFilled'
  | 'profilePattern'
  | 'profileNonNegative';

export interface KnowledgeGraphState {
  status: KnowledgeGraphStatus;
  stages: { stage: KnowledgeGraphStage; counts: Record<string, number> }[];
  ontologyTriples: number;
  assertedTriples: number;
  inferredTriples: number;
  totalTriples: number;
  limit: number;
  limitReached: boolean;
  limitStage: KnowledgeGraphStage | null;
  message: string | null;
}

export interface QualityGroup {
  constraintId: string;
  severity: Severity;
  source: ConstraintSource;
  inferredFromData: boolean;
  classId: string;
  classLabel: string;
  table: string;
  column: string | null;
  path: string;
  filledShare: number | null;
  count: number;
  rows: { key: string; value: string | null }[];
  note: string | null;
}

export interface QualityReport {
  shapes: number;
  constraints: number;
  violations: number;
  warnings: number;
  partialGraph: boolean;
  groups: QualityGroup[];
}

export interface InstanceGraph {
  classId: string;
  total: number;
  nodes: { iri: string; key: string; label: string }[];
  edges: { tripleId: string; source: string; target: string; propertyId: string; propertyLabel: string; inferred: boolean; ruleId: string | null }[];
}

export interface TripleView {
  id: string;
  subject: string;
  predicate: string;
  value: string;
  isLiteral: boolean;
}

export interface Premise {
  triple: TripleView;
  origin: 'asserted' | 'ontology' | 'inferred';
  rule: string | null;
  source: { table: string; key: string; column: string | null } | null;
  decision: { step: GuidedStep; targetId: string } | null;
}

export interface Why {
  triple: TripleView;
  rule: string;
  parameters: Record<string, string>;
  round: number;
  premises: Premise[];
  labels: Record<string, string>;
  /** The rule's readable SPARQL definition. */
  ruleDefinition: string | null;
}

export const artifactNames = ['ontology.ttl', 'mapping.ttl', 'shapes.ttl', 'quality-report.ttl'] as const;
export type ArtifactName = (typeof artifactNames)[number];

const base = (sessionId: string) => `/api/sessions/${encodeURIComponent(sessionId)}`;

async function request(url: string, accept: string, signal?: AbortSignal): Promise<Response> {
  const response = await fetch(url, { headers: { Accept: accept }, signal });
  if (!response.ok) {
    const problem = (await response.json().catch(() => ({}))) as { title?: string };
    throw new ApiError(problem.title ?? response.statusText, response.status);
  }
  return response;
}

async function get<T>(url: string, signal?: AbortSignal): Promise<T> {
  return (await (await request(url, 'application/json', signal)).json()) as T;
}

export function fetchKnowledgeGraph(sessionId: string, signal?: AbortSignal): Promise<KnowledgeGraphState> {
  return get<KnowledgeGraphState>(`${base(sessionId)}/knowledge-graph`, signal);
}

export function fetchQuality(sessionId: string, signal?: AbortSignal): Promise<QualityReport> {
  return get<QualityReport>(`${base(sessionId)}/quality`, signal);
}

export function fetchInstances(sessionId: string, classId: string, signal?: AbortSignal): Promise<InstanceGraph> {
  return get<InstanceGraph>(`${base(sessionId)}/instances/${encodeURIComponent(classId)}`, signal);
}

export function fetchWhy(sessionId: string, tripleId: string, signal?: AbortSignal): Promise<Why> {
  return get<Why>(`${base(sessionId)}/inferences/${encodeURIComponent(tripleId)}/why`, signal);
}

export async function fetchArtifact(sessionId: string, name: ArtifactName, signal?: AbortSignal): Promise<string> {
  return (await request(`${base(sessionId)}/artifacts/${name}`, 'text/turtle', signal)).text();
}
