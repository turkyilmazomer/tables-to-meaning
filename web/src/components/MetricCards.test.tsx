import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { MetricFacts, StepItem } from '../api/guided';
import type { InstanceGraph } from '../api/knowledgeGraph';
import { formatAnswer, formatMetricValue } from '../guided/format';
import { DecisionCard, metricTitle, NewMetricCard } from './DecisionCard';
import { firstInstances, GraphPanel } from './GraphPanel';
import { toInstanceElements } from './InstanceGraphView';

const facts: MetricFacts = { custom: false, template: null, choices: [], tables: [{ name: 'Customer', label: 'Customer', columns: ['CustomerId'] }] };

function metricItem(partial: Partial<StepItem>): StepItem {
  return { targetId: 'revenue', kind: 'metric', status: 'pending', table: null, relationship: null, answer: null, firstAnswerMatched: null, reveal: null, metric: facts, ...partial };
}

describe('metric cards', () => {
  it('titles metric items by label and hides suggestions for metrics the user added', () => {
    const answer = { role: null, name: null, relationship: null, metric: { label: 'Customers', description: null, grain: 'Customer', expression: 'COUNT(*)', format: 'number' as const, result: 59 } };
    const custom = metricItem({ targetId: 'custom-1', status: 'decided', answer, metric: { ...facts, custom: true } });
    render(<DecisionCard step="defineMetrics" item={custom} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);

    expect(screen.getByRole('heading', { name: 'Customers' })).toBeInTheDocument();
    expect(screen.getByText(/certified like the others but not scored/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Show suggestion' })).not.toBeInTheDocument();
    expect(metricTitle(metricItem({}))).toBe('revenue');
  });

  it("adds a metric of the user's own", async () => {
    const onAdd = vi.fn();
    const onCancel = vi.fn();
    render(<NewMetricCard facts={facts} busy={false} error="Bad" onAdd={onAdd} onCheck={vi.fn()} onCancel={onCancel} />);

    await userEvent.type(screen.getByLabelText(/Metric label/), 'Customers');
    await userEvent.type(screen.getByLabelText(/Expression/), 'COUNT(*)');
    await userEvent.click(screen.getByRole('button', { name: 'Add metric' }));
    await userEvent.click(screen.getByRole('button', { name: 'Close' }));

    expect(onAdd).toHaveBeenCalledWith({ label: 'Customers', description: null, grain: 'Customer', expression: 'COUNT(*)', format: 'number' });
    expect(onCancel).toHaveBeenCalledOnce();
    expect(screen.getByRole('alert')).toHaveTextContent('Bad');
  });

  it('formats metric values and answers', () => {
    expect(formatMetricValue(1265793.04, 'currency')).toBe('1,265,793.04');
    expect(formatMetricValue(80.24, 'percent')).toBe('80.2%');
    expect(formatMetricValue(13.04, 'minutes')).toBe('13 min');
    expect(formatMetricValue(2240, 'number')).toBe('2,240');
    expect(formatAnswer({ role: null, name: null, relationship: null, metric: { label: 'Revenue', description: null, grain: 'X', expression: 'SUM(X.y)', format: 'currency', result: 2.5 } })).toBe('Revenue = 2.50 · SUM(X.y)');
    expect(formatAnswer({ role: null, name: null, relationship: { name: 'hasStatus', direction: 'forward', characteristics: [], inferChain: false, inverse: null, defineValueClasses: true } })).toContain('Define a class for each value');
  });
});

describe('instances view', () => {
  const graph: InstanceGraph = {
    classId: 'Employee',
    total: 200,
    nodes: [{ iri: 'e/1', key: '1', label: 'Andrew' }, { iri: 'e/2', key: '2', label: 'Nancy' }],
    edges: [
      { tripleId: 'a', source: 'e/2', target: 'e/1', propertyId: 'Employee.reportsTo', propertyLabel: 'reportsTo', inferred: false, ruleId: null },
      { tripleId: 'b', source: 'e/2', target: 'e/1', propertyId: 'Employee.reportsToChain', propertyLabel: 'reportsToChain', inferred: true, ruleId: 'prp-spo1' },
    ],
  };

  it('marks inferred edges for the dashed style', () => {
    expect(toInstanceElements(graph).map((element) => element.classes ?? 'node')).toEqual(['node', 'node', 'asserted', 'inferred']);
  });

  it('draws the first rows and only the relationships among them', () => {
    const first = firstInstances(graph, 1);

    expect(first.nodes).toHaveLength(1);
    expect(first.edges).toEqual([]);
    expect(firstInstances(graph, 5)).toBe(graph);
  });

  it('switches between concepts and instances', async () => {
    const onViewChange = vi.fn();
    const props = {
      samples: [], samplesError: null, sessionActive: true, error: null, expired: false, highlightedEdgeIds: [],
      onSelectSample: vi.fn(), onSelectClass: vi.fn(), instancesAvailable: true, onViewChange,
      ontology: { baseIri: 'x', classes: [], objectProperties: [], dataProperties: [], metrics: [], valueClasses: [] },
    };
    const { rerender } = render(<GraphPanel {...props} selectedClassId={null} view="instances" instances={null} />);

    expect(screen.getByText('Pick a concept above to see its rows as a graph.')).toBeInTheDocument();
    rerender(<GraphPanel {...props} selectedClassId="Employee" view="instances" instances={null} />);
    expect(screen.getByText('Loading…')).toBeInTheDocument();
    rerender(<GraphPanel {...props} selectedClassId="Employee" view="instances" instances={{ ...graph, nodes: [], edges: [] }} />);
    expect(screen.getByText('This concept has no rows in the knowledge graph.')).toBeInTheDocument();
    expect(screen.getByText(/dashed lines were inferred by rules/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Ontology' }));
    expect(onViewChange).toHaveBeenCalledWith('concepts');
    rerender(<GraphPanel {...props} selectedClassId="Employee" view="concepts" instances={null} />);
    expect(screen.getByText(/Switch to Data to see real rows/)).toBeInTheDocument();
  });
});
