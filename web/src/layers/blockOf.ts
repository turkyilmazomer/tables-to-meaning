import { layerKinds, type LayerElement, type LayerKind, type LayerSupport } from '../api/layers';

const indentOf = (line: string) => line.length - line.trimStart().length;
const closing = /^\s*[}\])]/;

/**
 * The lines an element takes in a file: from the line its anchor starts to the last line indented deeper (and the
 * bracket that closes it). In JSON the anchor is the first property, so the block begins at the bracket above it.
 */
export function blockOf(lines: readonly string[], anchor: string | null): { start: number; end: number } | null {
  if (anchor === null) return null;
  const found = lines.findIndex((line) => {
    const text = line.trimStart();
    return text.startsWith(anchor) && !/^\w/.test(text.slice(anchor.length));
  });
  if (found < 0) return null;
  const start = (lines[found - 1] ?? '').trim() === '{' ? found - 1 : found;
  const indent = indentOf(lines[start] ?? '');
  let end = start + 1;
  while (end < lines.length && (lines[end] ?? '').trim() !== '' && indentOf(lines[end] ?? '') > indent) end += 1;
  return { start, end: closing.test(lines[end] ?? '') ? end : end - 1 };
}

/** How many elements each layer keeps, keeps in part and loses. */
export function countSupport(elements: readonly LayerElement[]): Record<LayerKind, Record<LayerSupport, number>> {
  const counts = Object.fromEntries(layerKinds.map((layer) => [layer, { kept: 0, partial: 0, lost: 0 }])) as Record<LayerKind, Record<LayerSupport, number>>;
  for (const element of elements) {
    for (const layer of layerKinds) counts[layer][element.layers[layer].support] += 1;
  }
  return counts;
}
