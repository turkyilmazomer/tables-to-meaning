import { afterEach, describe, expect, it } from 'vitest';
import { setLocale } from './index';
import { loadSampleCatalog, sampleLang, sampleText } from './sampleContent';
import turkish from './samples.tr.json';

/** The bundled samples' content files, read at test time (the sample folders are the single source). */
const files = import.meta.glob<unknown>('../../../samples/*/{walkthrough,questions,sample}.json', { eager: true, import: 'default' });
const sampleIds = ['chinook', 'northwind', 'aero'];

interface WalkthroughFile {
  steps: { intro: string; items: { explanation: string }[] }[];
  qualityNotes?: { explanation: string }[];
}

interface QuestionsFile {
  questions: { question: string }[];
  scenarios: { title: string; description: string }[];
}

function read(id: string, file: string): unknown {
  const content = files[`../../../samples/${id}/${file}`];
  if (content === undefined) throw new Error(`missing ${id}/${file}`);
  return content;
}

/** Every sample text the UI shows: step intros, walkthrough notes, questions, scenarios and descriptions. */
function shownTexts(): string[] {
  return sampleIds.flatMap((id) => {
    const walkthrough = read(id, 'walkthrough.json') as WalkthroughFile;
    const questions = read(id, 'questions.json') as QuestionsFile;
    return [
      ...walkthrough.steps.flatMap((step) => [step.intro, ...step.items.map((item) => item.explanation)]),
      ...(walkthrough.qualityNotes ?? []).map((note) => note.explanation),
      ...questions.questions.map((question) => question.question),
      ...questions.scenarios.flatMap((scenario) => [scenario.title, scenario.description]),
      (read(id, 'sample.json') as { description: string }).description,
    ];
  });
}

describe('sample content', () => {
  afterEach(() => {
    setLocale('en');
  });

  it('has a Turkish text for every sample text the UI shows, and nothing stale', () => {
    const texts = new Set(shownTexts());
    const catalog: Record<string, string> = turkish;
    expect([...texts].filter((text) => !catalog[text]?.trim())).toEqual([]);
    expect(Object.keys(catalog).filter((text) => !texts.has(text))).toEqual([]);
  });

  it('shows the Turkish text in Turkish once its catalog is loaded, and leaves other texts as they are', async () => {
    expect(sampleText('How many orders are still open?')).toBe('How many orders are still open?');
    setLocale('tr');
    await loadSampleCatalog('tr');
    expect(sampleText('How many orders are still open?')).toBe('Kaç sipariş hâlâ açık?');
    expect(sampleLang('How many orders are still open?')).toBe('tr');
    expect(sampleText('A question I typed myself')).toBe('A question I typed myself');
    expect(sampleLang('A question I typed myself')).toBe('en');
  });
});
