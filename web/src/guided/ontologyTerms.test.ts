import { describe, expect, it } from 'vitest';
import type { RelationshipFacts } from '../api/guided';
import { ontologyStatements } from './ontologyTerms';

const none = { role: null, name: null, relationship: null };
const facts: RelationshipFacts = {
  kind: 'foreignKey', fromTable: 'Employee', toTable: 'Employee', columns: ['ReportsTo'], fromLabel: 'Employee', toLabel: 'Manager',
  selfReference: true, targetIsEnumeration: false, inferred: false,
};

describe('ontologyStatements', () => {
  it('maps each kind of answer to the terms the server writes', () => {
    expect(ontologyStatements('Album', { ...none, role: 'concept' }).map((statement) => statement.term)).toEqual(['owl:Class']);
    expect(ontologyStatements('PlaylistTrack', { ...none, role: 'linkTable' })[0]?.term).toBe('owl:ObjectProperty');
    expect(ontologyStatements('MediaType', { ...none, role: 'enumeration' })[0]?.term).toBe('skos:ConceptScheme');
    expect(ontologyStatements('Album', { ...none, name: { label: 'Album', description: 'A record', synonyms: ['LP'] } }).map((statement) => statement.term)).toEqual([
      'rdfs:label',
      'rdfs:comment',
      'skos:altLabel',
    ]);
    expect(ontologyStatements('revenue', { ...none, metric: { label: 'Revenue', description: null, grain: 'InvoiceLine', expression: 'SUM(x)', format: 'currency' } })[0]?.term).toBe(
      '{{metric:revenue}}',
    );
    expect(ontologyStatements('x', null)).toEqual([]);
  });

  it('describes a relationship with its direction, characteristics, inverse and chain', () => {
    const statements = ontologyStatements(
      'Employee.ReportsTo',
      { ...none, relationship: { name: 'reportsTo', direction: 'reverse', characteristics: ['Functional' as never, 'symmetric', 'unknown' as never], inferChain: true, inverse: 'manages' } },
      facts,
    );

    expect(statements.map((statement) => statement.term)).toEqual(['owl:ObjectProperty', 'owl:FunctionalProperty', 'owl:SymmetricProperty', 'owl:inverseOf', 'rdfs:subPropertyOf']);
    expect(statements[0]?.text).toBe('reportsTo: from Manager to Employee; the agent can follow it in a join.');
  });
});
