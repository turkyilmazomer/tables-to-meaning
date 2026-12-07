import { useCallback, useEffect, useState } from 'react';
import { askQuestion, breakIt, fetchQuestions, type AnswerView, type AskRequest, type BreakRequest, type BreakView, type QuestionsView } from '../api/query';

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

/**
 * Step 5 and 6 for one session: the questions, the answer shown, Break it results and a key the user brings. The key
 * lives in memory only: it is sent with each request that needs it and never stored.
 */
export function useQueries(sessionId: string | null, available: boolean) {
  const [state, setState] = useState<{
    sessionId: string;
    questions: QuestionsView;
  } | null>(null);
  const [answerState, setAnswerState] = useState<{
    sessionId: string;
    view: AnswerView | null;
  } | null>(null);
  const [brokenState, setBrokenState] = useState<{
    sessionId: string;
    view: BreakView | null;
  } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [apiKey, setApiKey] = useState('');

  const questions = sessionId && state?.sessionId === sessionId ? state.questions : null;
  const answer = sessionId && answerState?.sessionId === sessionId ? answerState.view : null;
  const broken = sessionId && brokenState?.sessionId === sessionId ? brokenState.view : null;
  const active = sessionId !== null && available;
  const setAnswer = useCallback(
    (view: AnswerView | null) => {
      if (sessionId) setAnswerState({ sessionId, view });
    },
    [sessionId],
  );
  const setBroken = useCallback(
    (view: BreakView | null) => {
      if (sessionId) setBrokenState({ sessionId, view });
    },
    [sessionId],
  );

  useEffect(() => {
    if (!sessionId || !available) return;
    const controller = new AbortController();
    fetchQuestions(sessionId, controller.signal)
      .then((loaded) => {
        setState({ sessionId, questions: loaded });
      })
      .catch((reason: unknown) => {
        if (!controller.signal.aborted) setError(messageOf(reason));
      });
    return () => {
      controller.abort();
    };
  }, [sessionId, available]);

  const reload = useCallback(async () => {
    if (!sessionId) return;
    setState({ sessionId, questions: await fetchQuestions(sessionId) });
  }, [sessionId]);

  const run = useCallback(async (action: () => Promise<void>) => {
    setBusy(true);
    setError(null);
    try {
      await action();
    } catch (reason: unknown) {
      setError(messageOf(reason));
    } finally {
      setBusy(false);
    }
  }, []);

  const ask = useCallback(
    (request: AskRequest) => {
      if (!sessionId) return Promise.resolve();
      return run(async () => {
        setAnswer(await askQuestion(sessionId, request, apiKey.trim() || null));
        await reload();
      });
    },
    [run, reload, sessionId, apiKey, setAnswer],
  );

  const showAnswer = useCallback(
    (id: string) => {
      setAnswer(questions?.history.find((candidate) => candidate.id === id) ?? null);
    },
    [questions, setAnswer],
  );

  const runBreak = useCallback(
    (request: BreakRequest) => {
      if (!sessionId) return Promise.resolve();
      return run(async () => {
        setBroken(await breakIt(sessionId, request, apiKey.trim() || null));
      });
    },
    [run, sessionId, apiKey, setBroken],
  );

  return {
    questions: active ? questions : null,
    answer: active ? answer : null,
    broken: active ? broken : null,
    busy,
    error,
    apiKey,
    setApiKey,
    ask,
    showAnswer,
    /** Shows an answer that arrived from elsewhere (the user's agent) and reloads the list it belongs to. */
    showLive: (view: AnswerView) => {
      setAnswer(view);
      void reload();
    },
    closeAnswer: () => {
      setAnswer(null);
    },
    runBreak,
    clearBreak: () => {
      setBroken(null);
    },
    reload,
  };
}
