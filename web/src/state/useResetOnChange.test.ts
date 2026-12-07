import { renderHook } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { useResetOnChange } from './useResetOnChange';

describe('useResetOnChange', () => {
  it('resets only when the key changes', () => {
    const reset = vi.fn();
    const { rerender } = renderHook(({ key }) => {
      useResetOnChange(key, reset);
    }, { initialProps: { key: 'askQuestions|a1' } });

    rerender({ key: 'askQuestions|a1' });
    expect(reset).not.toHaveBeenCalled();
    rerender({ key: 'askQuestions|a2' });
    rerender({ key: 'breakIt|a2' });
    expect(reset).toHaveBeenCalledTimes(2);
  });
});
