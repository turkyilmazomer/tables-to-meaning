/** DTOs returned by the API (see TablesToMeaning.Api/Contracts). */

export interface Sample {
  id: string;
  title: string;
  description: string;
  license: string;
  attribution: string;
  synthetic: boolean;
}

export type ProvenanceKind = 'directMapping' | 'inferred' | 'llmSuggested' | 'userAccepted' | 'userEdited' | 'suggested';

export interface Evidence {
  kind: string;
  description: string;
  value: number | null;
  /** Reason code worded from the resources (reason.{code}); absent for free text such as a model's. */
  code?: string | null;
  parameters?: Record<string, string> | null;
}

export interface Provenance {
  kind: ProvenanceKind;
  confidence: number | null;
  evidence: Evidence[];
  rationale: string | null;
}

export type ValuePattern = 'none' | 'email' | 'date' | 'isoCountryCode' | 'threeLetterCode' | 'numericId';

export interface ColumnProfile {
  nullRatio: number;
  distinctCount: number;
  min: string | null;
  max: string | null;
  topValues: string[];
  pattern: ValuePattern;
}

export interface Column {
  name: string;
  declaredType: string;
  nullable: boolean;
  primaryKey: boolean;
  unique: boolean;
  profile: ColumnProfile | null;
}

export interface Table {
  name: string;
  rowCount: number;
  columns: Column[];
}

export interface ForeignKey {
  id: string;
  fromTable: string;
  fromColumns: string[];
  toTable: string;
  toColumns: string[];
  provenance: Provenance;
}

export interface Schema {
  tables: Table[];
  foreignKeys: ForeignKey[];
}

export type TableRole = 'concept' | 'linkTable' | 'enumeration';

export interface OntClass {
  id: string;
  label: string;
  sourceTable: string;
  provenance: Provenance;
  role: TableRole;
  description: string | null;
  synonyms: string[];
}

export interface ObjectProperty {
  id: string;
  label: string;
  domain: string;
  range: string;
  sourceForeignKeyId: string;
  characteristics: string[];
  provenance: Provenance;
  source: 'foreignKey' | 'linkTable' | 'chain';
  inverseName: string | null;
  superProperties: string[];
}

export interface DataProperty {
  id: string;
  label: string;
  domain: string;
  sourceTable: string;
  sourceColumn: string;
  range: string;
  provenance: Provenance;
}

export interface OntMetric {
  id: string;
  label: string;
  description: string;
  expression: string;
  grainClassId: string;
  format: 'number' | 'currency' | 'percent' | 'minutes';
  value: number | null;
  usesPropertyIds: string[];
}

export interface ValueClass {
  id: string;
  label: string;
  baseClassId: string;
  propertyId: string;
  valueIri: string;
}

export interface Ontology {
  baseIri: string;
  classes: OntClass[];
  objectProperties: ObjectProperty[];
  dataProperties: DataProperty[];
  metrics?: OntMetric[];
  valueClasses?: ValueClass[];
}

export const pipelineStages = [
  'ingest',
  'schema',
  'profile',
  'foreignKeyInference',
  'suggestions',
  'directMapping',
  'projection',
] as const;

export type PipelineStage = (typeof pipelineStages)[number];

export type PipelineEventType =
  | 'stage.started'
  | 'stage.artifact'
  | 'stage.completed'
  | 'stage.failed'
  | 'pipeline.completed';

export interface PipelineEvent {
  sequence: number;
  type: PipelineEventType;
  stage: PipelineStage | null;
  timestamp: string;
  artifact: string | null;
  counts: Record<string, number> | null;
  message: string | null;
}
