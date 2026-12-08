import { useCallback, useEffect, useState } from 'react';
import { runAutoMode } from '../api/guided';
import { fetchLlmPreview, fetchLlmStatus, generateLlmSuggestions, type DataPolicy, type LlmPreview, type LlmStatus } from '../api/llm';

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

export interface LlmProgress {
  done: number;
  total: number;
}

/** AI suggestion status, payload preview, generation with progress, and Auto mode for one session. */
export function useLlm(sessionId: string | null, ready: boolean, onChanged: () => Promise<void>) {
  const [statusState, setStatus] = useState<{ sessionId: string; status: LlmStatus } | null>(null);
  const [preview, setPreview] = useState<LlmPreview | null>(null);
  const [progress, setProgress] = useState<LlmProgress | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const status = sessionId && ready && statusState?.sessionId === sessionId ? statusState.status : null;

  const loadStatus = useCallback(async () => {
    if (!sessionId) return;
    setStatus({ sessionId, status: await fetchLlmStatus(sessionId) });
  }, [sessionId]);

  useEffect(() => {
    if (!sessionId || !ready) return;
    const controller = new AbortController();
    fetchLlmStatus(sessionId, controller.signal)
      .then((loaded) => {
        setStatus({ sessionId, status: loaded });
      })
      .catch((reason: unknown) => {
        if (!controller.signal.aborted) setError(messageOf(reason));
      });
    return () => {
      controller.abort();
    };
  }, [sessionId, ready]);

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

  const openPreview = useCallback(
    (dataPolicy: DataPolicy, model: string | null) =>
      run(async () => {
        if (sessionId) setPreview(await fetchLlmPreview(sessionId, dataPolicy, model));
      }),
    [run, sessionId],
  );

  const generate = useCallback(
    (dataPolicy: DataPolicy, model: string | null) =>
      run(async () => {
        if (!sessionId) return;
        const outcome: { failure: string | null } = { failure: null };
        try {
          await generateLlmSuggestions(sessionId, dataPolicy, model, (event) => {
            if (event.type === 'llm.table') setProgress({ done: event.done, total: event.total });
            if (event.type === 'llm.failed') outcome.failure = event.message ?? event.type;
          });
        } finally {
          setProgress(null);
        }
        if (outcome.failure) throw new Error(outcome.failure);
        await loadStatus();
        await onChanged();
      }),
    [run, sessionId, loadStatus, onChanged],
  );

  const auto = useCallback(
    () =>
      run(async () => {
        if (!sessionId) return;
        await runAutoMode(sessionId);
        await loadStatus();
        await onChanged();
      }),
    [run, sessionId, loadStatus, onChanged],
  );

  return { status, preview, progress, busy, error, openPreview, closePreview: () => { setPreview(null); }, generate, auto };
}
