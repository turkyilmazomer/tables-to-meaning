import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { answer, breakView, questionsView, trace, traceOntology, view } from '../test/queryFixtures';
import { AnswerCard } from './AnswerCard';
import { BreakItPanel } from './BreakItPanel';
import { BreakResult } from './BreakCard';
import { ImpactList } from './ImpactList';
import { QueryBar } from './QueryBar';
import { QueryPanel } from './QueryPanel';
import { Outcome, TraceStages } from './QueryTraceView';

describe('QueryPanel', () => {
  it('asks ready-made questions without a key and free text only with one', async () => {
    const onAsk = vi.fn();
    const onApiKey = vi.fn();
    const onContinue = vi.fn();
    const { rerender } = render(
      <QueryPanel
        questions={questionsView}
        selectedAnswerId="q1"
        busy={false}
        error="Boom"
        apiKey=""
        canContinue
        onApiKey={onApiKey}
        onAsk={onAsk}
        onShowAnswer={vi.fn()}
        onContinue={onContinue}
      />,
    );

    expect(screen.getByText('no key needed')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Boom');
    await userEvent.click(screen.getAllByRole('button', { name: /Which genres brought in the most revenue\?/ })[0] ?? document.body);
    expect(onAsk).toHaveBeenCalledWith({ questionId: 'c2', ablation: true });
    await userEvent.type(screen.getByLabelText('Ask a question'), 'How many tracks?');
    expect(screen.getByRole('button', { name: 'Ask' })).toBeDisabled();
    await userEvent.type(screen.getByLabelText(/Your Claude API key/), 'k');
    expect(onApiKey).toHaveBeenCalledWith('k');

    rerender(
      <QueryPanel
        questions={questionsView}
        selectedAnswerId={null}
        busy={false}
        error={null}
        apiKey="sk"
        canContinue
        onApiKey={onApiKey}
        onAsk={onAsk}
        onShowAnswer={vi.fn()}
        onContinue={onContinue}
      />,
    );
    await userEvent.click(screen.getByLabelText('Also answer without the ontology (schema only)'));
    await userEvent.click(screen.getByRole('button', { name: 'Ask' }));
    expect(onAsk).toHaveBeenLastCalledWith({ question: 'How many tracks?', ablation: false });
    await userEvent.click(screen.getByRole('button', { name: 'Continue to Break it' }));
    expect(onContinue).toHaveBeenCalledOnce();
  });

  it('shows the free quota of the server model', () => {
    render(
      <QueryPanel
        questions={{ ...questionsView, freeText: { serverModel: true, remaining: 2, limit: 3 }, history: [] }}
        selectedAnswerId={null}
        busy={false}
        error={null}
        apiKey=""
        canContinue={false}
        onApiKey={vi.fn()}
        onAsk={vi.fn()}
        onShowAnswer={vi.fn()}
        onContinue={vi.fn()}
      />,
    );

    expect(screen.getByText('Free questions left today: 2 of 3.')).toBeInTheDocument();
    expect(screen.queryByLabelText(/Your Claude API key/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Continue to Break it' })).not.toBeInTheDocument();
  });
});

describe('AnswerCard', () => {
  it('shows the trace stage by stage and compares with the schema-only answer', async () => {
    const onReplay = vi.fn();
    const onClose = vi.fn();
    const { rerender } = render(
      <AnswerCard answer={answer} ontology={traceOntology} busy={false} stage={1} onReplay={onReplay} onAskAgain={vi.fn()} onClose={onClose} />,
    );

    expect(screen.getByText('genres', { selector: 'mark' })).toBeInTheDocument();
    expect(screen.queryByText('2. Path in the graph')).not.toBeInTheDocument();

    rerender(<AnswerCard answer={answer} ontology={traceOntology} busy={false} stage={4} onReplay={onReplay} onAskAgain={vi.fn()} onClose={onClose} />);
    expect(screen.getByText('Invoice Line → forTrack → Track → hasGenre → Genre')).toBeInTheDocument();
    expect(screen.getByText('Certified metrics used: revenue')).toBeInTheDocument();
    expect(screen.getByText('Attempts (2)')).toBeInTheDocument();
    expect(screen.getAllByText('✓ Matches the gold answer').length).toBeGreaterThan(0);
    const comparison = screen.getByRole('region', { name: 'What the queries do differently' });
    expect(within(comparison).getByText('✗ Differs from the gold answer')).toBeInTheDocument();
    expect(
      within(comparison)
        .getAllByText('Quantity')
        .some((token) => token.className === 'sql-block__changed'),
    ).toBe(true);
    expect(within(comparison).getByText('Prepared in advance from the CREATE TABLE statements; the query ran again on this database.')).toBeInTheDocument();
    expect(comparison.querySelector('pre')?.textContent).toContain('SUM(il.UnitPrice * il.Quantity)');
    await userEvent.click(screen.getByRole('button', { name: 'Replay' }));
    await userEvent.click(screen.getByRole('button', { name: 'Close' }));
    expect(onReplay).toHaveBeenCalledOnce();
    expect(onClose).toHaveBeenCalledOnce();
  });

  it('offers to ask again when the prepared answer is stale', async () => {
    const onAskAgain = vi.fn();
    const stale = { ...answer, schemaOnly: null, ontology: view({ freshness: 'stale', changedElements: ['Genre'] }) };
    render(<AnswerCard answer={stale} ontology={traceOntology} busy={false} stage={4} onReplay={vi.fn()} onAskAgain={onAskAgain} onClose={vi.fn()} />);

    expect(screen.getByText("Prepared with the walkthrough's ontology, which differs from yours in: Genre.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Ask again with my ontology' }));
    expect(onAskAgain).toHaveBeenCalledOnce();
  });

  it('explains answers without rows', () => {
    const { rerender } = render(<Outcome trace={trace({ outcome: 'notCovered', unlinked: [{ text: 'review', essential: true }], sql: null, result: null })} />);
    expect(screen.getByText('The ontology has no concept for: review. No query was written.')).toBeInTheDocument();
    rerender(<Outcome trace={trace({ outcome: 'notCovered', unlinked: [] })} />);
    expect(screen.getByText('Nothing in the question matches the ontology. No query was written.')).toBeInTheDocument();
    rerender(<Outcome trace={trace({ outcome: 'failed', message: 'bad column' })} />);
    expect(screen.getByText('No query worked: bad column')).toBeInTheDocument();
    rerender(<Outcome trace={trace({ outcome: 'declined' })} />);
    expect(screen.getByText('The model declined to answer.')).toBeInTheDocument();
  });

  it('shows ambiguous and unconnected paths and live answers', () => {
    const paths = [
      {
        fromClassId: 'Track',
        toClassId: 'Genre',
        count: 2,
        steps: [{ propertyId: 'Track.hasGenre', fromClassId: 'Track', toClassId: 'Genre', forward: true }],
      },
      { fromClassId: 'Track', toClassId: 'Employee', count: 0, steps: [] },
    ];
    render(
      <TraceStages
        view={view({ freshness: 'live', verdict: null }, { paths, result: { columns: ['n'], rows: [[1]], truncated: true } })}
        ontology={traceOntology}
        stage={4}
      />,
    );

    expect(screen.getByText('Answered now by claude-sonnet-5-5.')).toBeInTheDocument();
    expect(screen.getByText('(2 equally short paths)')).toBeInTheDocument();
    expect(screen.getByText('Track · Employee: not connected')).toBeInTheDocument();
    expect(screen.getByText(/Only the first 1 rows are shown/)).toBeInTheDocument();
  });

  it('shows the path the query used, or every alternative when its tables do not tell', () => {
    const hasGenre = { propertyId: 'Track.hasGenre', fromClassId: 'Track', toClassId: 'Genre', forward: true };
    const alsoGenre = { propertyId: 'Track.alsoGenre', fromClassId: 'Track', toClassId: 'Genre', forward: true };
    const ambiguous = { fromClassId: 'Track', toClassId: 'Genre', count: 2, steps: [alsoGenre], alternatives: [[hasGenre], [alsoGenre]] };
    const { rerender } = render(
      <TraceStages view={view({ freshness: 'live', verdict: null }, { paths: [{ ...ambiguous, resolved: true }] })} ontology={traceOntology} stage={4} />,
    );

    expect(screen.getByText('(2 equally short paths; the query used this one)')).toBeInTheDocument();
    expect(screen.getByText(/Track\.alsoGenre/)).toBeInTheDocument();
    rerender(<TraceStages view={view({ freshness: 'live', verdict: null }, { paths: [{ ...ambiguous, resolved: false }] })} ontology={traceOntology} stage={4} />);
    expect(screen.getByText('2 equally short paths; the query does not show which one it used:')).toBeInTheDocument();
    expect(screen.getAllByRole('listitem').filter((item) => item.closest('.trace__alternatives'))).toHaveLength(2);
  });
});

describe('Break it', () => {
  it('lists prepared changes and the elements an asked question depends on', async () => {
    const onRun = vi.fn();
    const onSelectAsked = vi.fn();
    const { rerender } = render(
      <BreakItPanel
        questions={questionsView}
        ontology={traceOntology}
        selectedAskedId={null}
        busy={false}
        error={null}
        onSelectAsked={onSelectAsked}
        onRun={onRun}
      />,
    );

    await userEvent.click(screen.getByRole('button', { name: /Average invoice value per line/ }));
    expect(onRun).toHaveBeenCalledWith({ kind: 'scenario', questionId: 'c2', scenarioId: 'aov-per-line' });
    await userEvent.selectOptions(screen.getByRole('combobox'), 'q1');
    expect(onSelectAsked).toHaveBeenCalledWith('q1');

    rerender(
      <BreakItPanel
        questions={questionsView}
        ontology={traceOntology}
        selectedAskedId="q1"
        busy={false}
        error="Nope"
        onSelectAsked={onSelectAsked}
        onRun={onRun}
      />,
    );
    expect(screen.getByRole('alert')).toHaveTextContent('Nope');
    await userEvent.click(screen.getByRole('button', { name: /hasGenre/ }));
    expect(onRun).toHaveBeenLastCalledWith({ kind: 'edit', askedId: 'q1', elementId: 'Track.hasGenre' });
    expect(screen.getByRole('button', { name: /Revenue/ })).toBeInTheDocument();
  });

  it('shows before and after, the marks, and keeps or discards the change', async () => {
    const onKeep = vi.fn();
    const onDiscard = vi.fn();
    render(<BreakResult result={breakView} busy={false} apiKey="" onApiKey={vi.fn()} onRetry={vi.fn()} onKeep={onKeep} onDiscard={onDiscard} />);

    expect(screen.getByText('The result changed.')).toBeInTheDocument();
    expect(screen.getByText('Before')).toBeInTheDocument();
    expect(screen.getByText('Affected parts of the ontology: metric.revenue')).toBeInTheDocument();
    expect(screen.getByText(/review: the metric no longer computes/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Keep this change' }));
    await userEvent.click(screen.getByRole('button', { name: 'Discard' }));
    expect(onKeep).toHaveBeenCalledOnce();
    expect(onDiscard).toHaveBeenCalledOnce();
  });

  it('asks for a key when the change needs a new query', async () => {
    const onRetry = vi.fn();
    render(
      <BreakResult
        result={{ ...breakView, after: null, needsModel: true, marks: [] }}
        busy={false}
        apiKey="sk"
        onApiKey={vi.fn()}
        onRetry={onRetry}
        onKeep={vi.fn()}
        onDiscard={vi.fn()}
      />,
    );

    expect(screen.getByText(/This change needs a new query/)).toBeInTheDocument();
    expect(screen.getByText('No later decision was affected.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Run with this change' }));
    expect(onRetry).toHaveBeenCalledOnce();
  });

  it('words every kind of mark', () => {
    render(
      <ImpactList
        marks={[
          { step: 'nameConcepts', targetId: 'Genre', kind: 'review', reason: 'roleChanged', causeStep: 'classifyTables', causeTargetId: 'Genre' },
          {
            step: 'defineRelationships',
            targetId: 'Track.GenreId',
            kind: 'updated',
            reason: 'labelChanged',
            causeStep: 'nameConcepts',
            causeTargetId: 'Genre',
          },
          { step: 'nameConcepts', targetId: 'OrderLine', kind: 'dropped', reason: 'targetRemoved', causeStep: 'classifyTables', causeTargetId: 'OrderLine' },
          { step: 'defineRelationships', targetId: 'OrderLine', kind: 'added', reason: 'newItem', causeStep: 'classifyTables', causeTargetId: 'OrderLine' },
        ]}
      />,
    );

    expect(screen.getByText(/review: Genre was classified differently/)).toBeInTheDocument();
    expect(screen.getByText(/updated: Genre was renamed/)).toBeInTheDocument();
    expect(screen.getByText(/removed: the item no longer exists/)).toBeInTheDocument();
    expect(screen.getByText(/new: a new item needs an answer/)).toBeInTheDocument();
  });
});

describe('QueryBar', () => {
  it('asks free text when enabled and clears the field', async () => {
    const onAsk = vi.fn();
    const { rerender } = render(<QueryBar enabled={false} busy={false} onAsk={onAsk} />);
    expect(screen.getByRole('textbox')).toBeDisabled();

    rerender(<QueryBar enabled busy={false} onAsk={onAsk} />);
    await userEvent.type(screen.getByRole('textbox'), 'How many tracks?{Enter}');

    expect(onAsk).toHaveBeenCalledWith('How many tracks?');
    expect(screen.getByRole('textbox')).toHaveValue('');
  });
});
