import { base, send, type DecisionValue, type GuidedStep, type ImpactMark } from './guided';

/** Step 5 and 6 DTOs (see TablesToMeaning.Application/Querying). */

export type QueryCondition = 'ontology' | 'schemaOnly';
export type LinkKind = 'concept' | 'attribute' | 'relationship' | 'metric' | 'valueClass' | 'value';
export type QueryOutcome = 'answered' | 'notCovered' | 'failed' | 'declined';
export type TraceFreshness = 'live' | 'current' | 'recomputed' | 'stale' | 'agent';
export type ResultValue = string | number | boolean | null;

export interface ConceptLink {
  text: string;
  elementId: string;
  kind: LinkKind;
  label: string;
}

export interface PathStep {
  propertyId: string;
  fromClassId: string;
  toClassId: string;
  forward: boolean;
}

export interface QueryPath {
  fromClassId: string;
  toClassId: string;
  /** The path the query used when known (resolved), otherwise the first of the equally short ones. */
  steps: PathStep[];
  count: number;
  /** Every equally short path (at most four) when count is more than 1; absent in traces made before they were listed. */
  alternatives?: PathStep[][] | null;
  /** The query's tables showed which alternative it used. */
  resolved?: boolean;
}

export interface QueryAttempt {
  sqlTemplate: string;
  sql: string | null;
  error: string | null;
  /** A guard refusal as a code and parameters (newer traces only). */
  errorCode?: { code: string; parameters: Record<string, string> } | null;
}

export interface QueryRows {
  columns: string[];
  rows: ResultValue[][];
  truncated: boolean;
}

export interface QueryUsage {
  provider: string;
  model: string;
  servedModels: string[];
  inputTokens: number;
  outputTokens: number;
  calls: number;
  promptVersion: string;
}

export interface QueryTrace {
  question: string;
  condition: QueryCondition;
  links: ConceptLink[];
  unlinked: { text: string; essential: boolean }[];
  paths: QueryPath[];
  attempts: QueryAttempt[];
  sqlTemplate: string | null;
  sql: string | null;
  metricIds: string[];
  explanation: string | null;
  result: QueryRows | null;
  outcome: QueryOutcome;
  message: string | null;
  usage: QueryUsage | null;
}

export interface TraceView {
  trace: QueryTrace;
  freshness: TraceFreshness;
  changedElements: string[];
  verdict: { correct: boolean; reason: string | null } | null;
}

export interface AnswerView {
  id: string;
  questionId: string | null;
  question: string;
  ontology: TraceView;
  schemaOnly: TraceView | null;
  askedAt: string;
  /** 'agent' when the user's own agent asked through the MCP tools. */
  source?: string | null;
}

export interface DecisionChange {
  step: GuidedStep;
  targetId: string;
  value: Partial<DecisionValue>;
}

export interface BreakScenario {
  id: string;
  title: string;
  description: string;
  questionIds: string[];
  changes: DecisionChange[];
}

export interface QuestionItem {
  id: string;
  question: string;
  expect: 'answer' | 'refuse';
  precomputed: boolean;
  uses: string | null;
}

export interface QuestionsView {
  questions: QuestionItem[];
  scenarios: BreakScenario[];
  freeText: {
    serverModel: boolean;
    remaining: number | null;
    limit: number | null;
  };
  history: AnswerView[];
}

export interface AskRequest {
  questionId?: string;
  question?: string;
  ablation: boolean;
  regenerate?: boolean;
}

export interface BreakRequest {
  questionId?: string | null;
  askedId?: string | null;
  scenarioId?: string | null;
  changes?: DecisionChange[];
}

export interface BreakView {
  question: string;
  before: TraceView;
  after: TraceView | null;
  needsModel: boolean;
  marks: ImpactMark[];
  changedElements: string[];
  resultChanged: boolean;
}

/** Header carrying a key the user brings; sent with one request, never stored. */
export const userKeyHeader = 'X-Llm-Api-Key';

function post<T>(url: string, body: unknown, apiKey: string | null): Promise<T> {
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
  };
  if (apiKey) headers[userKeyHeader] = apiKey;
  return send<T>(url, { method: 'POST', headers, body: JSON.stringify(body) });
}

export function fetchQuestions(sessionId: string, signal?: AbortSignal): Promise<QuestionsView> {
  return send<QuestionsView>(`${base(sessionId)}/questions`, { signal });
}

export function askQuestion(sessionId: string, request: AskRequest, apiKey: string | null): Promise<AnswerView> {
  return post<AnswerView>(`${base(sessionId)}/query`, request, apiKey);
}

export function breakIt(sessionId: string, request: BreakRequest, apiKey: string | null): Promise<BreakView> {
  return post<BreakView>(`${base(sessionId)}/break`, request, apiKey);
}
