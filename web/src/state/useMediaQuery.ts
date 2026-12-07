import { useSyncExternalStore } from 'react';

/** Whether a CSS media query matches now; re-renders when it changes (false where matchMedia is missing). */
export function useMediaQuery(query: string): boolean {
  return useSyncExternalStore(
    (onChange) => {
      if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return () => undefined;
      const media = window.matchMedia(query);
      media.addEventListener('change', onChange);
      return () => {
        media.removeEventListener('change', onChange);
      };
    },
    () => typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia(query).matches,
    () => false,
  );
}

/** Phones and tablets: the layout shows one area at a time (phones) or the steps beside one area (tablets). */
export const narrowLayoutQuery = '(max-width: 1100px)';
