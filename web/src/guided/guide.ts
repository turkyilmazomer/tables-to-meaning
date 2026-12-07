import { guidedSteps, type GuidedStep, type SessionOverview, type StepView } from '../api/guided';
import type { MessageKey } from '../i18n';

/** Words a step uses that a newcomer may not know; each has `term.{id}` and `term.{id}.definition` texts. */
export type TermId =
  | 'concept'
  | 'linkTable'
  | 'enumeration'
  | 'label'
  | 'synonym'
  | 'relationship'
  | 'direction'
  | 'transitive'
  | 'functional'
  | 'inverse'
  | 'metric'
  | 'grain'
  | 'knowledgeGraph'
  | 'ablation'
  | 'path'
  | 'whatIf';

/** The terms each step introduces, in the order the step meets them. */
export const stepTerms: Readonly<Record<GuidedStep, readonly TermId[]>> = {
  classifyTables: ['concept', 'linkTable', 'enumeration'],
  nameConcepts: ['label', 'synonym'],
  defineRelationships: ['relationship', 'direction', 'functional', 'transitive', 'inverse'],
  defineMetrics: ['metric', 'grain', 'knowledgeGraph'],
  askQuestions: ['path', 'ablation'],
  breakIt: ['whatIf'],
};

/** What the user should do next in a step, as a message key with its values. */
export interface NextAction {
  key: MessageKey;
  values: Record<string, string | number>;
  /** The step can be completed now: the complete button deserves attention. */
  canComplete: boolean;
}

const decisionSteps: readonly GuidedStep[] = ['classifyTables', 'nameConcepts', 'defineRelationships', 'defineMetrics'];

/** The next thing to do in the viewed step. */
export function nextAction(step: StepView, overview: SessionOverview): NextAction {
  const { answered, total } = step.counter;
  if (step.status === 'completed') {
    const next = nextOpenStep(overview, step.step);
    return next
      ? { key: 'guide.next.goToStep', values: { number: guidedSteps.indexOf(next) + 1 }, canComplete: false }
      : { key: 'guide.next.done', values: {}, canComplete: false };
  }
  if (!decisionSteps.includes(step.step)) {
    return { key: step.step === 'askQuestions' ? 'guide.next.askQuestion' : 'guide.next.breakSomething', values: {}, canComplete: false };
  }
  if (total === 0) {
    return { key: 'guide.next.nothingToDecide', values: {}, canComplete: true };
  }
  if (answered < total) {
    return { key: 'guide.next.pickItem', values: { left: total - answered, total }, canComplete: false };
  }
  return { key: 'guide.next.complete', values: {}, canComplete: true };
}

/** The first step after `step` that is open (current), if any. */
export function nextOpenStep(overview: SessionOverview, step: GuidedStep): GuidedStep | null {
  const after = guidedSteps.slice(guidedSteps.indexOf(step) + 1);
  return after.find((candidate) => overview.steps.find((entry) => entry.step === candidate)?.status === 'current') ?? null;
}

const tipsStorageKey = 'ttm.tips';

/** Whether the user hid the step tips (remembered in this browser). */
export function tipsHidden(storage: Pick<Storage, 'getItem'> = globalThis.localStorage): boolean {
  try {
    return storage.getItem(tipsStorageKey) === 'hidden';
  } catch {
    return false;
  }
}

/** Remembers whether the step tips are hidden. */
export function setTipsHidden(hidden: boolean, storage: Pick<Storage, 'setItem' | 'removeItem'> = globalThis.localStorage): void {
  try {
    if (hidden) storage.setItem(tipsStorageKey, 'hidden');
    else storage.removeItem(tipsStorageKey);
  } catch {
    // Storage can be unavailable (private mode); the choice then lasts for the page only.
  }
}
