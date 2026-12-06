import type { AnswerView, BreakView, QuestionsView, QueryTrace, TraceView } from '../api/query';
import type { Ontology } from '../api/types';

export const traceOntology = {
  baseIri: 'https://example.org/',
  classes: [
    { id: 'InvoiceLine', label: 'Invoice Line', sourceTable: 'InvoiceLine', role: 'concept' },
    { id: 'Track', label: 'Track', sourceTable: 'Track', role: 'concept' },
    { id: 'Genre', label: 'Genre', sourceTable: 'Genre', role: 'concept' },
  ],
  objectProperties: [
    {
      id: 'InvoiceLine.forTrack',
      label: 'forTrack',
      sourceForeignKeyId: 'InvoiceLine.TrackId->Track.TrackId',
      source: 'foreignKey',
      domain: 'InvoiceLine',
      range: 'Track',
    },
    { id: 'Track.hasGenre', label: 'hasGenre', sourceForeignKeyId: 'Track.GenreId->Genre.GenreId', source: 'foreignKey', domain: 'Track', range: 'Genre' },
  ],
  dataProperties: [],
} as unknown as Ontology;

export function trace(overrides: Partial<QueryTrace> = {}): QueryTrace {
  return {
    question: 'Which genres brought in the most revenue?',
    condition: 'ontology',
    links: [
      { text: 'genres', elementId: 'Genre', kind: 'concept', label: 'Genre' },
      { text: 'revenue', elementId: 'metric.revenue', kind: 'metric', label: 'Revenue' },
    ],
    unlinked: [],
    paths: [
      {
        fromClassId: 'InvoiceLine',
        toClassId: 'Genre',
        count: 1,
        steps: [
          { propertyId: 'InvoiceLine.forTrack', fromClassId: 'InvoiceLine', toClassId: 'Track', forward: true },
          { propertyId: 'Track.hasGenre', fromClassId: 'Track', toClassId: 'Genre', forward: true },
        ],
      },
    ],
    attempts: [
      { sqlTemplate: 'SELECT Nope', sql: 'SELECT Nope', error: 'no such column: Nope' },
      { sqlTemplate: 'SELECT g.Name, {{metric:revenue}}', sql: 'SELECT g.Name, SUM(il.UnitPrice * il.Quantity) AS revenue FROM InvoiceLine il', error: null },
    ],
    sqlTemplate: 'SELECT g.Name, {{metric:revenue}}',
    sql: 'SELECT g.Name, SUM(il.UnitPrice * il.Quantity) AS revenue FROM InvoiceLine il',
    metricIds: ['revenue'],
    explanation: 'Sums revenue per genre.',
    result: {
      columns: ['Name', 'revenue'],
      rows: [
        ['Rock', 826.65],
        ['Latin', 382.14],
      ],
      truncated: false,
    },
    outcome: 'answered',
    message: null,
    usage: {
      provider: 'Anthropic',
      model: 'claude-sonnet-5-5',
      servedModels: ['claude-sonnet-5-5'],
      inputTokens: 1200,
      outputTokens: 300,
      calls: 3,
      promptVersion: 'm5-v1',
    },
    ...overrides,
  };
}

export function view(overrides: Partial<TraceView> = {}, traceOverrides: Partial<QueryTrace> = {}): TraceView {
  return { trace: trace(traceOverrides), freshness: 'current', changedElements: [], verdict: { correct: true, reason: null }, ...overrides };
}

export const schemaOnlyView = view(
  { verdict: { correct: false, reason: 'The values differ from the expected result.' } },
  {
    condition: 'schemaOnly',
    links: [],
    paths: [],
    attempts: [],
    sql: 'SELECT g.Name, SUM(t.UnitPrice) FROM InvoiceLine il',
    result: { columns: ['Name', 'x'], rows: [['Rock', 900]], truncated: false },
  },
);

export const answer: AnswerView = {
  id: 'q1',
  questionId: 'c2',
  question: 'Which genres brought in the most revenue?',
  ontology: view(),
  schemaOnly: schemaOnlyView,
  askedAt: '2026-12-06T10:00:00Z',
};

export const questionsView: QuestionsView = {
  questions: [
    { id: 'c2', question: 'Which genres brought in the most revenue?', expect: 'answer', precomputed: true, uses: 'Revenue' },
    { id: 'c-x1', question: 'Which customers left a review?', expect: 'refuse', precomputed: false, uses: null },
  ],
  scenarios: [
    {
      id: 'aov-per-line',
      title: 'Average invoice value per line',
      description: 'Averages lines.',
      questionIds: ['c2'],
      changes: [
        {
          step: 'defineMetrics',
          targetId: 'revenue',
          value: { metric: { label: 'Revenue', description: null, grain: 'InvoiceLine', expression: 'SUM(InvoiceLine.Quantity)', format: 'currency' } },
        },
      ],
    },
  ],
  freeText: { serverModel: false, remaining: null, limit: null },
  history: [answer],
};

export const breakView: BreakView = {
  question: answer.question,
  before: view(),
  after: view(
    { freshness: 'recomputed', changedElements: ['metric.revenue'], verdict: { correct: false, reason: 'The values differ from the expected result.' } },
    { sql: 'SELECT g.Name, SUM(il.Quantity) AS revenue FROM InvoiceLine il' },
  ),
  needsModel: false,
  marks: [{ step: 'defineMetrics', targetId: 'units', kind: 'review', reason: 'metricInvalid', causeStep: 'classifyTables', causeTargetId: 'InvoiceLine' }],
  changedElements: ['metric.revenue'],
  resultChanged: true,
};
