import { useEffect, useRef } from 'react';
import type { AnswerView } from '../api/query';

/**
 * Listens to a live feed of agent answers (server-sent events) while a URL is given: every added or updated answer is
 * passed to the callback. The browser reconnects by itself when the connection drops.
 */
export function useAgentFeed(url: string | null, onAnswer: (answer: AnswerView) => void): void {
  const callback = useRef(onAnswer);
  useEffect(() => {
    callback.current = onAnswer;
  }, [onAnswer]);

  useEffect(() => {
    if (!url || typeof EventSource === 'undefined') return;
    const source = new EventSource(url);
    const listener = (event: MessageEvent<string>) => {
      callback.current(JSON.parse(event.data) as AnswerView);
    };
    source.addEventListener('answer', listener);
    return () => {
      source.removeEventListener('answer', listener);
      source.close();
    };
  }, [url]);
}
