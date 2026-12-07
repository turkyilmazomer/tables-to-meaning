import cytoscape, { type Core, type NodeSingular, type StylesheetJson } from 'cytoscape';
import elk from 'cytoscape-elk';
import { useEffect, useRef } from 'react';
import type { Ontology } from '../api/types';
import { fitOnResize } from '../graph/fitOnResize';
import { toCytoscapeElements } from '../graph/toCytoscapeElements';
import { resolveColor, subscribeTheme } from '../state/theme';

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

/**
 * The graph's look (M7 design): concepts and value lists differ in colour and shape, relationships are calm grey
 * (dashed when found from the data), labels sit on a background, the transitive chain is a faint dotted loop without a
 * label, and hovering a node keeps its neighbourhood while the rest fades.
 */
function createStyle(): StylesheetJson {
  const text = resolveColor('--text', '#1c2430');
  const surface = resolveColor('--surface', '#ffffff');
  const accent = resolveColor('--accent', '#3b6fd8');
  const conceptFill = resolveColor('--graph-concept', '#eef3fd');
  const enumFill = resolveColor('--graph-enum', '#fff4e0');
  const enumBorder = resolveColor('--graph-enum-border', '#c77700');
  const edge = resolveColor('--graph-edge', '#8a96a8');
  const edgeText = resolveColor('--graph-edge-text', '#4a5666');
  return [
    {
      selector: 'node',
      style: {
        shape: 'round-rectangle',
        'background-color': conceptFill,
        'border-color': accent,
        'border-width': 2,
        label: 'data(display)',
        'text-wrap': 'wrap',
        'text-max-width': '150px',
        'line-height': 1.35,
        color: text,
        'font-size': 16,
        'font-weight': 600,
        'text-valign': 'center',
        'text-halign': 'center',
        width: 'label',
        height: 'label',
        padding: '12px',
      },
    },
    { selector: 'node.enumeration', style: { shape: 'round-tag', 'background-color': enumFill, 'border-color': enumBorder, padding: '20px', 'text-margin-x': -8 } },
    { selector: 'node:selected', style: { 'border-width': 3, 'background-color': accent, color: surface } },
    {
      selector: 'edge',
      style: {
        width: 1.6,
        'line-color': edge,
        'target-arrow-color': edge,
        'target-arrow-shape': 'triangle',
        'arrow-scale': 0.9,
        'curve-style': 'bezier',
        'control-point-step-size': 46,
        label: 'data(label)',
        'font-size': 12.5,
        color: edgeText,
        'text-background-color': surface,
        'text-background-opacity': 0.94,
        'text-background-padding': '3px',
        'text-background-shape': 'roundrectangle',
      },
    },
    { selector: 'edge:loop', style: { 'control-point-step-size': 60, 'loop-direction': '0deg', 'loop-sweep': '-50deg' } },
    { selector: 'edge.inferred', style: { 'line-style': 'dashed', 'line-dash-pattern': [6, 4] } },
    {
      selector: 'edge.chain',
      style: { 'line-style': 'dotted', width: 1.2, opacity: 0.6, label: '', 'control-point-step-size': 56, 'loop-direction': '-150deg', 'loop-sweep': '-50deg', 'target-arrow-shape': 'triangle-backcurve' },
    },
    { selector: 'node.faded, edge.faded', style: { opacity: 0.18 } },
    { selector: 'node.hovered', style: { 'border-width': 3.5 } },
    { selector: 'edge.near', style: { 'line-color': accent, 'target-arrow-color': accent, color: accent, width: 2.4, 'z-index': 10 } },
    { selector: 'node.highlighted', style: { 'border-width': 3.5, 'border-color': accent, 'background-color': resolveColor('--accent-soft', '#dbe6fb') } },
    { selector: 'edge.highlighted', style: { width: 3.5, 'line-color': accent, 'target-arrow-color': accent, color: accent, opacity: 1, 'z-index': 10 } },
  ];
}

const layout = {
  name: 'elk',
  elk: {
    algorithm: 'layered',
    'elk.direction': 'RIGHT',
    // Room above and below each node for a self-referencing relationship's loop.
    'elk.spacing.nodeNode': 76,
    'elk.layered.spacing.nodeNodeBetweenLayers': 105,
    'elk.layered.nodePlacement.strategy': 'BRANDES_KOEPF',
  },
  fit: true,
  padding: 30,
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
    // Hover: keep the node's neighbourhood, fade the rest, bring its edge labels to the front.
    cy.on('mouseover', 'node', (event) => {
      const node = event.target as NodeSingular;
      cy.elements().not(node.closedNeighborhood()).addClass('faded');
      node.addClass('hovered');
      node.connectedEdges().addClass('near');
    });
    cy.on('mouseout', 'node', () => {
      cy.elements().removeClass('faded hovered near');
    });
    graph.current = cy;
    const stopFitting = fitOnResize(cy, container.current, layout.padding);
    // The canvas does not follow CSS: restyle when the colours on screen change.
    const stopTheme = subscribeTheme(() => {
      cy.style(createStyle());
    });
    return () => {
      stopTheme();
      stopFitting();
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
