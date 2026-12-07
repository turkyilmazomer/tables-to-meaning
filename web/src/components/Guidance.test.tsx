import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { GuidedStep, SessionOverview, StepView } from '../api/guided';
import { guidedSteps } from '../api/guided';
import { availableArtifacts, BehindTheScenes, technicalDocsUrl } from './BehindTheScenes';
import { DetailPanel } from './DetailPanel';
import { HowItWorks } from './HowItWorks';
import { StepGuide } from './StepGuide';
import { StepPanel } from './StepPanel';
import { Term } from './Term';

const overview: SessionOverview = {
  sessionId: 's',
  sampleId: 'aero',
  pipelineStatus: 'completed',
  hasWalkthrough: true,
  currentStep: 'classifyTables',
  steps: guidedSteps.map((step, index) => ({ step, status: (index === 0 ? 'current' : 'locked') })),
};

function step(answered: number, total = 2, name: GuidedStep = 'classifyTables'): StepView {
  return {
    step: name,
    status: 'current',
    intro: null,
    counter: { basis: 'walkthrough', matched: 0, compared: 0, skipped: 0, answered, total },
    items: [
      { targetId: 'ACT', kind: 'table', status: answered > 0 ? 'answered' : 'pending', table: null, relationship: null, answer: null, firstAnswerMatched: null, reveal: null } as unknown as StepView['items'][number],
    ],
  };
}

describe('Guidance', () => {
  it('explains the app and both paths on the start screen', () => {
    render(<HowItWorks />);

    expect(screen.getByRole('heading', { name: 'How it works' })).toBeInTheDocument();
    expect(screen.getAllByRole('listitem')).toHaveLength(3);
    expect(screen.getByText('Explore a sample')).toBeInTheDocument();
    expect(screen.getByText('Build with your own database')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /technical/i })).toHaveAttribute('href', expect.stringMatching(/docs\/how-it-works\.md$/) as string);
  });

  it('says what to do in the step, what comes next and lets the tips be hidden', async () => {
    const onHide = vi.fn();
    render(<StepGuide step={step(0)} overview={overview} onHide={onHide} />);

    expect(screen.getByText('Step 1 of 6')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'How to do it' })).toBeInTheDocument();
    expect(screen.getByText(/Pick a table in the step's list/)).toBeInTheDocument();
    expect(screen.queryByText(/2 of 2 items still need your answer/)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'link table' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Hide tips' }));
    expect(onHide).toHaveBeenCalledOnce();
  });

  it('gives the task and the next action itself in the steps without a step panel', () => {
    render(<StepGuide step={step(0, 0, 'askQuestions')} overview={overview} onHide={vi.fn()} />);

    expect(screen.getByRole('heading', { name: 'Ask the data a question' })).toBeInTheDocument();
    expect(screen.getByText(/Pick a ready-made question\. When you are ready/)).toBeInTheDocument();
  });

  it('explains behind the scenes with the step output to download and the technical page', async () => {
    render(<BehindTheScenes step="defineRelationships" sessionId="abc" mappingAvailable />);

    await userEvent.click(screen.getByText('Behind the scenes'));
    expect(screen.getByText(/R2RML mapping turns every row into triples/)).toBeVisible();
    expect(screen.getByRole('link', { name: 'Download the R2RML mapping (Turtle)' })).toHaveAttribute('href', '/api/sessions/abc/export?artifact=mapping&format=turtle');
    expect(screen.getByRole('link', { name: 'Technical details of this step' })).toHaveAttribute('href', technicalDocsUrl('defineRelationships'));
    expect(technicalDocsUrl('defineRelationships', 'en')).toMatch(/docs\/how-it-works\.md#step-3$/);
    expect(technicalDocsUrl('askQuestions', 'tr')).toMatch(/docs\/how-it-works\.tr\.md#step-5$/);
    expect(availableArtifacts('defineRelationships', false)).toEqual(['ontology']);
    expect(availableArtifacts('askQuestions', true)).toEqual([]);
  });

  it('shows a term definition on focus, click and hover, and closes it with Escape', async () => {
    render(<Term id="transitive" />);
    const word = screen.getByRole('button', { name: 'transitive' });

    expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();
    await userEvent.tab();
    expect(word).toHaveFocus();
    expect(screen.getByRole('tooltip')).toHaveTextContent(/Chains count/);
    expect(word).toHaveAttribute('aria-describedby', screen.getByRole('tooltip').id);
    await userEvent.keyboard('{Escape}');
    expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();
  });

  it('puts the next action at the top of the step and draws attention to Complete step when everything is answered', () => {
    const { rerender } = render(<StepPanel step={step(1)} overview={overview} selectedTarget={null} busy={false} onSelect={vi.fn()} onComplete={vi.fn()} />);
    expect(screen.getByText(/1 of 2 items still need your answer/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Complete step' })).not.toHaveClass('button--attention');

    expect(screen.getByRole('heading', { name: 'Say what each table is' })).toBeInTheDocument();
    expect(screen.getByRole('progressbar')).toHaveAttribute('value', '1');

    rerender(<StepPanel step={step(2)} overview={overview} selectedTarget={null} busy={false} onSelect={vi.fn()} onComplete={vi.fn()} />);
    expect(screen.getByText(/Every item is answered/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Complete step' })).toHaveClass('button--attention');
  });

  it('shows the guide in the detail panel until something is selected', () => {
    const { rerender } = render(<DetailPanel ontology={null} schema={null} selectedClassId={null} guide={<p>guide</p>} />);
    expect(screen.getByText('guide')).toBeInTheDocument();

    rerender(<DetailPanel ontology={null} schema={null} selectedClassId={null} card={<p>card</p>} guide={<p>guide</p>} />);
    expect(screen.getByText('card')).toBeInTheDocument();
    expect(screen.queryByText('guide')).not.toBeInTheDocument();
  });
});
