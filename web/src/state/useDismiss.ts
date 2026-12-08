import { useEffect, type RefObject } from 'react';

/**
 * Closes something that is open (a menu, a popover) on a pointer press outside the given elements and on Escape.
 * On Escape, focus returns to the first element (the button that opened it).
 */
export function useDismiss(open: boolean, inside: readonly RefObject<HTMLElement | null>[], onClose: () => void): void {
  useEffect(() => {
    if (!open) return;
    const onPointerDown = (event: PointerEvent) => {
      const target = event.target as Node | null;
      if (target && !inside.some((ref) => ref.current?.contains(target))) onClose();
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      onClose();
      inside[0]?.current?.focus();
    };
    document.addEventListener('pointerdown', onPointerDown);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('pointerdown', onPointerDown);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [open, inside, onClose]);
}
