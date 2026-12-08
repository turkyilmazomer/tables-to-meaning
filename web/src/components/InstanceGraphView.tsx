import cytoscape, { type Core, type EdgeSingular, type ElementDefinition, type StylesheetJson } from 'cytoscape';
import elk from 'cytoscape-elk';
import { useEffect, useRef } from 'react';
import type { InstanceGraph } from '../api/knowledgeGraph';
import { fitOnResize } from '../graph/fitOnResize';
import { resolveColor, subscribeTheme } from '../state/theme';

const graphPadding = 24;

cytoscape.use(elk);

interface InstanceGraphViewProps {
  graph: InstanceGraph;
  label: string;
  onSelectInference: (tripleId: string) => void;
  /** Edges a "Why?" explains: the inferred one and its premises. */
  highlightedTripleIds?: string[];
}

/** Cytoscape elements for the Instances view: inferred edges get the "inferred" class (drawn dashed). */
export function toInstanceElements(graph: InstanceGraph): ElementDefinition[] {
  return [
    ...graph.nodes.map((node) => ({ data: { id: node.iri, label: node.label } })),
    ...graph.edges.map((edge) => ({
      data: { id: edge.tripleId, source: edge.source, target: edge.target, label: edge.propertyLabel, inferred: edge.inferred },
      classes: edge.inferred ? 'inferred' : 'asserted',
    })),
  ];
}

/** The view's look, from the theme's colours at the time it is called. */
function createStyle(): StylesheetJson {
  return [
    {
      selector: 'node',
      style: {
        label: 'data(label)',
        'background-color': resolveColor('--surface', '#ffffff'),
        'border-color': resolveColor('--teal', '#1f6b66'),
        'border-width': 1.25,
        'font-family': '-apple-system, BlinkMacSystemFont, "Segoe UI", Inter, Roboto, sans-serif',
        'font-size': 11,
        color: resolveColor('--text', '#1d1e20'),
        'text-valign': 'center',
        width: 'label',
        height: 24,
        padding: '8px',
        shape: 'round-rectangle',
      },
    },
    {
      selector: 'edge',
      style: {
        width: 1.5,
        'curve-style': 'bezier',
        'target-arrow-shape': 'triangle',
        'line-color': resolveColor('--graph-edge', '#a3a49e'),
        'target-arrow-color': resolveColor('--graph-edge', '#a3a49e'),
        label: 'data(label)',
        'font-family': 'ui-monospace, "SF Mono", SFMono-Regular, Menlo, Consolas, monospace',
        'font-size': 9,
        color: resolveColor('--muted', '#5f6166'),
      },
    },
    {
      selector: 'edge.inferred',
      style: {
        'line-style': 'dashed',
        'line-color': resolveColor('--inferred', '#8a5a0c'),
        'target-arrow-color': resolveColor('--inferred', '#8a5a0c'),
        color: resolveColor('--inferred', '#8a5a0c'),
        'text-opacity': 0,
      },
    },
    { selector: 'edge.hover', style: { 'text-opacity': 1, width: 3 } },
    { selector: 'node.faded, edge.faded', style: { opacity: 0.2 } },
    {
      selector: 'edge.why',
      style: {
        width: 3.2,
        'line-color': resolveColor('--accent', '#3b4396'),
        'target-arrow-color': resolveColor('--accent', '#3b4396'),
        color: resolveColor('--accent', '#3b4396'),
        'text-opacity': 1,
        'z-index': 10,
      },
    },
    {
      selector: 'edge.why.inferred',
      style: { 'line-color': resolveColor('--inferred', '#8a5a0c'), 'target-arrow-color': resolveColor('--inferred', '#8a5a0c'), color: resolveColor('--inferred', '#8a5a0c') },
    },
  ];
}

/** Individuals of a class and the relationships among them; clicking a dashed (inferred) edge asks "Why?". */
export function InstanceGraphView({ graph, label, onSelectInference, highlightedTripleIds = [] }: InstanceGraphViewProps) {
  const container = useRef<HTMLDivElement>(null);
  const view = useRef<Core | null>(null);
  const onSelect = useRef(onSelectInference);

  useEffect(() => {
    onSelect.current = onSelectInference;
  }, [onSelectInference]);

  useEffect(() => {
    if (!container.current) return;
    const cy = cytoscape({
      container: container.current,
      elements: toInstanceElements(graph),
      style: createStyle(),
      layout: { name: 'elk', elk: { algorithm: 'layered', 'elk.direction': 'DOWN' }, fit: true, padding: graphPadding } as cytoscape.LayoutOptions,
      wheelSensitivity: 0.3,
    });
    // Inferred edges are many; their labels appear on hover to keep the view readable.
    cy.on('mouseover', 'edge', (event) => {
      (event.target as EdgeSingular).addClass('hover');
    });
    cy.on('mouseout', 'edge', (event) => {
      (event.target as EdgeSingular).removeClass('hover');
    });
    cy.on('tap', 'edge.inferred', (event) => {
      onSelect.current((event.target as EdgeSingular).id());
    });
    view.current = cy;
    const stopFitting = fitOnResize(cy, container.current, graphPadding);
    const stopTheme = subscribeTheme(() => {
      cy.style(createStyle());
    });
    return () => {
      stopTheme();
      stopFitting();
      cy.destroy();
      view.current = null;
    };
  }, [graph]);

  // While a "Why?" is open, its edges stand out and everything else fades.
  const whyKey = highlightedTripleIds.join('|');
  useEffect(() => {
    const cy = view.current;
    if (!cy) return;
    cy.elements().removeClass('why faded');
    if (whyKey === '') return;
    const edges = cy.collection();
    for (const id of whyKey.split('|')) edges.merge(cy.getElementById(id));
    if (edges.empty()) return;
    edges.addClass('why');
    cy.elements().not(edges.union(edges.connectedNodes())).addClass('faded');
  }, [whyKey, graph]);

  return <div ref={container} className="ontology-graph" role="img" aria-label={label} />;
}
