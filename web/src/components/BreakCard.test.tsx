import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { StepView } from '../api/guided';
import { breakView, traceOntology } from '../test/queryFixtures';
import { BreakCard } from './BreakCard';

const guided = vi.hoisted(() => ({ fetchStep: vi.fn() }));
vi.mock('../api/guided', async (importOriginal) => ({ ...(await importOriginal<object>()), ...guided }));

function stepWith(answer: StepView['items'][number]['answer']): StepView {
  return {
    step: 'defineMetrics',
    status: 'completed',
    intro: null,
    counter: { basis: 'walkthrough', matched: 0, compared: 0, skipped: 0, answered: 1, total: 1 },
    items: [{ targetId: 'revenue', kind: 'metric', status: 'decided', table: null, relationship: null, answer, firstAnswerMatched: null, reveal: null }],
  };
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('BreakCard', () => {
  it('edits a metric starting from the current definition', async () => {
    guided.fetchStep.mockResolvedValue(
      stepWith({
        role: null,
        name: null,
        relationship: null,
        metric: { label: 'Revenue', description: null, grain: 'InvoiceLine', expression: 'SUM(x)', format: 'currency', result: 3 },
      }),
    );
    const onRun = vi.fn();
    render(
      <BreakCard
        sessionId="s1"
        ontology={traceOntology}
        title="Q"
        edit={{ step: 'defineMetrics', targetId: 'revenue' }}
        result={null}
        busy={false}
        apiKey=""
        onApiKey={vi.fn()}
        onRun={onRun}
        onKeep={vi.fn()}
        onDiscard={vi.fn()}
      />,
    );

    const field = await screen.findByLabelText('Expression');
    await waitFor(() => {
      expect(field).toHaveValue('SUM(x)');
    });
    await userEvent.clear(field);
    await userEvent.type(field, 'SUM(y)');
    await userEvent.click(screen.getByRole('button', { name: 'Run with this change' }));

    expect(onRun).toHaveBeenCalledWith({
      step: 'defineMetrics',
      targetId: 'revenue',
      value: { metric: { label: 'Revenue', description: null, grain: 'InvoiceLine', expression: 'SUM(y)', format: 'currency', result: null } },
    });
  });

  it('edits a relationship name and its chain, or a concept label', async () => {
    guided.fetchStep.mockResolvedValueOnce(
      stepWith({
        role: null,
        name: null,
        relationship: { name: 'reportsTo', direction: 'forward', characteristics: ['functional'], inferChain: true, inverse: null },
        metric: null,
      }),
    );
    const onRun = vi.fn();
    const { unmount } = render(
      <BreakCard
        sessionId="s1"
        ontology={null}
        title="Q"
        edit={{ step: 'defineRelationships', targetId: 'revenue' }}
        result={null}
        busy={false}
        apiKey=""
        onApiKey={vi.fn()}
        onRun={onRun}
        onKeep={vi.fn()}
        onDiscard={vi.fn()}
      />,
    );
    await waitFor(() => {
      expect(screen.getByLabelText('Relationship name')).toHaveValue('reportsTo');
    });
    await userEvent.click(screen.getByLabelText('Also infer the indirect chain'));
    await userEvent.click(screen.getByRole('button', { name: 'Run with this change' }));
    expect(onRun).toHaveBeenLastCalledWith({
      step: 'defineRelationships',
      targetId: 'revenue',
      value: { relationship: { name: 'reportsTo', direction: 'forward', characteristics: ['functional'], inferChain: false, inverse: null } },
    });
    unmount();

    guided.fetchStep.mockResolvedValueOnce(
      stepWith({ role: null, name: { label: 'Genre', description: null, synonyms: [] }, relationship: null, metric: null }),
    );
    render(
      <BreakCard
        sessionId="s1"
        ontology={null}
        title="Q"
        edit={{ step: 'nameConcepts', targetId: 'revenue' }}
        result={null}
        busy={false}
        apiKey=""
        onApiKey={vi.fn()}
        onRun={onRun}
        onKeep={vi.fn()}
        onDiscard={vi.fn()}
      />,
    );
    await waitFor(() => {
      expect(screen.getByLabelText('Label')).toHaveValue('Genre');
    });
    await userEvent.type(screen.getByLabelText('Label'), 's');
    await userEvent.click(screen.getByRole('button', { name: 'Run with this change' }));
    expect(onRun).toHaveBeenLastCalledWith({
      step: 'nameConcepts',
      targetId: 'revenue',
      value: { name: { label: 'Genres', description: null, synonyms: [] } },
    });
  });

  it('shows the result and retries a change that needs a model', async () => {
    guided.fetchStep.mockRejectedValue(new Error('gone'));
    const onRun = vi.fn();
    render(
      <BreakCard
        sessionId="s1"
        ontology={null}
        title="Q"
        edit={null}
        result={{ ...breakView, after: null, needsModel: true }}
        busy={false}
        apiKey="sk"
        onApiKey={vi.fn()}
        onRun={onRun}
        onKeep={vi.fn()}
        onDiscard={vi.fn()}
      />,
    );

    await userEvent.click(screen.getByRole('button', { name: 'Run with this change' }));
    expect(onRun).toHaveBeenCalledWith(null);
  });
});
