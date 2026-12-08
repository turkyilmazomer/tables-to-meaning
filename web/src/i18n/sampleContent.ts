import { getLocale, type Locale } from './index';
import turkish from './samples.tr.json';

/**
 * Translations of the bundled samples' texts (walkthrough notes, step intros, ready-made questions, Break it scenarios,
 * sample descriptions), keyed by the English text the API sends. The sample files stay the single source in English; a
 * test checks that every text in them has a Turkish entry. Texts without an entry (your own questions, model output)
 * are shown as they are.
 */
const catalogs: Readonly<Partial<Record<Locale, Readonly<Record<string, string>>>>> = { tr: turkish };

/** The text in the UI's language when a translation exists, otherwise unchanged. */
export function sampleText(text: string): string {
  return catalogs[getLocale()]?.[text] ?? text;
}

/** The language the text is shown in, for the lang attribute. */
export function sampleLang(text: string): Locale {
  return catalogs[getLocale()]?.[text] === undefined ? 'en' : getLocale();
}
