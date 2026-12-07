import type { ElementDefinition } from 'cytoscape';
import type { Ontology } from '../api/types';

const referencePrefix = '.ref-';

/** Readable edge label from an object property id such as "InvoiceLine.ref-TrackId" → "TrackId". */
export function edgeLabel(objectPropertyId: string): string {
  const index = objectPropertyId.indexOf(referencePrefix);
  return index < 0 ? objectPropertyId : objectPropertyId.slice(index + referencePrefix.length).replaceAll('-', ', ');
}

/** Edge ids of the properties that come from a guided relationship item (a foreign key "Table.Column" or a link table). */
export function edgeIdsForItem(ontology: Ontology, targetId: string): string[] {
  return ontology.objectProperties
    .filter((property) => property.sourceForeignKeyId === targetId || property.sourceForeignKeyId.startsWith(`${targetId}->`))
    .map((property) => `edge:${property.id}`);
}

/** A node's text: the business name and, once it differs, the source table in parentheses on a second line. */
export function nodeDisplay(label: string, sourceTable: string): string {
  return label === sourceTable ? label : `${label}\n(${sourceTable})`;
}

/**
 * Converts an ontology to Cytoscape elements: one node per class (with its attribute count)
 * and one edge per object property. Inferred relationships get the "inferred" class.
 */
export function toCytoscapeElements(ontology: Ontology): ElementDefinition[] {
  const attributeCounts = new Map<string, number>();
  for (const property of ontology.dataProperties) {
    attributeCounts.set(property.domain, (attributeCounts.get(property.domain) ?? 0) + 1);
  }

  const nodes: ElementDefinition[] = ontology.classes.map((ontClass) => ({
    group: 'nodes',
    data: {
      id: ontClass.id,
      label: ontClass.label,
      display: nodeDisplay(ontClass.label, ontClass.sourceTable),
      attributes: attributeCounts.get(ontClass.id) ?? 0,
    },
    classes: ontClass.role === 'enumeration' ? 'enumeration' : '',
  }));

  const edges: ElementDefinition[] = ontology.objectProperties.map((property) => {
    const classes = [
      property.provenance.kind === 'inferred' ? 'inferred' : '',
      property.source === 'chain' ? 'chain' : '',
    ].filter((name) => name !== '');
    return {
      group: 'edges',
      data: {
        id: `edge:${property.id}`,
        source: property.domain,
        target: property.range,
        label: property.id.includes(referencePrefix) ? edgeLabel(property.id) : property.label,
        confidence: property.provenance.confidence,
        sourceKey: property.sourceForeignKeyId,
        foundEdge: property.provenance.kind === 'inferred',
        chainEdge: property.source === 'chain',
      },
      classes: classes.join(' '),
    };
  });

  return [...nodes, ...edges];
}
