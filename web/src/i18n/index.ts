import en from './en.json';
import tr from './tr.json';

/** Every UI string key. Adding a locale means adding a JSON file with the same keys (a test checks it). */
export type MessageKey = keyof typeof en;

export type Locale = 'en' | 'tr';

/** The locales the UI offers, in the order the switch shows them. */
export const locales: readonly Locale[] = ['en', 'tr'];

const catalogs: Readonly<Record<Locale, Readonly<Record<MessageKey, string>>>> = { en, tr };
const storageKey = 'ttm.lang';
const listeners = new Set<() => void>();

function isLocale(value: string | null | undefined): value is Locale {
  return value === 'en' || value === 'tr';
}

/**
 * The locale to start with: the user's earlier choice (remembered in this browser) wins; otherwise Turkish when the
 * browser prefers Turkish, else English.
 */
export function initialLocale(
  storage: Pick<Storage, 'getItem'> | null = typeof localStorage === 'undefined' ? null : localStorage,
  languages: readonly string[] = typeof navigator === 'undefined' ? [] : navigator.languages,
): Locale {
  try {
    const chosen = storage?.getItem(storageKey);
    if (isLocale(chosen)) return chosen;
  } catch {
    // Storage can be unavailable (private mode); fall back to the browser's languages.
  }
  return languages.some((language) => language.toLowerCase().startsWith('tr')) ? 'tr' : 'en';
}

let current: Locale = initialLocale();

/** The locale the UI is shown in. */
export function getLocale(): Locale {
  return current;
}

/** Switches the UI language, remembers the choice and tells subscribers (the app re-renders). */
export function setLocale(locale: Locale): void {
  current = locale;
  try {
    localStorage.setItem(storageKey, locale);
  } catch {
    // The choice then lasts for this page only.
  }
  if (typeof document !== 'undefined') document.documentElement.lang = locale;
  listeners.forEach((listener) => {
    listener();
  });
}

let version = 0;

/**
 * What the UI's texts depend on: the locale, and a counter that moves when a catalog for it finishes loading (the
 * snapshot for useSyncExternalStore).
 */
export function getLocaleSnapshot(): string {
  return `${current}:${String(version)}`;
}

/** Tells subscribers that texts changed without a locale change (a catalog finished loading). */
export function refreshLocale(): void {
  version += 1;
  listeners.forEach((listener) => {
    listener();
  });
}

/** Subscribes to locale changes (for useSyncExternalStore). */
export function subscribeLocale(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** Returns true when a string is a known message key. */
export function isMessageKey(key: string): key is MessageKey {
  return Object.hasOwn(en, key);
}

/**
 * Returns the UI text for a key in the current locale, replacing `{name}` placeholders with values.
 * UI strings must never be hard-coded in components.
 */
export function t(key: MessageKey, values: Readonly<Record<string, string | number>> = {}): string {
  return catalogs[current][key].replace(/\{(\w+)\}/g, (placeholder, name: string) =>
    Object.hasOwn(values, name) ? String(values[name]) : placeholder,
  );
}

/** A number written the way the current locale writes it (1,234.5 in English, 1.234,5 in Turkish). */
export function formatNumber(value: number, options: Intl.NumberFormatOptions = {}): string {
  return value.toLocaleString(current === 'tr' ? 'tr-TR' : 'en-US', options);
}

const numeric = /^-?\d+(\.\d+)?$/;

/**
 * The text of a server error: its code worded from the resources (`error.{code}`), numeric parameters written in the
 * current locale; the server's English title when the code is missing or unknown.
 */
export function errorText(code: string | null | undefined, parameters: Readonly<Record<string, string>> | null | undefined, fallback: string): string {
  const key = code ? `error.${code}` : '';
  if (!isMessageKey(key)) return fallback;
  const values = Object.fromEntries(
    Object.entries(parameters ?? {}).map(([name, value]) => [name, numeric.test(value) ? formatNumber(Number(value)) : value]),
  );
  return t(key, values);
}

if (typeof document !== 'undefined') document.documentElement.lang = current;
