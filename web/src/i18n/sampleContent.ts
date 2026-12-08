import { getLocale, refreshLocale, subscribeLocale, type Locale } from './index';

/**
 * Translations of the bundled samples' texts (walkthrough notes, step intros, ready-made questions, Break it scenarios,
 * sample descriptions), keyed by the English text the API sends. The sample files stay the single source in English; a
 * test checks that every text in them has a Turkish entry. Texts without an entry (your own questions, model output)
 * are shown as they are. The Turkish catalog is loaded only when Turkish is chosen; until then texts stay in English.
 */
const catalogs: Partial<Record<Locale, Readonly<Record<string, string>>>> = {};
let loading: Promise<void> | null = null;

/** Loads the catalog of a locale (only Turkish has one) and re-renders the texts once it is there. */
export function loadSampleCatalog(locale: Locale = getLocale()): Promise<void> {
  if (locale !== 'tr' || catalogs.tr) return Promise.resolve();
  loading ??= import('./samples.tr.json').then((module) => {
    catalogs.tr = module.default;
    refreshLocale();
  });
  return loading;
}

void loadSampleCatalog();
subscribeLocale(() => {
  void loadSampleCatalog();
});

/** The text in the UI's language when a translation exists, otherwise unchanged. */
export function sampleText(text: string): string {
  return catalogs[getLocale()]?.[text] ?? text;
}

/** The language the text is shown in, for the lang attribute. */
export function sampleLang(text: string): Locale {
  return catalogs[getLocale()]?.[text] === undefined ? 'en' : getLocale();
}
