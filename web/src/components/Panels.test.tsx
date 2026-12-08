import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { Ontology, Schema } from '../api/types';
import { DetailPanel } from './DetailPanel';
import { GraphPanel } from './GraphPanel';
import { PipelinePanel } from './PipelinePanel';

// Cytoscape needs a real canvas; the graph itself is covered by toCytoscapeElements tests.
vi.mock('./OntologyGraph', () => ({
  OntologyGraph: ({ ontology, onSelectClass }: { ontology: Ontology; onSelectClass: (id: string) => void }) => (
    <button
      type="button"
      onClick={() => {
        onSelectClass(ontology.classes[0]?.id ?? '');
      }}
    >
      graph with {ontology.classes.length} classes
    </button>
  ),
}));

const provenance = { kind: 'directMapping' as const, confidence: null, evidence: [], rationale: null };
const ontology: Ontology = {
  baseIri: 'https://example.org/test/',
  classes: [{ id: 'Artist', label: 'Artist', sourceTable: 'Artist', provenance, role: 'concept', description: null, synonyms: [] }],
  objectProperties: [],
  dataProperties: [],
};
const schema: Schema = {
  tables: [{ name: 'Artist', rowCount: 275, columns: [] }],
  foreignKeys: [],
};
const graphProps = {
  samplesError: null,
  error: null,
  selectedClassId: null,
  highlightedEdgeIds: [],
  onSelectClass: vi.fn(),
};

describe('GraphPanel', () => {
  it('opens the workspace with a session, and links back to the start page when none can be opened', () => {
    const { rerender } = render(<GraphPanel {...graphProps} sessionActive={false} ontology={null} />);
    expect(screen.getByText('Opening the workspace…')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to the start page' })).toHaveAttribute('href', '/');

    rerender(<GraphPanel {...graphProps} samplesError="Network down" sessionActive={false} ontology={null} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Network down');
  });

  it('shows progress while the ontology is being built, then the graph', async () => {
    const onSelectClass = vi.fn();
    const { rerender } = render(<GraphPanel {...graphProps} sessionActive ontology={null} onSelectClass={onSelectClass} />);
    expect(screen.getByText('Building the ontology…')).toBeInTheDocument();

    rerender(<GraphPanel {...graphProps} sessionActive ontology={ontology} onSelectClass={onSelectClass} />);
    await userEvent.click(await screen.findByRole('button', { name: 'graph with 1 classes' }));

    expect(onSelectClass).toHaveBeenCalledWith('Artist');
  });

  it('shows errors', () => {
    render(<GraphPanel {...graphProps} sessionActive ontology={null} error="Session not found or expired." />);

    expect(screen.getByRole('alert')).toHaveTextContent('Session not found or expired.');
  });
});

describe('DetailPanel', () => {
  it('prompts for a selection, then shows the selected class', () => {
    const { rerender } = render(<DetailPanel ontology={ontology} schema={schema} selectedClassId={null} />);
    expect(screen.getByText(/Select a concept/)).toBeInTheDocument();

    rerender(<DetailPanel ontology={ontology} schema={schema} selectedClassId="Artist" />);
    expect(screen.getByRole('heading', { name: 'Artist' })).toBeInTheDocument();
    expect(screen.getByText('275 rows', { exact: false })).toBeInTheDocument();
  });
});

describe('PipelinePanel', () => {
  it('shows a hint without a session and the six guided steps', () => {
    render(<PipelinePanel pipeline={null} connectionLost={false} guided={null} />);

    expect(screen.getByText(/Pick a sample database to start/)).toBeInTheDocument();
    expect(screen.getByText('Classify tables')).toBeInTheDocument();
    expect(screen.getByText('Break it')).toBeInTheDocument();
  });
});
