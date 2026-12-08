import { useEffect, useRef } from 'react';
import type { AnswerView } from '../api/query';

/** A decision the assistant made, or a step it completed (no item), through the MCP build tools. */
export interface AgentDecisionEvent {
  step: string;
  targetId: string | null;
}

/**
 * Listens to a live feed of an agent's activity (server-sent events) while a URL is given: every added or updated
 * answer goes to onAnswer, every decision or completed step to onDecision. The browser reconnects by itself when the
 * connection drops.
 */
export function useAgentFeed(url: string | null, onAnswer: (answer: AnswerView) => void, onDecision?: (event: AgentDecisionEvent) => void): void {
  const answerCallback = useRef(onAnswer);
  const decisionCallback = useRef(onDecision);
  useEffect(() => {
    answerCallback.current = onAnswer;
    decisionCallback.current = onDecision;
  }, [onAnswer, onDecision]);

  useEffect(() => {
    if (!url || typeof EventSource === 'undefined') return;
    const source = new EventSource(url);
    const answerListener = (event: MessageEvent<string>) => {
      answerCallback.current(JSON.parse(event.data) as AnswerView);
    };
    const decisionListener = (event: MessageEvent<string>) => {
      decisionCallback.current?.(JSON.parse(event.data) as AgentDecisionEvent);
    };
    source.addEventListener('answer', answerListener);
    source.addEventListener('decision', decisionListener);
    return () => {
      source.removeEventListener('answer', answerListener);
      source.removeEventListener('decision', decisionListener);
      source.close();
    };
  }, [url]);
}
