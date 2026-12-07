import { describe, expect, it } from 'vitest';
import type { Ontology } from '../api/types';
import { changeKey, decisionOf, formatValue, highlightPhrases, pathCandidates, pathHighlights, pathText } from './queryFormat';

const ontology = {
  baseIri: 'https://example.org/',
  classes: [
    { id: 'InvoiceLine', label: 'Invoice Line', sourceTable: 'InvoiceLine' },
    { id: 'Track', label: 'Track', sourceTable: 'Track' },
    { id: 'Genre', label: 'Genre', sourceTable: 'Genre' },
  ],
  objectProperties: [
    {
      id: 'InvoiceLine.forTrack',
      label: 'forTrack',
      sourceForeignKeyId: 'InvoiceLine.TrackId->Track.TrackId',
      source: 'foreignKey',
    },
    {
      id: 'Track.hasGenre',
      label: 'hasGenre',
      sourceForeignKeyId: 'Track.GenreId->Genre.GenreId',
      source: 'foreignKey',
    },
    {
      id: 'Employee.reportsToChain',
      label: 'reportsToChain',
      sourceForeignKeyId: 'Employee.ReportsTo->Employee.EmployeeId',
      source: 'chain',
    },
  ],
  dataProperties: [],
} as unknown as Ontology;

const path = {
  fromClassId: 'InvoiceLine',
  toClassId: 'Genre',
  count: 1,
  steps: [
    {
      propertyId: 'InvoiceLine.forTrack',
      fromClassId: 'InvoiceLine',
      toClassId: 'Track',
      forward: true,
    },
    {
      propertyId: 'Track.hasGenre',
      fromClassId: 'Track',
      toClassId: 'Genre',
      forward: false,
    },
  ],
};

describe('queryFormat', () => {
  it('marks linked phrases once and keeps the rest of the question', () => {
    const parts = highlightPhrases('Which genres brought in the most Revenue?', [
      {
        text: 'revenue',
        elementId: 'metric.revenue',
        kind: 'metric',
        label: 'Revenue',
      },
      { text: 'genres', elementId: 'Genre', kind: 'concept', label: 'Genre' },
      { text: 'genre', elementId: 'Genre', kind: 'concept', label: 'Genre' },
      { text: 'missing', elementId: 'x', kind: 'concept', label: 'x' },
    ]);

    expect(parts.map((part) => [part.text, part.link?.elementId ?? null])).toEqual([
      ['Which ', null],
      ['genres', 'Genre'],
      [' brought in the most ', null],
      ['Revenue', 'metric.revenue'],
      ['?', null],
    ]);
  });

  it('writes paths with labels and lists what to highlight', () => {
    expect(pathText(ontology, path)).toBe('Invoice Line → forTrack → Track → ↩ hasGenre → Genre');
    expect(pathText(null, path)).toBe('InvoiceLine → InvoiceLine.forTrack → Track → ↩ Track.hasGenre → Genre');
    expect(pathHighlights([path])).toEqual({
      nodeIds: ['InvoiceLine', 'Track', 'Genre'],
      edgeIds: ['edge:InvoiceLine.forTrack', 'edge:Track.hasGenre'],
    });
  });

  it('highlights every equally short path until the query shows which one it used', () => {
    const viaAlbum = [
      { propertyId: 'Track.onAlbum', fromClassId: 'Track', toClassId: 'Album', forward: true },
      { propertyId: 'Album.hasGenre', fromClassId: 'Album', toClassId: 'Genre', forward: true },
    ];
    const ambiguous = { ...path, count: 2, alternatives: [path.steps, viaAlbum], resolved: false };

    expect(pathCandidates(ambiguous)).toEqual([path.steps, viaAlbum]);
    expect(pathHighlights([ambiguous]).edgeIds).toEqual(['edge:InvoiceLine.forTrack', 'edge:Track.hasGenre', 'edge:Track.onAlbum', 'edge:Album.hasGenre']);
    expect(pathCandidates({ ...ambiguous, steps: viaAlbum, resolved: true })).toEqual([viaAlbum]);
    expect(pathCandidates(path)).toEqual([path.steps]);
    expect(pathText(null, ambiguous, viaAlbum)).toBe('InvoiceLine → Track.onAlbum → Album → Album.hasGenre → Genre');
  });

  it('formats values and finds the decision behind an element', () => {
    expect(formatValue(null)).toBe('');
    expect(formatValue(617085.19534)).toBe('617,085.1953');
    expect(formatValue(1976)).toBe('1,976');
    expect(formatValue('Rock')).toBe('Rock');
    expect(decisionOf(ontology, 'metric.revenue')).toEqual({
      step: 'defineMetrics',
      targetId: 'revenue',
    });
    expect(decisionOf(ontology, 'Track.hasGenre')).toEqual({
      step: 'defineRelationships',
      targetId: 'Track.GenreId',
    });
    expect(decisionOf(ontology, 'Employee.reportsToChain')).toBeNull();
    expect(decisionOf(ontology, 'Genre')).toEqual({
      step: 'nameConcepts',
      targetId: 'Genre',
    });
    expect(decisionOf(null, 'Genre')).toBeNull();
    expect(changeKey({ step: 'defineMetrics', targetId: 'revenue', value: {} })).toBe('defineMetrics:revenue');
  });
});
