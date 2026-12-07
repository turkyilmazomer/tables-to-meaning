import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { Why } from '../api/knowledgeGraph';
import { ruleExplanation, WhyPanel } from './WhyPanel';

const base = 'https://example.org/chinook/';
const why: Why = {
  triple: { id: 't1', subject: `${base}data/Employee/8`, predicate: `${base}Employee.reportsToChain`, value: `${base}data/Employee/1`, isLiteral: false },
  rule: 'prp-trp',
  parameters: { property: `${base}Employee.reportsToChain` },
  round: 2,
  premises: [
    {
      triple: { id: 'p1', subject: `${base}data/Employee/8`, predicate: `${base}Employee.reportsToChain`, value: `${base}data/Employee/6`, isLiteral: false },
      origin: 'inferred', rule: 'prp-spo1', source: null, decision: null,
    },
    {
      triple: { id: 'p2', subject: `${base}data/Employee/8`, predicate: `${base}Employee.LastName`, value: 'Callahan', isLiteral: true },
      origin: 'asserted', rule: null, source: { table: 'Employee', key: '8', column: 'LastName' }, decision: null,
    },
    {
      triple: { id: 'p3', subject: `${base}Employee.reportsToChain`, predicate: 'http://www.w3.org/1999/02/22-rdf-syntax-ns#type', value: 'http://www.w3.org/2002/07/owl#TransitiveProperty', isLiteral: false },
      origin: 'ontology', rule: null, source: null, decision: { step: 'defineRelationships', targetId: 'Employee.ReportsTo' },
    },
  ],
  ruleDefinition: '# owl:TransitiveProperty\nSELECT ?x ?p ?y ?z WHERE { }',
  labels: { [`${base}data/Employee/8`]: 'Laura Callahan', [`${base}data/Employee/1`]: 'Andrew Adams', [`${base}data/Employee/6`]: 'Michael Mitchell', [`${base}Employee.reportsToChain`]: 'reportsToChain' },
};

describe('WhyPanel', () => {
  it('explains the rule with labels and traces each premise', async () => {
    const onExplain = vi.fn();
    const onClose = vi.fn();
    render(<WhyPanel why={why} loading={false} error={null} onExplain={onExplain} onClose={onClose} />);

    expect(screen.getByText('Transitive property')).toBeInTheDocument();
    expect(screen.getByText('reportsToChain is transitive: two reportsToChain links in a row imply a direct one.')).toBeInTheDocument();
    expect(screen.getByText('From Employee row 8, column LastName.')).toBeInTheDocument();
    expect(screen.getByText('From your decision in Define relationships: Employee.ReportsTo.')).toBeInTheDocument();
    expect(screen.getByText(/"Callahan"/)).toBeInTheDocument();
    await userEvent.click(screen.getByText('Rule definition (SPARQL)'));
    expect(screen.getByText(/SELECT \?x \?p \?y \?z/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Why?' }));
    expect(onExplain).toHaveBeenCalledWith('p1');
    await userEvent.click(screen.getByRole('button', { name: 'Close' }));
    expect(onClose).toHaveBeenCalledOnce();
  });

  it('reads as a derivation: premises with their source rows, then the rule, then the inferred statement', () => {
    render(<WhyPanel why={why} loading={false} error={null} onExplain={vi.fn()} onClose={vi.fn()} />);

    const headings = screen.getAllByRole('heading', { level: 4 }).map((heading) => heading.textContent);
    expect(headings).toEqual(['Because', 'Rule', 'So the knowledge graph has']);
    expect(screen.getByText('row 8')).toBeInTheDocument();
    expect(screen.getByText('column LastName')).toBeInTheDocument();
    expect(screen.getByText('Inferred')).toBeInTheDocument();
    expect(screen.getByText('Ontology')).toBeInTheDocument();
    expect(screen.getAllByText('Andrew Adams')).toHaveLength(1);
  });

  it('shows loading and errors, and falls back to the rule id for unknown rules', () => {
    render(<WhyPanel why={null} loading error="No inferred triple has this id." onExplain={vi.fn()} onClose={vi.fn()} />);

    expect(screen.getByText('Loading…')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('No inferred triple has this id.');
    expect(ruleExplanation({ ...why, rule: 'custom-rule' })).toBe('custom-rule');
  });
});
