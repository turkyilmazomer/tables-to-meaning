import { useCallback, useEffect, useState } from 'react';
import {
  addMetric as postMetric,
  completeStep,
  dismissMark,
  fetchOverview,
  fetchStep,
  revealSuggestion,
  submitDecision,
  type DecisionValue,
  type GuidedStep,
  type ImpactMark,
  type MetricValue,
  type SessionOverview,
  type StepView,
} from '../api/guided';

const availableSteps: readonly GuidedStep[] = ['classifyTables', 'nameConcepts', 'defineRelationships', 'defineMetrics', 'askQuestions', 'breakIt'];

/** Steps with items to decide; answers in completed ones can still change. */
export const decisionSteps: readonly GuidedStep[] = ['classifyTables', 'nameConcepts', 'defineRelationships', 'defineMetrics'];

/** Pseudo item selected while the user writes a metric of their own. */
export const newMetricTarget = '__new-metric__';

function viewableStep(overview: SessionOverview): GuidedStep | null {
  if (overview.currentStep && availableSteps.includes(overview.currentStep)) return overview.currentStep;
  const completed = overview.steps.filter((step) => step.status === 'completed').map((step) => step.step);
  return completed.at(-1) ?? null;
}

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

/** Guided flow for one session: step bar, current step items, decisions, suggestions and completion. */
export function useGuided(sessionId: string | null, ready: boolean, onOntologyChanged: () => void) {
  // Each piece of state remembers the session it belongs to, so a new session never shows stale data.
  const [overviewState, setOverview] = useState<SessionOverview | null>(null);
  const [viewed, setViewed] = useState<{ sessionId: string; step: GuidedStep | null } | null>(null);
  const [stepState, setStepState] = useState<{ sessionId: string; view: StepView } | null>(null);
  const [selected, setSelected] = useState<{ sessionId: string; target: string | null } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [impact, setImpact] = useState<{ step: GuidedStep; target: string; marks: ImpactMark[] } | null>(null);

  const active = sessionId !== null && ready;
  const overview = active && overviewState?.sessionId === sessionId ? overviewState : null;
  const viewedStep = active && viewed?.sessionId === sessionId ? viewed.step : null;
  const step = active && stepState?.sessionId === sessionId ? stepState.view : null;
  const selectedTarget = active && selected?.sessionId === sessionId ? selected.target : null;

  const setViewedStep = useCallback(
    (next: GuidedStep | null) => {
      if (sessionId) setViewed({ sessionId, step: next });
    },
    [sessionId],
  );
  const setSelectedTarget = useCallback(
    (target: string | null) => {
      if (sessionId) setSelected({ sessionId, target });
    },
    [sessionId],
  );
  const setStep = useCallback(
    (view: StepView) => {
      if (sessionId) setStepState({ sessionId, view });
    },
    [sessionId],
  );

  useEffect(() => {
    if (!sessionId || !ready) return;
    const controller = new AbortController();
    fetchOverview(sessionId, controller.signal)
      .then((loaded) => {
        setOverview(loaded);
        setViewed({ sessionId, step: viewableStep(loaded) });
      })
      .catch((reason: unknown) => {
        if (!controller.signal.aborted) setError(messageOf(reason));
      });
    return () => {
      controller.abort();
    };
  }, [sessionId, ready]);

  useEffect(() => {
    if (!sessionId || !viewedStep) return;
    const controller = new AbortController();
    fetchStep(sessionId, viewedStep, controller.signal)
      .then((loaded) => {
        setStepState({ sessionId, view: loaded });
      })
      .catch((reason: unknown) => {
        if (!controller.signal.aborted) setError(messageOf(reason));
      });
    return () => {
      controller.abort();
    };
  }, [sessionId, viewedStep]);

  const run = useCallback(
    async (action: () => Promise<void>) => {
      setBusy(true);
      setError(null);
      try {
        await action();
        onOntologyChanged();
      } catch (reason: unknown) {
        setError(messageOf(reason));
      } finally {
        setBusy(false);
      }
    },
    [onOntologyChanged],
  );

  const reloadStep = useCallback(async () => {
    if (!sessionId || !viewedStep) return;
    setStep(await fetchStep(sessionId, viewedStep));
  }, [sessionId, viewedStep, setStep]);

  const decide = useCallback(
    (answer: Partial<DecisionValue>) => {
      if (!sessionId || !viewedStep || !selectedTarget) return Promise.resolve();
      return run(async () => {
        const decided = await submitDecision(sessionId, viewedStep, selectedTarget, answer);
        setImpact(decided.impact ? { step: viewedStep, target: selectedTarget, marks: decided.impact } : null);
        await reloadStep();
      });
    },
    [run, reloadStep, sessionId, viewedStep, selectedTarget],
  );

  /** Keeps a marked decision as it is ("still correct"). */
  const dismiss = useCallback(() => {
    if (!sessionId || !viewedStep || !selectedTarget) return Promise.resolve();
    return run(async () => {
      await dismissMark(sessionId, viewedStep, selectedTarget);
      await reloadStep();
    });
  }, [run, reloadStep, sessionId, viewedStep, selectedTarget]);

  const skip = useCallback(() => {
    if (!sessionId || !viewedStep || !selectedTarget) return Promise.resolve();
    return run(async () => {
      await revealSuggestion(sessionId, viewedStep, selectedTarget);
      await reloadStep();
    });
  }, [run, reloadStep, sessionId, viewedStep, selectedTarget]);

  const complete = useCallback(() => {
    if (!sessionId || !viewedStep) return Promise.resolve();
    return run(async () => {
      await completeStep(sessionId, viewedStep);
      const loaded = await fetchOverview(sessionId);
      setOverview(loaded);
      const next = viewableStep(loaded);
      setSelectedTarget(null);
      if (next === viewedStep) await reloadStep();
      else setViewedStep(next);
    });
  }, [run, reloadStep, sessionId, viewedStep, setSelectedTarget, setViewedStep]);

  const selectStep = useCallback(
    (target: GuidedStep) => {
      const status = overview?.steps.find((candidate) => candidate.step === target)?.status;
      if (status === 'completed' || status === 'current') {
        setSelectedTarget(null);
        setViewedStep(target);
      }
    },
    [overview, setSelectedTarget, setViewedStep],
  );

  /** Reloads the overview and the viewed step after changes made elsewhere (AI suggestions, Auto mode). */
  const reload = useCallback(async () => {
    if (!sessionId) return;
    const loaded = await fetchOverview(sessionId);
    setOverview(loaded);
    const next = viewableStep(loaded);
    if (next === viewedStep) await reloadStep();
    else setViewedStep(next);
  }, [sessionId, viewedStep, reloadStep, setViewedStep]);

  /** Adds a metric of the user's own (step 4) and selects it. */
  const addMetric = useCallback(
    (metric: MetricValue) => {
      if (!sessionId) return Promise.resolve();
      return run(async () => {
        const added = await postMetric(sessionId, metric);
        await reloadStep();
        setSelectedTarget(added.targetId);
      });
    },
    [run, reloadStep, sessionId, setSelectedTarget],
  );

  const selectedItem = step?.items.find((item) => item.targetId === selectedTarget) ?? null;
  const addingMetric = selectedTarget === newMetricTarget;
  const lastImpact = impact !== null && impact.step === viewedStep && impact.target === selectedTarget ? impact.marks : null;

  return { overview, step, selectedItem, addingMetric, busy, error, lastImpact, decide, dismiss, skip, complete, selectStep, selectItem: setSelectedTarget, reload, addMetric };
}
