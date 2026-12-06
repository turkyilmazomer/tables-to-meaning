import cytoscape, { type Core, type NodeSingular, type StylesheetJson } from 'cytoscape';
import elk from 'cytoscape-elk';
import { useEffect, useRef } from 'react';
import type { Ontology } from '../api/types';
import { toCytoscapeElements } from '../graph/toCytoscapeElements';

cytoscape.use(elk);

interface OntologyGraphProps {
  ontology: Ontology;
  selectedClassId: string | null;
  highlightedEdgeIds: string[];
  /** Classes to highlight (the path of a query trace). */
  highlightedNodeIds?: string[];
  onSelectClass: (classId: string | null) => void;
  label: string;
}

function cssVariable(name: string, fallback: string): string {
  const value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  return value || fallback;
}

function createStyle(): StylesheetJson {
  const text = cssVariable('--text', '#1c2430');
  const surface = cssVariable('--surface', '#ffffff');
  const accent = cssVariable('--accent', '#3b6fd8');
  const muted = cssVariable('--muted', '#5e6b7a');
  const inferred = cssVariable('--inferred', '#b26a00');
  return [
    {
      selector: 'node',
      style: {
        shape: 'round-rectangle',
        'background-color': surface,
        'border-color': accent,
        'border-width': 1.5,
        label: 'data(label)',
        color: text,
        'font-size': 12,
        'text-valign': 'center',
        'text-halign': 'center',
        width: 'label',
        height: 28,
        padding: '10px',
      },
    },
    { selector: 'node.enumeration', style: { shape: 'round-tag', 'border-style': 'dashed' } },
    { selector: 'node:selected', style: { 'border-width': 3, 'background-color': accent, color: surface } },
    {
      selector: 'edge',
      style: {
        width: 1.5,
        'line-color': muted,
        'target-arrow-color': muted,
        'target-arrow-shape': 'triangle',
        'curve-style': 'bezier',
        label: 'data(label)',
        'font-size': 9,
        color: muted,
        'text-background-color': surface,
        'text-background-opacity': 1,
        'text-background-padding': '2px',
      },
    },
    {
      selector: 'edge.inferred',
      style: { 'line-style': 'dotted', 'line-color': inferred, 'target-arrow-color': inferred, color: inferred },
    },
    { selector: 'edge.chain', style: { opacity: 0.55, 'target-arrow-shape': 'triangle-backcurve' } },
    { selector: 'node.highlighted', style: { 'border-width': 3, 'border-color': accent, 'background-color': cssVariable('--accent-soft', '#e3ecfb') } },
    { selector: 'edge.highlighted', style: { width: 3.5, 'line-color': accent, 'target-arrow-color': accent, color: accent, opacity: 1 } },
  ];
}

const layout = {
  name: 'elk',
  elk: { algorithm: 'layered', 'elk.direction': 'RIGHT', 'elk.spacing.nodeNode': 40, 'elk.layered.spacing.nodeNodeBetweenLayers': 70 },
  fit: true,
  padding: 24,
};

/** Interactive ontology graph (Cytoscape + ELK layered layout). */
export function OntologyGraph({ ontology, selectedClassId, highlightedEdgeIds, highlightedNodeIds = [], onSelectClass, label }: OntologyGraphProps) {
  const container = useRef<HTMLDivElement>(null);
  const graph = useRef<Core | null>(null);
  const onSelect = useRef(onSelectClass);

  useEffect(() => {
    onSelect.current = onSelectClass;
  }, [onSelectClass]);

  useEffect(() => {
    if (!container.current) return;
    const cy = cytoscape({
      container: container.current,
      elements: toCytoscapeElements(ontology),
      style: createStyle(),
      layout,
      wheelSensitivity: 0.3,
      selectionType: 'single',
    });
    cy.on('tap', 'node', (event) => {
      onSelect.current((event.target as NodeSingular).id());
    });
    cy.on('tap', (event) => {
      if (event.target === cy) onSelect.current(null);
    });
    graph.current = cy;
    return () => {
      cy.destroy();
      graph.current = null;
    };
  }, [ontology]);

  useEffect(() => {
    const cy = graph.current;
    if (!cy) return;
    cy.nodes().unselect();
    if (selectedClassId) cy.getElementById(selectedClassId).select();
  }, [selectedClassId, ontology]);

  const highlightKey = highlightedEdgeIds.join('|');
  useEffect(() => {
    const cy = graph.current;
    if (!cy) return;
    cy.edges().removeClass('highlighted');
    for (const id of highlightKey === '' ? [] : highlightKey.split('|')) cy.getElementById(id).addClass('highlighted');
  }, [highlightKey, ontology]);

  const nodeKey = highlightedNodeIds.join('|');
  useEffect(() => {
    const cy = graph.current;
    if (!cy) return;
    cy.nodes().removeClass('highlighted');
    for (const id of nodeKey === '' ? [] : nodeKey.split('|')) cy.getElementById(id).addClass('highlighted');
  }, [nodeKey, ontology]);

  return <div ref={container} className="ontology-graph" role="img" aria-label={label} />;
}
