import { describe, expect, it } from 'vitest';
import type { GuidedStep, SessionOverview, StepStatus, StepView } from '../api/guided';
import { guidedSteps } from '../api/guided';
import { isMessageKey } from '../i18n';
import { nextAction, nextOpenStep, setTipsHidden, stepTerms, tipsHidden } from './guide';

function overview(current: GuidedStep): SessionOverview {
  const index = guidedSteps.indexOf(current);
  return {
    sessionId: 's',
    sampleId: 'chinook',
    pipelineStatus: 'completed',
    hasWalkthrough: true,
    currentStep: current,
    steps: guidedSteps.map((step, position) => ({ step, status: (position < index ? 'completed' : position === index ? 'current' : 'locked') })),
  };
}

function view(step: GuidedStep, status: StepStatus, answered: number, total: number): StepView {
  return { step, status, intro: null, counter: { basis: 'walkthrough', matched: 0, compared: 0, skipped: 0, answered, total }, items: [] };
}

describe('nextAction', () => {
  it('asks for the remaining items, then for completing the step', () => {
    expect(nextAction(view('classifyTables', 'current', 3, 10), overview('classifyTables'))).toEqual({ key: 'guide.next.pickItem', values: { left: 7, total: 10 }, canComplete: false });
    expect(nextAction(view('classifyTables', 'current', 10, 10), overview('classifyTables'))).toMatchObject({ key: 'guide.next.complete', canComplete: true });
    expect(nextAction(view('defineMetrics', 'current', 0, 0), overview('defineMetrics'))).toMatchObject({ key: 'guide.next.nothingToDecide', canComplete: true });
  });

  it('points a completed step at the open one, and questions at their own actions', () => {
    expect(nextAction(view('classifyTables', 'completed', 10, 10), overview('defineRelationships'))).toEqual({ key: 'guide.next.goToStep', values: { number: 3 }, canComplete: false });
    expect(nextAction(view('breakIt', 'completed', 0, 0), { ...overview('breakIt'), steps: guidedSteps.map((step) => ({ step, status: 'completed' })) }).key).toBe('guide.next.done');
    expect(nextAction(view('askQuestions', 'current', 0, 0), overview('askQuestions')).key).toBe('guide.next.askQuestion');
    expect(nextAction(view('breakIt', 'current', 0, 0), overview('breakIt')).key).toBe('guide.next.breakSomething');
    expect(nextOpenStep(overview('nameConcepts'), 'nameConcepts')).toBeNull();
  });

  it('has a text for every key it can return, every step line and every term', () => {
    const keys = [
      'guide.next.pickItem', 'guide.next.complete', 'guide.next.nothingToDecide', 'guide.next.goToStep', 'guide.next.done', 'guide.next.askQuestion', 'guide.next.breakSomething',
      ...guidedSteps.flatMap((step) => [`guide.task.${step}`, `guide.how.${step}.1`, `guide.how.${step}.2`, `guide.how.${step}.3`]),
      ...Object.values(stepTerms).flat().flatMap((term) => [`term.${term}`, `term.${term}.definition`]),
    ];
    expect(keys.filter((key) => !isMessageKey(key))).toEqual([]);
  });
});

describe('tips preference', () => {
  it('is remembered, and an unavailable storage counts as shown', () => {
    const values = new Map<string, string>();
    const storage = { getItem: (key: string) => values.get(key) ?? null, setItem: (key: string, value: string) => void values.set(key, value), removeItem: (key: string) => void values.delete(key) };
    expect(tipsHidden(storage)).toBe(false);
    setTipsHidden(true, storage);
    expect(tipsHidden(storage)).toBe(true);
    setTipsHidden(false, storage);
    expect(tipsHidden(storage)).toBe(false);
    const broken = { getItem: () => { throw new Error('denied'); } };
    expect(tipsHidden(broken)).toBe(false);
  });
});
