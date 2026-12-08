import { describe, expect, it } from 'vitest';
import { differenceQuestions, measuredWithoutDifference, ontologyWins } from './ontologyDifference';

const report = Object.values(import.meta.glob<string>('../../../docs/query-evaluation.md', { eager: true, query: '?raw', import: 'default' }))[0] ?? '';

/** The "ontology wins" rows of a sample's section of the latest measurement. */
function winsInReport(sampleId: string): string[] {
  const start = report.indexOf(`\n## ${sampleId}\n`);
  if (start < 0) throw new Error(`no section for ${sampleId}`);
  const end = report.indexOf('\n## ', start + 1);
  const section = report.slice(start, end < 0 ? undefined : end);
  return [...section.matchAll(/^\| (\w+)\. .*\| ontology wins \|$/gm)].map((match) => match[1] ?? '');
}

describe('ontology difference', () => {
  it('lists exactly the questions the latest measurement reports as ontology wins', () => {
    for (const sampleId of Object.keys(ontologyWins)) {
      expect(winsInReport(sampleId)).toEqual(ontologyWins[sampleId]);
    }
  });

  it('answers per sample', () => {
    expect([...differenceQuestions('aero')]).toEqual(['a1', 'a10', 'a11']);
    expect(differenceQuestions(null).size).toBe(0);
    expect(measuredWithoutDifference('chinook')).toBe(true);
    expect(measuredWithoutDifference('aero')).toBe(false);
    expect(measuredWithoutDifference('upload')).toBe(false);
  });
});
