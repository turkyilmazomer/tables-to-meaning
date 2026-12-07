import cytoscape, { type EdgeSingular, type ElementDefinition, type StylesheetJson } from 'cytoscape';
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
        'border-color': resolveColor('--accent', '#3b6fd8'),
        'border-width': 1.5,
        'font-size': 11,
        color: resolveColor('--text', '#1c2430'),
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
        'line-color': resolveColor('--muted', '#5e6b7a'),
        'target-arrow-color': resolveColor('--muted', '#5e6b7a'),
        label: 'data(label)',
        'font-size': 9,
        color: resolveColor('--muted', '#5e6b7a'),
      },
    },
    {
      selector: 'edge.inferred',
      style: {
        'line-style': 'dashed',
        'line-color': resolveColor('--inferred', '#b26a00'),
        'target-arrow-color': resolveColor('--inferred', '#b26a00'),
        color: resolveColor('--inferred', '#b26a00'),
        'text-opacity': 0,
      },
    },
    { selector: 'edge.hover', style: { 'text-opacity': 1, width: 3 } },
  ];
}

/** Individuals of a class and the relationships among them; clicking a dashed (inferred) edge asks "Why?". */
export function InstanceGraphView({ graph, label, onSelectInference }: InstanceGraphViewProps) {
  const container = useRef<HTMLDivElement>(null);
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
    const stopFitting = fitOnResize(cy, container.current, graphPadding);
    const stopTheme = subscribeTheme(() => {
      cy.style(createStyle());
    });
    return () => {
      stopTheme();
      stopFitting();
      cy.destroy();
    };
  }, [graph]);

  return <div ref={container} className="ontology-graph" role="img" aria-label={label} />;
}
