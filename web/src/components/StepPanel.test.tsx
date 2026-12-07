import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { SessionOverview, StepItem, StepView } from '../api/guided';
import { StepBar } from './StepBar';
import { StepPanel } from './StepPanel';

function item(targetId: string, partial: Partial<StepItem>): StepItem {
  return { targetId, kind: 'table', status: 'pending', table: null, relationship: null, answer: null, firstAnswerMatched: null, reveal: null, ...partial };
}

const view: StepView = {
  step: 'classifyTables',
  status: 'current',
  intro: 'Decide what each table is.',
  counter: { basis: 'walkthrough', matched: 1, compared: 2, skipped: 1, answered: 3, total: 4 },
  items: [
    item('Album', { status: 'decided', firstAnswerMatched: true }),
    item('Genre', { status: 'decided', firstAnswerMatched: false }),
    item('MediaType', { status: 'skipped' }),
    item('Track', {}),
  ],
};

describe('StepPanel', () => {
  it('shows the intro, the walkthrough score and item states', async () => {
    const onSelect = vi.fn();
    render(<StepPanel step={view} selectedTarget={null} busy={false} onSelect={onSelect} onComplete={vi.fn()} />);

    expect(screen.getByText('Decide what each table is.')).toBeInTheDocument();
    expect(screen.getByText(/1\/2 matched the walkthrough/)).toHaveTextContent('1 skipped');
    expect(screen.getByText('(matched)', { exact: false })).toBeInTheDocument();
    expect(screen.getByText('(differs)', { exact: false })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Complete step' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Complete step' })).toHaveAccessibleDescription('1 item(s) still need an answer.');
    expect(screen.getByText('Step 1 of 6 · Classify tables')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: /Track/ }));
    expect(onSelect).toHaveBeenCalledWith('Track');
  });

  it('enables completion when every item is answered and counts against our suggestion without a walkthrough', async () => {
    const onComplete = vi.fn();
    const done: StepView = { ...view, counter: { basis: 'suggestion', matched: 3, compared: 3, skipped: 1, answered: 4, total: 4 } };
    render(<StepPanel step={done} selectedTarget={null} busy={false} onSelect={vi.fn()} onComplete={onComplete} />);

    expect(screen.getByText(/3\/3 matched our suggestion/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Complete step' }));
    expect(onComplete).toHaveBeenCalledOnce();
  });
});

describe('StepBar', () => {
  it('lets users open completed and current steps only', async () => {
    const onSelect = vi.fn();
    const overview: SessionOverview = {
      sessionId: 's', sampleId: 'chinook', pipelineStatus: 'completed', hasWalkthrough: true, currentStep: 'nameConcepts',
      steps: [
        { step: 'classifyTables', status: 'completed' },
        { step: 'nameConcepts', status: 'current' },
        { step: 'defineRelationships', status: 'locked' },
        { step: 'defineMetrics', status: 'unavailable' },
        { step: 'askQuestions', status: 'unavailable' },
        { step: 'breakIt', status: 'unavailable' },
      ],
    };
    render(<StepBar overview={overview} viewedStep="nameConcepts" onSelect={onSelect} />);

    expect(screen.getByRole('button', { name: /Define relationships/ })).toBeDisabled();
    expect(screen.getByRole('button', { name: /Name concepts/ })).toHaveAttribute('aria-current', 'step');
    await userEvent.click(screen.getByRole('button', { name: /Classify tables/ }));
    expect(onSelect).toHaveBeenCalledWith('classifyTables');
  });

  it('offers to add a metric in step 4 and explains when no metric could be suggested', async () => {
    const onAddMetric = vi.fn();
    const metrics: StepView = { ...view, step: 'defineMetrics', intro: null, counter: { ...view.counter, answered: 0, total: 0 }, items: [] };
    render(<StepPanel step={metrics} selectedTarget={null} busy={false} onSelect={vi.fn()} onComplete={vi.fn()} onAddMetric={onAddMetric} />);

    expect(screen.getByText(/No metric could be suggested/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Add metric' }));
    expect(onAddMetric).toHaveBeenCalledOnce();
  });

  it('captions metric items with their label', () => {
    const metrics: StepView = {
      ...view,
      step: 'defineMetrics',
      items: [
        item('revenue', { kind: 'metric', metric: { custom: false, template: { label: 'Revenue', description: null, grain: 'InvoiceLine', expression: 'SUM(x)', format: 'currency' }, choices: [], tables: [] } }),
        item('custom-1', { kind: 'metric', status: 'decided', metric: { custom: true, template: null, choices: [], tables: [] } }),
      ],
    };
    render(<StepPanel step={metrics} selectedTarget={null} busy={false} onSelect={vi.fn()} onComplete={vi.fn()} />);

    expect(screen.getByText('Revenue')).toBeInTheDocument();
    expect(screen.getByText('Your metric')).toBeInTheDocument();
  });
});
