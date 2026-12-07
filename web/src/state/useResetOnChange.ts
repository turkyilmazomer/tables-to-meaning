import { useState } from 'react';

/**
 * Calls `reset` during render when `key` changes (React's "adjust state when a prop changes" pattern), so state that
 * belongs to an earlier selection is gone before the next paint.
 */
export function useResetOnChange(key: string, reset: () => void): void {
  const [seen, setSeen] = useState(key);
  if (key !== seen) {
    setSeen(key);
    reset();
  }
}
