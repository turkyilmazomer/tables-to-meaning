import { ApiError, problemMessage, readProblem } from './client';
import type { Provenance, TableRole } from './types';

/** Guided flow DTOs (see TablesToMeaning.Application/Guided/GuidedViews.cs). */

export const guidedSteps = [
  'classifyTables',
  'nameConcepts',
  'defineRelationships',
  'defineMetrics',
  'askQuestions',
  'breakIt',
] as const;

export type GuidedStep = (typeof guidedSteps)[number];
export type StepStatus = 'completed' | 'current' | 'locked' | 'unavailable';
export type ItemStatus = 'pending' | 'decided' | 'skipped';
export type ItemKind = 'table' | 'foreignKey' | 'linkTable' | 'metric';
export type Characteristic = 'functional' | 'inverseFunctional' | 'transitive' | 'symmetric';
export type Direction = 'forward' | 'reverse';

export interface NameValue {
  label: string;
  description: string | null;
  synonyms: string[];
  /** Readable column labels used as attribute labels (optional). */
  columnLabels?: Record<string, string> | null;
}

export interface RelationshipValue {
  name: string;
  direction: Direction;
  characteristics: Characteristic[];
  inferChain: boolean;
  inverse: string | null;
  /** For a relationship to a small list of values: one class per value (owl:hasValue). */
  defineValueClasses?: boolean;
}

export type MetricFormat = 'number' | 'currency' | 'percent' | 'minutes';

export interface MetricValue {
  label: string;
  description: string | null;
  grain: string;
  expression: string;
  format: MetricFormat;
  /** The value on this database, computed by the server. */
  result?: number | null;
}

export interface DecisionValue {
  role: TableRole | null;
  name: NameValue | null;
  relationship: RelationshipValue | null;
  metric?: MetricValue | null;
}

export type MatchField = 'role' | 'label' | 'name' | 'direction' | 'characteristics' | 'grain' | 'value';

export interface FieldMatch {
  field: MatchField;
  matched: boolean;
  missing: string[];
  unexpected: string[];
}

export interface MatchResult {
  isMatch: boolean;
  fields: FieldMatch[];
}

export interface Suggestion {
  id: string;
  step: GuidedStep;
  targetId: string;
  proposedValue: DecisionValue;
  provenance: Provenance;
  rule: string;
}

export interface AssumptionNote {
  step: GuidedStep;
  targetId: string;
  expected: string;
  actual: string;
}

export interface WalkthroughNote {
  available: boolean;
  expected: DecisionValue | null;
  explanation: string | null;
  match: MatchResult | null;
  assumptions: AssumptionNote[];
}

export interface ItemWarning {
  kind: 'droppedAttributes';
  columns: string[];
}

export type SuggestionSource = 'rule' | 'llm';

export interface ItemReveal {
  suggestion: Suggestion;
  suggestionMatch: MatchResult;
  walkthrough: WalkthroughNote | null;
  warnings: ItemWarning[];
  llmSuggestion: Suggestion | null;
  llmMatch: MatchResult | null;
  /** Which suggestion "show suggestion" and Auto mode apply. */
  appliedSource: SuggestionSource;
}

export interface ColumnFacts {
  name: string;
  declaredType: string;
  primaryKey: boolean;
  foreignKey: boolean;
}

export interface TableFacts {
  name: string;
  rowCount: number;
  columns: ColumnFacts[];
  outgoing: string[];
  incoming: string[];
  role: TableRole;
}

export interface RelationshipFacts {
  kind: ItemKind;
  fromTable: string;
  toTable: string;
  columns: string[];
  fromLabel: string;
  toLabel: string;
  selfReference: boolean;
  targetIsEnumeration: boolean;
  inferred: boolean;
}

export interface MetricTable {
  name: string;
  label: string;
  columns: string[];
}

export interface MetricFacts {
  /** The user added this metric (not scored). */
  custom: boolean;
  /** The rule's definition to confirm or edit (Build path). */
  template: MetricValue | null;
  /** Definitions to choose from (Explore; values hidden until answered). */
  choices: MetricValue[];
  tables: MetricTable[];
}

export interface MetricCheck {
  value: number | null;
  sql: string | null;
  error: string | null;
  /** The error's code (a guard refusal) and parameters, worded from the resources. */
  code?: string | null;
  parameters?: Record<string, string> | null;
}

export type ImpactKind = 'review' | 'updated' | 'dropped' | 'added';
export type ImpactReason = 'roleChanged' | 'labelChanged' | 'metricInvalid' | 'targetRemoved' | 'newItem';

/** What a change in a completed step did to a later item. */
export interface ImpactMark {
  step: GuidedStep;
  targetId: string;
  kind: ImpactKind;
  reason: ImpactReason;
  causeStep: GuidedStep;
  causeTargetId: string;
}

export interface StepItem {
  targetId: string;
  kind: ItemKind;
  status: ItemStatus;
  table: TableFacts | null;
  relationship: RelationshipFacts | null;
  answer: DecisionValue | null;
  firstAnswerMatched: boolean | null;
  /** The current decision was made by the user's AI assistant (MCP build tools). */
  byAssistant?: boolean;
  reveal: ItemReveal | null;
  metric?: MetricFacts | null;
  /** How a change in an earlier step affected this item, until it is answered again or dismissed. */
  mark?: ImpactMark | null;
  /** After a change in a completed step: what it did to later items. */
  impact?: ImpactMark[] | null;
}

export interface StepCounter {
  basis: 'walkthrough' | 'suggestion';
  matched: number;
  compared: number;
  skipped: number;
  answered: number;
  total: number;
}

export interface StepView {
  step: GuidedStep;
  status: StepStatus;
  intro: string | null;
  counter: StepCounter;
  items: StepItem[];
}

export interface SessionOverview {
  sessionId: string;
  sampleId: string | null;
  pipelineStatus: 'pending' | 'running' | 'completed' | 'failed';
  hasWalkthrough: boolean;
  currentStep: GuidedStep | null;
  steps: { step: GuidedStep; status: StepStatus }[];
}

/** Sends a request and reads the JSON answer; a problem response becomes an ApiError with its title. */
export async function send<T>(url: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('Accept', 'application/json');
  const response = await fetch(url, { ...init, headers });
  if (!response.ok) {
    throw new ApiError(problemMessage(await readProblem(response), response.statusText), response.status);
  }
  return (await response.json()) as T;
}

/** The API path of a session. */
export const base = (sessionId: string) => `/api/sessions/${encodeURIComponent(sessionId)}`;

export function fetchOverview(sessionId: string, signal?: AbortSignal): Promise<SessionOverview> {
  return send<SessionOverview>(base(sessionId), { signal });
}

export function fetchStep(sessionId: string, step: GuidedStep, signal?: AbortSignal): Promise<StepView> {
  return send<StepView>(`${base(sessionId)}/steps/${step}`, { signal });
}

export function submitDecision(sessionId: string, step: GuidedStep, targetId: string, answer: Partial<DecisionValue>): Promise<StepItem> {
  return send<StepItem>(`${base(sessionId)}/steps/${step}/decisions`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ targetId, ...answer }),
  });
}

export function revealSuggestion(sessionId: string, step: GuidedStep, targetId: string): Promise<StepItem> {
  return send<StepItem>(`${base(sessionId)}/steps/${step}/suggestions/${encodeURIComponent(targetId)}`, { method: 'POST' });
}

export function runAutoMode(sessionId: string): Promise<SessionOverview> {
  return send<SessionOverview>(`${base(sessionId)}/auto`, { method: 'POST' });
}

export function completeStep(sessionId: string, step: GuidedStep): Promise<StepView> {
  return send<StepView>(`${base(sessionId)}/steps/${step}/complete`, { method: 'POST' });
}

export function checkMetric(sessionId: string, grain: string, expression: string): Promise<MetricCheck> {
  return send<MetricCheck>(`${base(sessionId)}/metrics/check`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ grain, expression }),
  });
}

export function addMetric(sessionId: string, metric: MetricValue): Promise<StepItem> {
  return send<StepItem>(`${base(sessionId)}/metrics`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(metric),
  });
}

export function dismissMark(sessionId: string, step: GuidedStep, targetId: string): Promise<StepItem> {
  return send<StepItem>(`${base(sessionId)}/steps/${step}/marks/${encodeURIComponent(targetId)}/dismiss`, { method: 'POST' });
}
