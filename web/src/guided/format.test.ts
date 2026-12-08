import { describe, expect, it } from 'vitest';
import type { DecisionValue } from '../api/guided';
import { describeAssumption, describeField, formatAnswer, tokenLabel } from './format';

const none = { role: null, name: null, relationship: null };

describe('format', () => {
  it('summarizes each kind of answer', () => {
    expect(formatAnswer({ ...none, role: 'linkTable' })).toBe('Link table');
    expect(formatAnswer({ ...none, name: { label: 'File Format', description: null, synonyms: ['Media type', 'Format'] } })).toBe(
      'File Format (Media type, Format)',
    );
    const relationship: DecisionValue = {
      ...none,
      relationship: { name: 'reportsTo', direction: 'forward', characteristics: ['functional'], inferChain: true, inverse: 'manages' },
    };
    expect(formatAnswer(relationship)).toBe('reportsTo · forward · Functional · Also infer indirect chain · inverse manages');
  });

  it('names server tokens, including the chain option', () => {
    expect(tokenLabel('InferChain')).toBe('Also infer indirect chain');
    expect(tokenLabel('Transitive')).toBe('Transitive');
    expect(tokenLabel('Unknown')).toBe('Unknown');
  });

  it('explains what is missing or unexpected in a field', () => {
    expect(describeField({ field: 'characteristics', matched: false, missing: ['InferChain'], unexpected: [] })).toBe(
      'Characteristics: Expected: Also infer indirect chain',
    );
    expect(describeField({ field: 'characteristics', matched: false, missing: [], unexpected: ['Transitive'] })).toBe(
      'Characteristics: Not expected: Transitive',
    );
    expect(describeField({ field: 'name', matched: true, missing: [], unexpected: [] })).toBe('Name: matches');
    expect(describeField({ field: 'direction', matched: false, missing: [], unexpected: [] })).toBe('Direction: differs');
  });

  it('describes assumptions about roles and labels', () => {
    expect(describeAssumption({ step: 'classifyTables', targetId: 'Genre', expected: 'Enumeration', actual: 'Concept' })).toBe(
      'This note assumes Genre is classified as “Value list”; you chose “Concept”.',
    );
    expect(describeAssumption({ step: 'nameConcepts', targetId: 'MediaType', expected: 'File Format', actual: 'Media Type' })).toBe(
      'This note assumes MediaType is labelled “File Format”; you chose “Media Type”.',
    );
    expect(describeAssumption({ step: 'nameConcepts', targetId: 'InvoiceLine', expected: 'Invoice Line', actual: '' })).toContain(
      'not a named concept',
    );
  });
});

describe('evidenceText', () => {
  it('words coded evidence from the resources and keeps free text as it is', async () => {
    const { evidenceText } = await import('./format');

    expect(evidenceText({ kind: 'C2', description: 'server text', value: null, code: 'classify.enumeration', parameters: { rows: '25', column: 'Name' } })).toBe(
      '25 rows, one text column (Name), no outgoing foreign keys, and other tables refer to it.',
    );
    expect(evidenceText({ kind: 'llm', description: 'The model said so.', value: null })).toBe('The model said so.');
    expect(evidenceText({ kind: 'x', description: 'fallback', value: null, code: 'unknown.code', parameters: null })).toBe('fallback');
  });
});

