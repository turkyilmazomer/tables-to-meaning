import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { LayerCell, LayerElement, LayersView } from '../api/layers';
import en from '../i18n/en.json';
import { blockOf, countSupport } from '../layers/blockOf';
import { routeOf } from '../routes';
import { AnswerDuel, onTimeShare } from './AnswerDuel';
import { LayersPage, selectionOf } from './LayersPage';

const source = Object.values(import.meta.glob<string>('../../../src/TablesToMeaning.Domain/Interchange/LayerComparison.cs', { eager: true, query: '?raw', import: 'default' }))[0] ?? '';

const kept = (anchor: string): LayerCell => ({ support: 'kept', reason: 'named', anchor });
const lost: LayerCell = { support: 'lost', reason: 'noChain', anchor: null };

const metric: LayerElement = {
  id: 'metric.otp',
  kind: 'metric',
  label: 'On time',
  source: 'FLT_LEG',
  layers: { schema: lost, owl: kept(':metric.otp a'), ossie: kept('- name: otp'), nvidia: { ...kept('- name: otp'), support: 'partial' }, wren: kept('"name": "otp"') },
};
const chain: LayerElement = { id: 'chain', kind: 'chain', label: 'reportsToChain', source: 'x', layers: { schema: lost, owl: kept(':chain a'), ossie: lost, nvidia: lost, wren: lost } };

const ossie = 'metrics:\n  - name: otp_total\n    sql: 1\n  - name: otp\n    expression:\n      sql: 2\n  - name: last\n    sql: 3';
const view: LayersView = {
  sampleId: 'aero',
  title: 'Aero',
  elements: [metric, chain],
  documents: [
    { layer: 'schema', fileName: 'aero.sql', text: 'CREATE TABLE A (\n  B TEXT\n);' },
    { layer: 'owl', fileName: 'aero.ttl', text: ':chain a owl:ObjectProperty;\n   rdfs:label "x".\n:metric.otp a ttm:Metric.' },
    { layer: 'ossie', fileName: 'aero.ossie.yaml', text: ossie },
    { layer: 'wren', fileName: 'aero.mdl.json', text: '{\n  "cubes": [\n    {\n      "name": "otp",\n      "type": "DOUBLE"\n    }\n  ]\n}' },
  ],
};

describe('Finding an element in a file', () => {
  it('takes the whole block of a YAML item, a JSON object, a Turtle subject and a CREATE TABLE', () => {
    expect(blockOf(ossie.split('\n'), '- name: otp')).toEqual({ start: 3, end: 5 });
    expect(blockOf((view.documents[3]?.text ?? '').split('\n'), '"name": "otp"')).toEqual({ start: 2, end: 5 });
    expect(blockOf((view.documents[1]?.text ?? '').split('\n'), ':chain a')).toEqual({ start: 0, end: 1 });
    expect(blockOf((view.documents[0]?.text ?? '').split('\n'), 'CREATE TABLE A (')).toEqual({ start: 0, end: 2 });
  });

  it('finds nothing without an anchor or when the text is not there', () => {
    expect(blockOf(['a'], null)).toBeNull();
    expect(blockOf(['- name: otp_total'], '- name: otp')).toBeNull();
  });

  it('counts what each layer keeps', () => {
    const counts = countSupport(view.elements);
    expect(counts.owl).toEqual({ kept: 2, partial: 0, lost: 0 });
    expect(counts.nvidia).toEqual({ kept: 0, partial: 1, lost: 1 });
  });
});

describe('Layers page', () => {
  beforeEach(() => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => Promise.resolve(new Response(JSON.stringify(view), { status: 200 })));
  });

  afterEach(() => {
    vi.restoreAllMocks();
    window.history.replaceState(null, '', '/');
  });

  it('opens from its address and falls back to the first sample and the Ossie file', () => {
    expect(routeOf('/layers')).toEqual({ page: 'layers' });
    expect(selectionOf('?sample=chinook&layer=wren&element=Album')).toEqual({ sample: 'chinook', layer: 'wren', element: 'Album' });
    expect(selectionOf('?sample=nope&layer=nope')).toEqual({ sample: 'aero', layer: 'ossie', element: null });
  });

  it('shows a metric first, then what becomes of the chosen element in the chosen layer, and keeps it in the address', async () => {
    const { container } = render(<LayersPage />);

    expect(await screen.findByText('On time: Kept.')).toBeInTheDocument();
    expect(container.querySelector('.layer-file__block')?.textContent).toContain('sql: 2');

    await userEvent.click(screen.getByRole('button', { name: 'reportsToChain, Wren: Lost' }));
    expect(screen.getByText('reportsToChain: Lost.')).toBeInTheDocument();
    expect(screen.getByText(/Only the direct link|There is only the direct link/)).toBeInTheDocument();
    expect(container.querySelector('.layer-file__block')).toBeNull();
    expect(window.location.search).toBe('?sample=aero&layer=wren&element=chain');

    await userEvent.click(screen.getByRole('button', { name: /^OWL ontology/ }));
    expect(screen.getByText('reportsToChain: Kept.')).toBeInTheDocument();
    expect(within(screen.getByRole('table')).getAllByRole('button', { pressed: true })).toHaveLength(1);
  });

  it('says so when the layers cannot be loaded', async () => {
    vi.mocked(globalThis.fetch).mockImplementation(() => Promise.resolve(new Response(JSON.stringify({ title: 'Nope' }), { status: 500 })));
    render(<LayersPage />);
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('words every reason the server can send, and no other', () => {
    const literals = new Set([...source.matchAll(/"([a-zA-Z]+)"/g)].map((match) => match[1]));
    const worded = Object.keys(en).flatMap((key) => (key.startsWith('layers.reason.') ? [key.slice('layers.reason.'.length)] : []));
    const cells = [...source.matchAll(/(?:LayerSupport\.\w+, |Kept\(|Lost\()"([a-zA-Z]+)"/g)].map((match) => match[1] ?? '');

    expect(worded.filter((reason) => !literals.has(reason))).toEqual([]);
    expect(cells.length).toBeGreaterThan(10);
    expect(cells.filter((reason) => !worded.includes(reason))).toEqual([]);
  });
});

describe('The start page question', () => {
  it('hides where the numbers come from until one is picked, then lets the definition move the answer', async () => {
    render(<AnswerDuel />);

    expect(screen.getByRole('button', { name: '71.6%' })).toBeInTheDocument();
    expect(screen.queryByText('With the ontology')).not.toBeInTheDocument();
    expect(screen.queryByRole('slider')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: '80.2%' }));
    expect(screen.getByText('With the ontology')).toBeInTheDocument();
    expect(screen.getByText('That is the one with a certified definition.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Build this ontology yourself' })).toHaveAttribute('href', '/app?sample=aero');

    const live = screen.getByRole('status');
    expect(live).toHaveTextContent('71.6%');
    await userEvent.click(screen.getByRole('button', { name: 'Set to 15' }));
    await waitFor(() => {
      expect(live).toHaveTextContent('80.2%');
    });
    expect(screen.getByText(/industry's definition \(D15\)/)).toBeInTheDocument();
  });

  it('computes the shares from the sample', () => {
    expect(onTimeShare(1)).toBeCloseTo(71.56, 2);
    expect(onTimeShare(15)).toBeCloseTo(80.17, 2);
  });
});
