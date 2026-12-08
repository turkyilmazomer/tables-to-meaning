import cytoscape, { type Core, type NodeSingular, type StylesheetJson } from 'cytoscape';
import elk from 'cytoscape-elk';
import { useEffect, useImperativeHandle, useRef, type Ref } from 'react';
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
  /** Zoom, fit, re-layout and focus from outside (the graph toolbar). */
  controls?: Ref<GraphControls>;
  /** Kinds of relationship the legend switched off. */
  hiddenEdgeKinds?: readonly EdgeKind[];
  /** Id of an element that explains the graph to assistive technology (the outline offers the same as a list). */
  describedBy?: string;
}

/** The kinds of relationship the legend can show or hide. */
export type EdgeKind = 'declared' | 'found' | 'chain';

export interface GraphControls {
  zoomIn: () => void;
  zoomOut: () => void;
  fit: () => void;
  resetLayout: () => void;
  /** Centres a concept, selects it and keeps its neighbourhood in view. */
  focus: (classId: string) => void;
}

const zoomStep = 1.25;

/** The Cytoscape selector of each relationship kind. */
const edgeKindSelectors: Readonly<Record<EdgeKind, string>> = {
  declared: 'edge[!chainEdge][!foundEdge]',
  found: 'edge[?foundEdge]',
  chain: 'edge[?chainEdge]',
};

/** Font stacks for the canvas (Cytoscape draws text itself, so it needs the names, not the CSS variables). */
const sansFont = '-apple-system, BlinkMacSystemFont, "Segoe UI Variable Text", "Segoe UI", Inter, Roboto, "Helvetica Neue", Arial, sans-serif';
const monoFont = 'ui-monospace, "SF Mono", SFMono-Regular, "JetBrains Mono", "Cascadia Mono", Menlo, Consolas, monospace';

/**
 * The graph's look: a concept is a white card with an indigo hairline, a value list a teal tag; relationships are thin
 * grey lines (dashed when found from the data) labelled in monospace like the property names they are; the transitive
 * chain is a faint dotted loop without a label. Selection adds a soft halo, the query's path turns indigo, and
 * hovering a node keeps its neighbourhood while the rest fades.
 */
function createStyle(): StylesheetJson {
  const text = resolveColor('--text', '#1d1e20');
  const muted = resolveColor('--muted', '#5f6166');
  const surface = resolveColor('--surface', '#ffffff');
  const accent = resolveColor('--accent', '#3b4396');
  const accentSoft = resolveColor('--accent-soft', '#eceef8');
  const conceptFill = resolveColor('--graph-concept', '#ffffff');
  const conceptBorder = resolveColor('--graph-concept-border', '#3b4396');
  const enumFill = resolveColor('--graph-enum', '#eef5f3');
  const enumBorder = resolveColor('--graph-enum-border', '#2f7d76');
  const edge = resolveColor('--graph-edge', '#a3a49e');
  const edgeText = resolveColor('--graph-edge-text', '#55575c');
  return [
    {
      selector: 'node',
      style: {
        shape: 'round-rectangle',
        'corner-radius': '6',
        'background-color': conceptFill,
        'border-color': conceptBorder,
        'border-width': 1.25,
        label: 'data(display)',
        'text-wrap': 'wrap',
        'text-max-width': '150px',
        'line-height': 1.3,
        color: text,
        'font-family': sansFont,
        'font-size': 14,
        'font-weight': 600,
        'text-valign': 'center',
        'text-halign': 'center',
        width: 'label',
        height: 'label',
        padding: '11px',
      },
    },
    { selector: 'node.enumeration', style: { shape: 'round-tag', 'background-color': enumFill, 'border-color': enumBorder, color: text, padding: '18px', 'text-margin-x': -7 } },
    // Selection: a halo around the node, its fill unchanged, so the concept keeps its look (concept or list).
    { selector: 'node:selected', style: { 'border-width': 2, 'border-color': accent, 'underlay-color': accent, 'underlay-opacity': 0.14, 'underlay-padding': 6, 'underlay-shape': 'round-rectangle' } },
    { selector: '.hidden-kind', style: { display: 'none' } },
    {
      selector: 'edge',
      style: {
        width: 1.25,
        'line-color': edge,
        'target-arrow-color': edge,
        'target-arrow-shape': 'triangle',
        'arrow-scale': 0.8,
        'curve-style': 'bezier',
        'control-point-step-size': 46,
        label: 'data(label)',
        'font-family': monoFont,
        'font-size': 11.5,
        color: edgeText,
        'text-background-color': surface,
        'text-background-opacity': 1,
        'text-background-padding': '3px',
        'text-background-shape': 'roundrectangle',
      },
    },
    { selector: 'edge:loop', style: { 'control-point-step-size': 60, 'loop-direction': '0deg', 'loop-sweep': '-50deg' } },
    { selector: 'edge.inferred', style: { 'line-style': 'dashed', 'line-dash-pattern': [5, 4] } },
    {
      selector: 'edge.chain',
      style: { 'line-style': 'dotted', width: 1, opacity: 0.55, label: '', 'line-color': muted, 'target-arrow-color': muted, 'control-point-step-size': 56, 'loop-direction': '-150deg', 'loop-sweep': '-50deg', 'target-arrow-shape': 'triangle-backcurve' },
    },
    { selector: 'node.faded, edge.faded', style: { opacity: 0.16 } },
    { selector: 'node.hovered', style: { 'border-width': 2, 'border-color': accent } },
    { selector: 'edge.near', style: { 'line-color': accent, 'target-arrow-color': accent, color: accent, width: 1.75, 'z-index': 10 } },
    { selector: 'node.highlighted', style: { 'border-width': 2, 'border-color': accent, 'background-color': accentSoft } },
    { selector: 'edge.highlighted', style: { width: 2.5, 'line-color': accent, 'target-arrow-color': accent, color: accent, 'font-weight': 600, opacity: 1, 'z-index': 10 } },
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
export function OntologyGraph({ ontology, selectedClassId, highlightedEdgeIds, highlightedNodeIds = [], onSelectClass, label, controls, hiddenEdgeKinds = [], describedBy }: OntologyGraphProps) {
  const container = useRef<HTMLDivElement>(null);
  const graph = useRef<Core | null>(null);
  const onSelect = useRef(onSelectClass);

  useEffect(() => {
    onSelect.current = onSelectClass;
  }, [onSelectClass]);

  useImperativeHandle(
    controls,
    () => ({
      zoomIn: () => {
        const cy = graph.current;
        if (cy) cy.zoom({ level: cy.zoom() * zoomStep, renderedPosition: { x: cy.width() / 2, y: cy.height() / 2 } });
      },
      zoomOut: () => {
        const cy = graph.current;
        if (cy) cy.zoom({ level: cy.zoom() / zoomStep, renderedPosition: { x: cy.width() / 2, y: cy.height() / 2 } });
      },
      fit: () => {
        graph.current?.fit(undefined, layout.padding);
      },
      resetLayout: () => {
        graph.current?.layout(layout).run();
      },
      focus: (classId: string) => {
        const cy = graph.current;
        const node = cy?.getElementById(classId);
        if (!cy || !node || node.empty()) return;
        cy.animate({ fit: { eles: node.closedNeighborhood(), padding: 60 } }, { duration: 250 });
        onSelect.current(classId);
      },
    }),
    [],
  );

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

  const hiddenKey = [...hiddenEdgeKinds].sort().join('|');
  useEffect(() => {
    const cy = graph.current;
    if (!cy) return;
    cy.elements().removeClass('hidden-kind');
    for (const kind of hiddenKey === '' ? [] : (hiddenKey.split('|') as EdgeKind[])) cy.elements(edgeKindSelectors[kind]).addClass('hidden-kind');
  }, [hiddenKey, ontology]);

  return <div ref={container} className="ontology-graph" role="img" aria-label={label} aria-describedby={describedBy} />;
}
