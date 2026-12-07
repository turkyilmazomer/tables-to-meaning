import { formatNumber } from '../i18n';
import type { DecisionChange, ConceptLink, PathStep, QueryPath, ResultValue } from '../api/query';
import type { GuidedStep } from '../api/guided';
import type { Ontology } from '../api/types';

/** Splits the question into plain text and linked phrases (first occurrence of each phrase, case-insensitive). */
export function highlightPhrases(question: string, links: ConceptLink[]): { text: string; link: ConceptLink | null }[] {
  const ranges: { start: number; end: number; link: ConceptLink }[] = [];
  const lower = question.toLowerCase();
  for (const link of links) {
    const start = lower.indexOf(link.text.toLowerCase());
    if (start < 0 || link.text.length === 0) continue;
    const end = start + link.text.length;
    if (ranges.some((range) => start < range.end && end > range.start)) continue;
    ranges.push({ start, end, link });
  }

  ranges.sort((left, right) => left.start - right.start);
  const parts: { text: string; link: ConceptLink | null }[] = [];
  let position = 0;
  for (const range of ranges) {
    if (range.start > position) parts.push({ text: question.slice(position, range.start), link: null });
    parts.push({
      text: question.slice(range.start, range.end),
      link: range.link,
    });
    position = range.end;
  }

  if (position < question.length) parts.push({ text: question.slice(position), link: null });
  return parts;
}

/** A path as words: "Invoice Line → forTrack → Track → hasGenre → Genre" (backwards steps marked); another of its alternatives with steps. */
export function pathText(ontology: Ontology | null, path: QueryPath, steps: PathStep[] = path.steps): string {
  const label = (classId: string) => ontology?.classes.find((candidate) => candidate.id === classId)?.label ?? classId;
  const property = (propertyId: string) => ontology?.objectProperties.find((candidate) => candidate.id === propertyId)?.label ?? propertyId;
  return steps.reduce(
    (text, step) => `${text} → ${step.forward ? '' : '↩ '}${property(step.propertyId)} → ${label(step.toClassId)}`,
    label(path.fromClassId),
  );
}

/** The paths to show for one planned path: the one the query used when known, otherwise every listed alternative. */
export function pathCandidates(path: QueryPath): PathStep[][] {
  return path.resolved || !path.alternatives?.length ? [path.steps] : path.alternatives;
}

/** Classes and graph edge ids on the paths of a trace (for highlighting the ontology graph); every alternative while the used one is unknown. */
export function pathHighlights(paths: QueryPath[]): {
  nodeIds: string[];
  edgeIds: string[];
} {
  const nodes = new Set<string>();
  const edges = new Set<string>();
  for (const path of paths) {
    nodes.add(path.fromClassId);
    for (const step of pathCandidates(path).flat()) {
      nodes.add(step.toClassId);
      edges.add(`edge:${step.propertyId}`);
    }
  }

  return { nodeIds: [...nodes], edgeIds: [...edges] };
}

/** Shows a result value: numbers with up to four decimals, null as an empty cell. */
export function formatValue(value: ResultValue): string {
  if (value === null) return '';
  if (typeof value === 'number') return Number.isInteger(value) ? formatNumber(value) : formatNumber(value, { maximumFractionDigits: 4 });
  return String(value);
}

/** The guided item behind an ontology element a trace relies on, if the user can change it in Break it. */
export function decisionOf(ontology: Ontology | null, elementId: string): { step: GuidedStep; targetId: string } | null {
  if (elementId.startsWith('metric.'))
    return {
      step: 'defineMetrics',
      targetId: elementId.slice('metric.'.length),
    };
  const property = ontology?.objectProperties.find((candidate) => candidate.id === elementId);
  if (property && property.source !== 'chain')
    return {
      step: 'defineRelationships',
      targetId: property.sourceForeignKeyId.split('->')[0] ?? property.sourceForeignKeyId,
    };
  const ontClass = ontology?.classes.find((candidate) => candidate.id === elementId);
  return ontClass ? { step: 'nameConcepts', targetId: ontClass.sourceTable } : null;
}

/** A short description of a change for lists ("defineMetrics · revenue"). */
export function changeKey(change: DecisionChange): string {
  return `${change.step}:${change.targetId}`;
}
