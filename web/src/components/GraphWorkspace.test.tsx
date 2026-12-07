import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { Ontology } from '../api/types';
import { GraphOutline } from './GraphOutline';
import { GraphToolbar } from './GraphToolbar';
import type { GraphControls } from './OntologyGraph';

const declared = { kind: 'declared', confidence: null, evidence: [], rationale: null };
const found = { kind: 'inferred', confidence: 0.9, evidence: [], rationale: null };
const ontology = {
  baseIri: 'https://example.org/',
  classes: [
    { id: 'Track', label: 'Track', sourceTable: 'Track', role: 'concept' },
    { id: 'Genre', label: 'Genre', sourceTable: 'Genre', role: 'enumeration' },
    { id: 'InvoiceLine', label: 'Invoice Line', sourceTable: 'InvoiceLine', role: 'concept' },
  ],
  objectProperties: [
    { id: 'InvoiceLine.forTrack', label: 'forTrack', sourceForeignKeyId: 'x', source: 'foreignKey', domain: 'InvoiceLine', range: 'Track', provenance: declared },
    { id: 'Track.ref-GenreId', label: 'genre', sourceForeignKeyId: 'y', source: 'foreignKey', domain: 'Track', range: 'Genre', provenance: found },
  ],
  dataProperties: [],
} as unknown as Ontology;

function controls(): GraphControls {
  return { zoomIn: vi.fn(), zoomOut: vi.fn(), fit: vi.fn(), resetLayout: vi.fn(), focus: vi.fn() };
}

describe('Graph workspace', () => {
  it('lists every concept with its relationships and moves between concepts with the arrow keys', async () => {
    const onSelect = vi.fn();
    render(<GraphOutline ontology={ontology} selectedClassId="Track" highlightedNodeIds={['Genre']} onSelectClass={onSelect} />);

    const concepts = screen.getAllByRole('button');
    expect(concepts.map((button) => button.textContent)).toEqual(['GenreGenre', 'Invoice LineInvoiceLine', 'TrackTrack']);
    expect(screen.getByRole('button', { name: /^Track/ })).toHaveAttribute('aria-pressed', 'true');
    const genreLinks = screen.getAllByText('GenreId').map((element) => element.closest('li')?.textContent);
    expect(genreLinks).toEqual(['←from GenreId Track', '→to GenreId Genrefound from the data']);
    expect(screen.getAllByText('forTrack').map((element) => element.closest('li')?.textContent)).toEqual(['→to forTrack Track', '←from forTrack Invoice Line']);

    concepts[0]?.focus();
    await userEvent.keyboard('{ArrowDown}');
    expect(concepts[1]).toHaveFocus();
    await userEvent.keyboard('{End}');
    expect(concepts[2]).toHaveFocus();
    await userEvent.keyboard('{Enter}');
    expect(onSelect).toHaveBeenCalledWith('Track');
  });

  it('finds a concept by name or table, switches to the outline and drives the canvas controls', async () => {
    const graph = controls();
    const onFind = vi.fn();
    const onMode = vi.fn();
    render(<GraphToolbar ontology={ontology} mode="graph" onModeChange={onMode} controls={graph} onFind={onFind} />);

    await userEvent.type(screen.getByRole('combobox', { name: 'Find a concept…' }), 'invoiceline{Enter}');
    expect(onFind).toHaveBeenCalledWith('InvoiceLine');
    await userEvent.click(screen.getByRole('button', { name: 'Zoom in' }));
    await userEvent.click(screen.getByRole('button', { name: 'Fit to screen' }));
    await userEvent.click(screen.getByRole('button', { name: 'Reset layout' }));
    expect(graph.zoomIn).toHaveBeenCalledOnce();
    expect(graph.fit).toHaveBeenCalledOnce();
    expect(graph.resetLayout).toHaveBeenCalledOnce();
    await userEvent.click(screen.getByRole('button', { name: 'Outline' }));
    expect(onMode).toHaveBeenCalledWith('outline');
  });

  it('hides the canvas controls in the outline', () => {
    render(<GraphToolbar ontology={ontology} mode="outline" onModeChange={vi.fn()} controls={null} onFind={vi.fn()} />);

    expect(screen.queryByRole('button', { name: 'Zoom in' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Outline' })).toHaveAttribute('aria-pressed', 'true');
  });
});
