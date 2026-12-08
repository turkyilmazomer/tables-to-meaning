import { useCallback, useEffect, useState } from 'react';
import { askQuestion, breakIt, fetchQuestions, type AnswerView, type AskRequest, type BreakRequest, type BreakView, type QuestionsView } from '../api/query';

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

/** Step 5 and 6 for one session: the questions, the answer shown, and Break it results and changes kept. */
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
  const [keptSession, setKeptSession] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const questions = sessionId && state?.sessionId === sessionId ? state.questions : null;
  const answer = sessionId && answerState?.sessionId === sessionId ? answerState.view : null;
  const broken = sessionId && brokenState?.sessionId === sessionId ? brokenState.view : null;
  const kept = sessionId !== null && keptSession === sessionId;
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

  /** Runs one request with the busy flag set; resolves to whether it succeeded (a failure is shown as the error). */
  const run = useCallback(async (action: () => Promise<void>) => {
    setBusy(true);
    setError(null);
    try {
      await action();
      return true;
    } catch (reason: unknown) {
      setError(messageOf(reason));
      return false;
    } finally {
      setBusy(false);
    }
  }, []);

  const ask = useCallback(
    async (request: AskRequest) => {
      if (!sessionId) return;
      await run(async () => {
        setAnswer(await askQuestion(sessionId, request));
        await reload();
      });
    },
    [run, reload, sessionId, setAnswer],
  );

  const showAnswer = useCallback(
    (id: string) => {
      setAnswer(questions?.history.find((candidate) => candidate.id === id) ?? null);
    },
    [questions, setAnswer],
  );

  const runBreak = useCallback(
    async (request: BreakRequest) => {
      if (!sessionId) return;
      await run(async () => {
        setBroken(await breakIt(sessionId, request));
      });
    },
    [run, sessionId, setBroken],
  );

  /** Keeps a Break it change: `save` stores it, then the questions reload. Resolves to whether it was saved. */
  const keepBreak = useCallback(
    async (save: () => Promise<void>) => {
      if (!sessionId) return false;
      const saved = await run(async () => {
        await save();
        await reload();
        setBroken(null);
      });
      if (saved) setKeptSession(sessionId);
      return saved;
    },
    [run, reload, sessionId, setBroken],
  );

  return {
    questions: active ? questions : null,
    answer: active ? answer : null,
    broken: active ? broken : null,
    /** A Break it change was kept in this session (cleared when another run starts). */
    kept: active && kept,
    busy,
    error,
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
    keepBreak,
    clearBreak: () => {
      setBroken(null);
      setKeptSession(null);
    },
    reload,
  };
}
