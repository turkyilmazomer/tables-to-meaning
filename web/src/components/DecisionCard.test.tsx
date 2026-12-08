import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { ItemReveal, StepItem } from '../api/guided';
import { DecisionCard } from './DecisionCard';

const none = { role: null, name: null, relationship: null };
const suggestedProvenance = { kind: 'suggested' as const, confidence: null, evidence: [{ kind: 'C1', description: 'Two foreign keys, no other columns.', value: null }], rationale: null };

const tableItem: StepItem = {
  targetId: 'PlaylistTrack',
  kind: 'table',
  status: 'pending',
  table: {
    name: 'PlaylistTrack', rowCount: 8715, role: 'concept', outgoing: ['PlaylistId → Playlist', 'TrackId → Track'], incoming: [],
    columns: [
      { name: 'PlaylistId', declaredType: 'INTEGER', primaryKey: true, foreignKey: true },
      { name: 'TrackId', declaredType: 'INTEGER', primaryKey: true, foreignKey: true },
    ],
  },
  relationship: null,
  answer: null,
  firstAnswerMatched: null,
  reveal: null,
};

const relationshipFacts = {
  kind: 'foreignKey' as const, fromTable: 'Employee', toTable: 'Employee', columns: ['ReportsTo'], fromLabel: 'Employee', toLabel: 'Employee',
  selfReference: true, targetIsEnumeration: false, inferred: false,
};

function revealed(reveal: Partial<ItemReveal>): ItemReveal {
  return {
    suggestion: { id: 's', step: 'classifyTables', targetId: 'PlaylistTrack', proposedValue: { ...none, role: 'linkTable' }, provenance: suggestedProvenance, rule: 'C1' },
    suggestionMatch: { isMatch: false, fields: [{ field: 'role', matched: false, missing: [], unexpected: [] }] },
    walkthrough: null,
    warnings: [],
    llmSuggestion: null,
    llmMatch: null,
    appliedSource: 'rule',
    ...reveal,
  };
}

describe('DecisionCard', () => {
  it('shows facts and a form, but no suggestion, before the user decides', async () => {
    const onSubmit = vi.fn();
    const onSkip = vi.fn();
    render(<DecisionCard step="classifyTables" item={tableItem} editable busy={false} error={null} onSubmit={onSubmit} onSkip={onSkip} />);

    expect(screen.getByText('8,715 rows', { exact: false })).toBeInTheDocument();
    expect(screen.queryByText('Our suggestion')).not.toBeInTheDocument();

    await userEvent.click(screen.getByLabelText(/Link table/));
    await userEvent.click(screen.getByRole('button', { name: 'Submit my answer' }));
    await userEvent.click(screen.getByRole('button', { name: "I'm not sure, show the suggestion" }));

    expect(onSubmit).toHaveBeenCalledWith({ role: 'linkTable' });
    expect(onSkip).toHaveBeenCalledOnce();
  });

  it('reveals our suggestion, the walkthrough explanation and dropped-attribute warnings after deciding', () => {
    const item: StepItem = {
      ...tableItem,
      status: 'decided',
      answer: { ...none, role: 'concept' },
      firstAnswerMatched: false,
      reveal: revealed({
        walkthrough: {
          available: true, expected: { ...none, role: 'linkTable' }, explanation: 'Only two foreign keys.', assumptions: [],
          match: { isMatch: false, fields: [{ field: 'role', matched: false, missing: [], unexpected: [] }] },
        },
        warnings: [{ kind: 'droppedAttributes', columns: ['Quantity'] }],
      }),
    };

    render(<DecisionCard step="classifyTables" item={item} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);

    expect(screen.getByRole('heading', { name: /Rule C1.*Link table.*differs from yours/ })).toBeInTheDocument();
    expect(screen.getByText('Two foreign keys, no other columns.', { exact: false })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: /Walkthrough.*Link table.*differs from yours/ })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Becomes in the ontology' })).toBeInTheDocument();
    expect(screen.getByText('owl:Class')).toBeInTheDocument();
    expect(screen.getByText('PlaylistTrack becomes a class: one business concept.')).toBeInTheDocument();
    expect(screen.getByText('Only two foreign keys.')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Quantity will be dropped');
    expect(screen.getByRole('button', { name: 'Update my answer' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: "I'm not sure, show the suggestion" })).not.toBeInTheDocument();
  });

  it('says what is missing when the indirect chain was not chosen', () => {
    const item: StepItem = {
      targetId: 'Employee.ReportsTo',
      kind: 'foreignKey',
      status: 'decided',
      table: null,
      relationship: relationshipFacts,
      answer: { ...none, relationship: { name: 'reportsTo', direction: 'forward', characteristics: ['functional'], inferChain: false, inverse: null } },
      firstAnswerMatched: false,
      reveal: revealed({
        walkthrough: {
          available: true,
          expected: { ...none, relationship: { name: 'reportsTo', direction: 'forward', characteristics: ['functional'], inferChain: true, inverse: null } },
          explanation: 'Keep the direct manager and add a chain.',
          assumptions: [],
          match: {
            isMatch: false,
            fields: [
              { field: 'name', matched: true, missing: [], unexpected: [] },
              { field: 'direction', matched: true, missing: [], unexpected: [] },
              { field: 'characteristics', matched: false, missing: ['InferChain'], unexpected: [] },
            ],
          },
        },
      }),
    };

    render(<DecisionCard step="defineRelationships" item={item} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);

    expect(screen.getByText('Characteristics: Expected: Also infer indirect chain')).toBeInTheDocument();
    expect(screen.getByLabelText('Also infer indirect chain')).not.toBeChecked();
  });

  it('shows the no-note message and assumption notes on diverging paths', () => {
    const noNote: StepItem = {
      ...tableItem,
      status: 'decided',
      answer: { ...none, role: 'concept' },
      reveal: revealed({ walkthrough: { available: false, expected: null, explanation: null, match: null, assumptions: [] } }),
    };
    const { rerender } = render(<DecisionCard step="classifyTables" item={noNote} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);
    expect(screen.getByText('Your earlier choice differs from the walkthrough, so there is no note for this item.')).toBeInTheDocument();

    const assumed: StepItem = {
      ...noNote,
      reveal: revealed({
        walkthrough: {
          available: true, expected: { ...none, role: 'concept' }, explanation: 'Use the business word.',
          match: { isMatch: true, fields: [{ field: 'role', matched: true, missing: [], unexpected: [] }] },
          assumptions: [{ step: 'nameConcepts', targetId: 'MediaType', expected: 'File Format', actual: 'Media Type' }],
        },
      }),
    };
    rerender(<DecisionCard step="classifyTables" item={assumed} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);
    expect(screen.getByText('This note assumes MediaType is labelled “File Format”; you chose “Media Type”.')).toBeInTheDocument();
  });

  it('is read-only in a completed step', () => {
    render(<DecisionCard step="classifyTables" item={tableItem} editable={false} busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);

    expect(screen.getByLabelText(/Concept/)).toBeDisabled();
    expect(screen.queryByRole('button', { name: "I'm not sure, show the suggestion" })).not.toBeInTheDocument();
  });

  it('compares the rule and AI suggestions and marks the one that was applied', () => {
    const aiProvenance = {
      kind: 'llmSuggested' as const, confidence: 0.82, rationale: 'Only two references and no attributes.',
      evidence: [{ kind: 'llm-model', description: 'claude-sonnet-5-5', value: null }, { kind: 'column', description: 'PlaylistId', value: null }],
    };
    const item: StepItem = {
      ...tableItem,
      status: 'skipped',
      answer: { ...none, role: 'linkTable' },
      reveal: revealed({
        llmSuggestion: { id: 'a', step: 'classifyTables', targetId: 'PlaylistTrack', proposedValue: { ...none, role: 'linkTable' }, provenance: aiProvenance, rule: 'llm-model' },
        suggestionMatch: { isMatch: true, fields: [{ field: 'role', matched: true, missing: [], unexpected: [] }] },
        llmMatch: { isMatch: true, fields: [{ field: 'role', matched: true, missing: [], unexpected: [] }] },
        appliedSource: 'llm',
      }),
    };

    render(<DecisionCard step="classifyTables" item={item} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);

    expect(screen.getByRole('heading', { name: /^Rule C1/ })).toHaveTextContent('same as yours');
    expect(screen.getByRole('heading', { name: /AI · claude-sonnet-5-5/ })).toHaveTextContent('applied');
    expect(screen.getByText('Rules and AI agree.')).toBeInTheDocument();
    expect(screen.getByText("The model's own confidence: 0.82. It is not a check of correctness.")).toBeInTheDocument();
    expect(screen.getByText('column').closest('li')).toHaveTextContent('column PlaylistId');
    expect(screen.getByText('Filled in from the AI suggestion')).toBeInTheDocument();
    expect(screen.getByText(/not your decision yet/)).toBeInTheDocument();
  });

  it('says whose answer the form holds: none yet, the user, or a suggestion the user then changed', () => {
    const { rerender } = render(<DecisionCard step="classifyTables" item={tableItem} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);
    expect(screen.getByRole('heading', { name: 'Your decision' })).toBeInTheDocument();
    expect(screen.queryByText('Decided by you')).not.toBeInTheDocument();

    const decided: StepItem = { ...tableItem, status: 'decided', answer: { ...none, role: 'concept' }, reveal: revealed({}) };
    rerender(<DecisionCard step="classifyTables" item={decided} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);
    expect(screen.getByText('Decided by you')).toBeInTheDocument();

    // Shown the rule's suggestion first, then changed to an answer the rule did not give: no longer "filled in".
    const changed: StepItem = { ...decided, status: 'skipped' };
    rerender(<DecisionCard step="classifyTables" item={changed} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);
    expect(screen.queryByText(/Filled in from/)).not.toBeInTheDocument();
    expect(screen.getByText('Not scored: filled in before you decided')).toBeInTheDocument();

    // Decided by the user's assistant over MCP: said so, whatever the rule suggested.
    const byAssistant: StepItem = { ...decided, status: 'skipped', byAssistant: true };
    rerender(<DecisionCard step="classifyTables" item={byAssistant} editable busy={false} error={null} onSubmit={vi.fn()} onSkip={vi.fn()} />);
    expect(screen.getByText('Decided by your assistant')).toBeInTheDocument();
    expect(screen.queryByText(/Filled in from|Not scored/)).not.toBeInTheDocument();
  });

  it('offers AI column labels as attribute labels in step 2', async () => {
    const onSubmit = vi.fn();
    const aiName = { label: 'Scheduled Flight', description: null, synonyms: [], columnLabels: { DEP_STN: 'Departure airport' } };
    const item: StepItem = {
      ...tableItem,
      targetId: 'FLT',
      status: 'decided',
      answer: { ...none, name: { label: 'Flight', description: null, synonyms: [] } },
      reveal: revealed({
        llmSuggestion: { id: 'a', step: 'nameConcepts', targetId: 'FLT', proposedValue: { ...none, name: aiName }, provenance: suggestedProvenance, rule: '' },
        appliedSource: 'llm',
      }),
    };

    render(<DecisionCard step="nameConcepts" item={item} editable busy={false} error={null} onSubmit={onSubmit} onSkip={vi.fn()} />);
    expect(screen.getByText('Rules and AI disagree.')).toBeInTheDocument();
    await userEvent.click(screen.getByLabelText('Use as attribute labels'));
    await userEvent.click(screen.getByRole('button', { name: 'Update my answer' }));

    expect(onSubmit).toHaveBeenCalledWith({ name: { label: 'Flight', description: null, synonyms: [], columnLabels: { DEP_STN: 'Departure airport' } } });
  });
});

describe('DecisionCard in a completed step', () => {
  it('shows the mark, lets the user keep the decision and lists what a change affected', async () => {
    const onDismiss = vi.fn();
    const item: StepItem = {
      ...tableItem,
      status: 'decided',
      answer: { ...none, role: 'concept' },
      mark: { step: 'classifyTables', targetId: 'PlaylistTrack', kind: 'review', reason: 'roleChanged', causeStep: 'classifyTables', causeTargetId: 'Track' },
    };
    render(
      <DecisionCard
        step="classifyTables"
        item={item}
        editable
        completed
        busy={false}
        error={null}
        impact={[{ step: 'nameConcepts', targetId: 'Track', kind: 'updated', reason: 'labelChanged', causeStep: 'nameConcepts', causeTargetId: 'Track' }]}
        onSubmit={vi.fn()}
        onSkip={vi.fn()}
        onDismiss={onDismiss}
      />,
    );

    expect(screen.getByText(/review: Track was classified differently/)).toBeInTheDocument();
    expect(screen.getByText('This step is completed. Changing this answer recomputes the later steps.')).toBeInTheDocument();
    expect(screen.getByText('This change affected later steps:')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Still correct' }));
    expect(onDismiss).toHaveBeenCalledOnce();
  });
});
