import { send } from './guided';

/** The layers a sample is shown in; NVIDIA Auto Ontology has no file of its own, it imports the Ossie one. */
export const layerKinds = ['schema', 'owl', 'ossie', 'nvidia', 'wren'] as const;
export type LayerKind = (typeof layerKinds)[number];
export type DocumentLayer = Exclude<LayerKind, 'nvidia'>;

export type LayerElementKind = 'concept' | 'valueList' | 'relationship' | 'manyToMany' | 'chain' | 'valueClass' | 'metric';
export type LayerSupport = 'kept' | 'partial' | 'lost';

export interface LayerCell {
  support: LayerSupport;
  /** Why, worded by `layers.reason.*`. */
  reason: string;
  /** The text the element starts with in the layer's file; null when it is not there. */
  anchor: string | null;
}

export interface LayerElement {
  id: string;
  kind: LayerElementKind;
  label: string;
  source: string;
  layers: Record<LayerKind, LayerCell>;
}

export interface LayerDocument {
  layer: DocumentLayer;
  fileName: string;
  text: string;
}

export interface LayersView {
  sampleId: string;
  title: string;
  elements: LayerElement[];
  documents: LayerDocument[];
}

/** A sample as its raw schema, its ontology and the files other tools read. */
export function fetchLayers(sampleId: string, signal?: AbortSignal): Promise<LayersView> {
  return send<LayersView>(`/api/layers/${encodeURIComponent(sampleId)}`, { signal });
}
