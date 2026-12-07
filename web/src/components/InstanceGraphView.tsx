import cytoscape, { type EdgeSingular, type ElementDefinition } from 'cytoscape';
import elk from 'cytoscape-elk';
import { useEffect, useRef } from 'react';
import type { InstanceGraph } from '../api/knowledgeGraph';
import { fitOnResize } from '../graph/fitOnResize';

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

/** Individuals of a class and the relationships among them; clicking a dashed (inferred) edge asks "Why?". */
export function InstanceGraphView({ graph, label, onSelectInference }: InstanceGraphViewProps) {
  const container = useRef<HTMLDivElement>(null);
  const onSelect = useRef(onSelectInference);

  useEffect(() => {
    onSelect.current = onSelectInference;
  }, [onSelectInference]);

  useEffect(() => {
    if (!container.current) return;
    const styles = getComputedStyle(document.documentElement);
    const color = (name: string, fallback: string) => styles.getPropertyValue(name).trim() || fallback;
    const cy = cytoscape({
      container: container.current,
      elements: toInstanceElements(graph),
      style: [
        {
          selector: 'node',
          style: {
            label: 'data(label)',
            'background-color': color('--surface', '#ffffff'),
            'border-color': color('--accent', '#3b6fd8'),
            'border-width': 1.5,
            'font-size': 11,
            color: color('--text', '#1c2430'),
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
            'line-color': color('--muted', '#5e6b7a'),
            'target-arrow-color': color('--muted', '#5e6b7a'),
            label: 'data(label)',
            'font-size': 9,
            color: color('--muted', '#5e6b7a'),
          },
        },
        {
          selector: 'edge.inferred',
          style: {
            'line-style': 'dashed',
            'line-color': color('--inferred', '#b26a00'),
            'target-arrow-color': color('--inferred', '#b26a00'),
            color: color('--inferred', '#b26a00'),
            'text-opacity': 0,
          },
        },
        { selector: 'edge.hover', style: { 'text-opacity': 1, width: 3 } },
      ],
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
    return () => {
      stopFitting();
      cy.destroy();
    };
  }, [graph]);

  return <div ref={container} className="ontology-graph" role="img" aria-label={label} />;
}
