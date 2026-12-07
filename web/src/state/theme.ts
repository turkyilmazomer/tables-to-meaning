import { useSyncExternalStore } from 'react';

/** The colour scheme the user picked; "system" follows the operating system. */
export type ThemeChoice = 'system' | 'light' | 'dark';

export const themeChoices: readonly ThemeChoice[] = ['system', 'light', 'dark'];

const storageKey = 'ttm.theme';
const darkQuery = '(prefers-color-scheme: dark)';
const listeners = new Set<() => void>();

function isThemeChoice(value: string | null): value is ThemeChoice {
  return value !== null && (themeChoices as readonly string[]).includes(value);
}

function readStored(): ThemeChoice {
  try {
    const stored = globalThis.localStorage.getItem(storageKey);
    return isThemeChoice(stored) ? stored : 'system';
  } catch {
    return 'system';
  }
}

let current: ThemeChoice = readStored();

function apply(choice: ThemeChoice): void {
  const root = document.documentElement;
  if (choice === 'system') delete root.dataset.theme;
  else root.dataset.theme = choice;
}

function notify(): void {
  listeners.forEach((listener) => {
    listener();
  });
}

/** Applies the stored choice to the page and follows system changes; called once at start-up. */
export function initTheme(): void {
  apply(current);
  if (typeof globalThis.matchMedia === 'function') {
    globalThis.matchMedia(darkQuery).addEventListener('change', () => {
      if (current === 'system') notify();
    });
  }
}

export function getTheme(): ThemeChoice {
  return current;
}

/** Picks a colour scheme and remembers it in this browser. */
export function setTheme(choice: ThemeChoice): void {
  current = choice;
  try {
    if (choice === 'system') globalThis.localStorage.removeItem(storageKey);
    else globalThis.localStorage.setItem(storageKey, choice);
  } catch {
    // Storage can be unavailable (private mode); the choice then lasts for the page only.
  }
  apply(choice);
  notify();
}

/** Called when the colours on screen change: a new choice, or the system scheme while following the system. */
export function subscribeTheme(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** The current choice, re-rendering when it changes. */
export function useTheme(): ThemeChoice {
  return useSyncExternalStore(subscribeTheme, getTheme);
}

/**
 * The computed colour of a CSS custom property. The tokens use light-dark(), which only the browser resolves, so the
 * value is read from an element that uses it (for canvas drawing such as the graph). Falls back where nothing resolves.
 */
export function resolveColor(name: string, fallback: string): string {
  const root = document.documentElement;
  const probe = document.createElement('span');
  probe.style.display = 'none';
  probe.style.color = `var(${name})`;
  root.appendChild(probe);
  const value = getComputedStyle(probe).color.trim();
  probe.remove();
  return /^(rgb|hsl|#|color\()/.test(value) && !value.includes('var(') ? value : fallback;
}
