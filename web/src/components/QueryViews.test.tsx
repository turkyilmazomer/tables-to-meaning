import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { setLocale } from '../i18n';
import { answer, breakView, questionsView, trace, traceOntology, view } from '../test/queryFixtures';
import { AnswerCard } from './AnswerCard';
import { BreakItPanel } from './BreakItPanel';
import { BreakResult } from './BreakCard';
import { ImpactList } from './ImpactList';
import { QueryBar } from './QueryBar';
import { QueryPanel } from './QueryPanel';
import { contribution, Outcome, TraceStages } from './QueryTraceView';

afterEach(() => {
  setLocale('en');
});

describe('QueryPanel', () => {
  it('asks ready-made questions without a key, points to the bar for your own and continues', async () => {
    const onAsk = vi.fn();
    const onContinue = vi.fn();
    render(
      <QueryPanel
        questions={questionsView}
        selectedAnswerId="q1"
        busy={false}
        error="Boom"
        canContinue
        onAsk={onAsk}
        onShowAnswer={vi.fn()}
        onContinue={onContinue}
      />,
    );

    expect(screen.getByRole('heading', { name: 'Ready-made questions · no key needed' })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Boom');
    expect(screen.getByText(/Type your own question in the bar under the graph/)).toBeInTheDocument();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    await userEvent.click(screen.getAllByRole('button', { name: /Which genres brought in the most revenue\?/ })[0] ?? document.body);
    expect(onAsk).toHaveBeenCalledWith({ questionId: 'c2', ablation: true });
    await userEvent.click(screen.getByRole('button', { name: 'Continue to Break it' }));
    expect(onContinue).toHaveBeenCalledOnce();
  });

  it('shows the question bar in place on narrow screens', () => {
    render(
      <QueryPanel
        questions={{ ...questionsView, history: [] }}
        selectedAnswerId={null}
        busy={false}
        error={null}
        canContinue={false}
        onAsk={vi.fn()}
        onShowAnswer={vi.fn()}
        onContinue={vi.fn()}
        composer={<p>bar here</p>}
      />,
    );

    expect(screen.getByText('bar here')).toBeInTheDocument();
    expect(screen.queryByText(/Type your own question in the bar/)).not.toBeInTheDocument();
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

  it('shows a ready-made question in Turkish and keeps the English text the model received behind a disclosure', () => {
    setLocale('tr');
    const question = 'What was the total revenue in 2013?';
    const links = [{ text: 'revenue', elementId: 'metric.revenue', kind: 'metric' as const, label: 'Revenue' }];
    const { container } = render(<TraceStages view={view({ freshness: 'live', verdict: null }, { question, links })} ontology={traceOntology} stage={1} />);

    expect(screen.getByText("2013'teki toplam gelir neydi?")).toHaveAttribute('lang', 'tr');
    const original = container.querySelector('details.trace__original');
    expect(original).not.toBeNull();
    expect(original).toHaveTextContent('Hazır cevap İngilizce soruyla hazırlandı');
    expect(original?.querySelector('mark')).toHaveTextContent('revenue');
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

  it('shows the change, before and after and the marks, and keeps the change only after a confirmation', async () => {
    const onKeep = vi.fn();
    const onDiscard = vi.fn();
    const change = { step: 'defineMetrics' as const, targetId: 'revenue', value: { metric: { label: 'Revenue', description: null, grain: 'Invoice', expression: 'SUM(Invoice.Total)', format: 'currency' as const } } };
    render(<BreakResult result={breakView} busy={false} apiKey="" onApiKey={vi.fn()} onRetry={vi.fn()} onKeep={onKeep} onDiscard={onDiscard} changes={[change]} />);

    expect(screen.getByRole('heading', { name: 'The change' })).toBeInTheDocument();
    expect(screen.getByText('Revenue · SUM(Invoice.Total)')).toBeInTheDocument();
    expect(screen.getByText('The result changed.')).toHaveAttribute('role', 'status');
    expect(screen.getAllByText('Before').length).toBeGreaterThan(0);
    expect(screen.getByText('Affected parts of the ontology: metric.revenue')).toBeInTheDocument();
    expect(screen.getByText(/review: the metric no longer computes/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Keep this change…' }));
    expect(onKeep).not.toHaveBeenCalled();
    expect(screen.getByRole('alertdialog')).toHaveTextContent(/It replaces your decision/);
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    await userEvent.click(screen.getByRole('button', { name: 'Keep this change…' }));
    await userEvent.click(screen.getByRole('button', { name: 'Yes, replace my decision' }));
    expect(onKeep).toHaveBeenCalledOnce();
  });

  it('discards the change at once', async () => {
    const onDiscard = vi.fn();
    render(<BreakResult result={breakView} busy={false} apiKey="" onApiKey={vi.fn()} onRetry={vi.fn()} onKeep={vi.fn()} onDiscard={onDiscard} />);

    await userEvent.click(screen.getByRole('button', { name: 'Discard' }));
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
  it('asks free text with or without the schema-only answer, once a key is there', async () => {
    const onAsk = vi.fn();
    const onApiKey = vi.fn();
    const props = { busy: false, serverModel: false, onApiKey, onAsk };
    const { rerender } = render(<QueryBar {...props} enabled={false} apiKey="" />);
    expect(screen.getByRole('textbox')).toBeDisabled();

    rerender(<QueryBar {...props} enabled apiKey="" />);
    await userEvent.type(screen.getByRole('textbox', { name: 'Ask a question' }), 'How many tracks?{Enter}');
    expect(onAsk).not.toHaveBeenCalled();
    await userEvent.type(screen.getByLabelText(/Your Claude API key/), 'k');
    expect(onApiKey).toHaveBeenCalledWith('k');

    rerender(<QueryBar {...props} enabled apiKey="sk" />);
    expect(screen.getByRole('button', { name: 'API key added' })).toBeInTheDocument();
    await userEvent.click(screen.getByLabelText('Also answer without the ontology (schema only)'));
    await userEvent.click(screen.getByRole('button', { name: 'Ask' }));
    expect(onAsk).toHaveBeenCalledWith('How many tracks?', false);
    expect(screen.getByRole('textbox', { name: 'Ask a question' })).toHaveValue('');
  });

  it('needs no key with the server model and shows the free quota', () => {
    render(<QueryBar enabled busy={false} serverModel remaining={{ remaining: 2, limit: 3 }} apiKey="" onApiKey={vi.fn()} onAsk={vi.fn()} />);

    expect(screen.getByText('Free questions left today: 2 of 3.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /API key/ })).not.toBeInTheDocument();
  });
});

describe('contribution', () => {
  it('says what the ontology gave the query and how the verdicts compare, from the trace only', () => {
    const left = view({ verdict: { correct: true, reason: null } });
    const right = view({ verdict: { correct: false, reason: null } }, { condition: 'schemaOnly', links: [], paths: [], metricIds: [] });

    const gave = contribution(left, right, traceOntology);

    expect(gave.summary).toBe('Only the answer with the ontology matches the gold answer.');
    expect(gave.items).toContain('Linked words of the question to the concepts Genre.');
    expect(gave.items).toContain('Used the certified definition of revenue instead of an expression the model writes.');
    expect(contribution(view({ verdict: null }), view({ verdict: null }), null).summary).toBeNull();
  });
});
