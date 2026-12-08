/**
 * The ready-made questions where the ontology made the difference in the latest measurement (only the answer with the
 * ontology matched the gold answer), per sample, from docs/query-evaluation.md. A test keeps this list equal to that
 * report, so the app never claims a difference that was not measured.
 */
export const ontologyWins: Readonly<Record<string, readonly string[]>> = {
  aero: ['a1', 'a10', 'a11'],
  chinook: [],
  northwind: [],
};

/** The questions of a sample where the ontology made the difference; empty for samples that were not measured. */
export function differenceQuestions(sampleId: string | null | undefined): ReadonlySet<string> {
  return new Set(sampleId ? (ontologyWins[sampleId] ?? []) : []);
}

/** A bundled sample where no ready-made question showed a difference. */
export function measuredWithoutDifference(sampleId: string | null | undefined): boolean {
  return sampleId !== null && sampleId !== undefined && ontologyWins[sampleId]?.length === 0;
}
