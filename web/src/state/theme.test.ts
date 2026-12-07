import { afterEach, describe, expect, it, vi } from 'vitest';
import { getTheme, resolveColor, setTheme, subscribeTheme } from './theme';

describe('theme', () => {
  afterEach(() => {
    setTheme('system');
  });

  it('applies and remembers a picked scheme, and follows the system again on "system"', () => {
    const listener = vi.fn();
    const stop = subscribeTheme(listener);

    setTheme('dark');
    expect(document.documentElement.dataset.theme).toBe('dark');
    expect(localStorage.getItem('ttm.theme')).toBe('dark');
    expect(getTheme()).toBe('dark');

    setTheme('system');
    expect(document.documentElement.dataset.theme).toBeUndefined();
    expect(localStorage.getItem('ttm.theme')).toBeNull();
    expect(listener).toHaveBeenCalledTimes(2);
    stop();
  });

  it('falls back when a colour cannot be resolved', () => {
    expect(resolveColor('--not-defined', '#123456')).toBe('#123456');
  });
});
