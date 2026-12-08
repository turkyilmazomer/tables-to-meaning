import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useStages } from '../components/QueryTraceView';
import { answer, breakView, questionsView } from '../test/queryFixtures';
import { useQueries } from './useQueries';

const query = vi.hoisted(() => ({ fetchQuestions: vi.fn(), askQuestion: vi.fn(), breakIt: vi.fn() }));
vi.mock('../api/query', async (importOriginal) => ({ ...(await importOriginal<object>()), ...query }));

beforeEach(() => {
  vi.resetAllMocks();
  query.fetchQuestions.mockResolvedValue(questionsView);
});

describe('useQueries', () => {
  it('loads the questions once step 5 is available, asks and runs Break it', async () => {
    query.askQuestion.mockResolvedValue(answer);
    query.breakIt.mockResolvedValue(breakView);
    const { result, rerender } = renderHook(({ available }) => useQueries('s1', available), { initialProps: { available: false } });
    expect(result.current.questions).toBeNull();

    rerender({ available: true });
    await waitFor(() => {
      expect(result.current.questions).toEqual(questionsView);
    });

    await act(() => result.current.ask({ question: 'Q?', ablation: true }));
    expect(query.askQuestion).toHaveBeenCalledWith('s1', { question: 'Q?', ablation: true });
    expect(result.current.answer).toEqual(answer);

    await act(() => result.current.runBreak({ askedId: 'q1', scenarioId: 'x' }));
    expect(query.breakIt).toHaveBeenCalledWith('s1', { askedId: 'q1', scenarioId: 'x' });
    expect(result.current.broken).toEqual(breakView);

    act(() => {
      result.current.clearBreak();
      result.current.closeAnswer();
    });
    expect(result.current.broken).toBeNull();
    expect(result.current.answer).toBeNull();
    act(() => {
      result.current.showAnswer('q1');
    });
    expect(result.current.answer?.id).toBe('q1');
  });

  it('reports errors and keeps answers per session', async () => {
    query.askQuestion.mockRejectedValue(new Error('No free questions are left today.'));
    const initialProps: { session: string | null } = { session: 's1' };
    const { result, rerender } = renderHook(({ session }) => useQueries(session, true), { initialProps });
    await waitFor(() => {
      expect(result.current.questions).not.toBeNull();
    });

    await act(() => result.current.ask({ questionId: 'c2', ablation: true }));
    expect(result.current.error).toBe('No free questions are left today.');
    expect(query.askQuestion).toHaveBeenCalledWith('s1', { questionId: 'c2', ablation: true });

    rerender({ session: null });
    expect(result.current.questions).toBeNull();
    await act(() => result.current.ask({ question: 'x', ablation: false }));
    await act(() => result.current.runBreak({}));
    expect(query.askQuestion).toHaveBeenCalledTimes(1);
  });
});

describe('useQueries: keeping a Break it change', () => {
  it('saves the change, reloads the questions and says it was kept; a failure stays as the error', async () => {
    query.breakIt.mockResolvedValue(breakView);
    const { result } = renderHook(() => useQueries('s1', true));
    await waitFor(() => {
      expect(result.current.questions).not.toBeNull();
    });
    await act(() => result.current.runBreak({ askedId: 'q1', scenarioId: 'x' }));

    const failing = vi.fn().mockRejectedValue(new Error('That session has expired.'));
    let saved: boolean | undefined;
    await act(async () => {
      saved = await result.current.keepBreak(failing);
    });
    expect(saved).toBe(false);
    expect(result.current.error).toBe('That session has expired.');
    expect(result.current.broken).toEqual(breakView);
    expect(result.current.kept).toBe(false);
    expect(result.current.busy).toBe(false);

    const save = vi.fn().mockResolvedValue(undefined);
    await act(async () => {
      saved = await result.current.keepBreak(save);
    });
    expect(saved).toBe(true);
    expect(save).toHaveBeenCalledTimes(1);
    expect(query.fetchQuestions).toHaveBeenCalledTimes(2);
    expect(result.current.error).toBeNull();
    expect(result.current.broken).toBeNull();
    expect(result.current.kept).toBe(true);

    act(() => {
      result.current.clearBreak();
    });
    expect(result.current.kept).toBe(false);
  });
});

describe('useStages', () => {
  it('reveals the stages one by one and replays', () => {
    vi.useFakeTimers();
    try {
      const { result, rerender } = renderHook(({ key }) => useStages(key), { initialProps: { key: 'a' } });
      expect(result.current.stage).toBe(1);
      act(() => {
        vi.advanceTimersByTime(2000);
      });
      expect(result.current.stage).toBe(4);

      rerender({ key: 'b' });
      expect(result.current.stage).toBe(1);
      act(() => {
        vi.advanceTimersByTime(2000);
        result.current.replay();
      });
      expect(result.current.stage).toBe(1);
    } finally {
      vi.useRealTimers();
    }
  });

  it('shows everything at once when the user prefers reduced motion', () => {
    vi.stubGlobal('matchMedia', vi.fn().mockReturnValue({ matches: true }));
    try {
      const { result } = renderHook(() => useStages('a'));
      expect(result.current.stage).toBe(4);
    } finally {
      vi.unstubAllGlobals();
    }
  });
});
