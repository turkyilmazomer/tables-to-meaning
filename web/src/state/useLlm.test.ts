import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { LlmEvent, LlmStatus } from '../api/llm';
import { useLlm } from './useLlm';

const llm = vi.hoisted(() => ({ fetchLlmStatus: vi.fn(), fetchLlmPreview: vi.fn(), generateLlmSuggestions: vi.fn() }));
const guided = vi.hoisted(() => ({ runAutoMode: vi.fn() }));
vi.mock('../api/llm', async (importOriginal) => ({ ...(await importOriginal<object>()), ...llm }));
vi.mock('../api/guided', async (importOriginal) => ({ ...(await importOriginal<object>()), ...guided }));

const status: LlmStatus = { configured: null, run: null, aiTables: 0, aiReferences: 0, canGenerate: true, models: [] };

function event(type: LlmEvent['type'], overrides: Partial<LlmEvent> = {}): LlmEvent {
  return { type, table: null, done: 0, total: 0, servedModel: null, errors: 0, message: null, run: null, ...overrides };
}

beforeEach(() => {
  vi.resetAllMocks();
  llm.fetchLlmStatus.mockResolvedValue(status);
});

describe('useLlm', () => {
  it('loads the status once the session is ready', async () => {
    const { result, rerender } = renderHook(({ ready }) => useLlm('s1', ready, vi.fn()), { initialProps: { ready: false } });
    expect(result.current.status).toBeNull();

    rerender({ ready: true });

    await waitFor(() => {
      expect(result.current.status).toEqual(status);
    });
    expect(llm.fetchLlmStatus).toHaveBeenCalledTimes(1);
  });

  it('reports progress while generating, then reloads status and the guided flow', async () => {
    const onChanged = vi.fn().mockResolvedValue(undefined);
    llm.generateLlmSuggestions.mockImplementation((_session: string, _policy: string, _model: string | null, onEvent: (event: LlmEvent) => void) => {
      onEvent(event('llm.table', { done: 1, total: 2 }));
      onEvent(event('llm.completed'));
      return Promise.resolve();
    });
    const { result } = renderHook(() => useLlm('s1', true, onChanged));
    await waitFor(() => {
      expect(result.current.status).not.toBeNull();
    });

    await act(() => result.current.generate('schemaOnly', 'claude-opus-5-5'));

    expect(llm.generateLlmSuggestions).toHaveBeenCalledWith('s1', 'schemaOnly', 'claude-opus-5-5', expect.any(Function));
    expect(result.current.progress).toBeNull();
    expect(result.current.error).toBeNull();
    expect(llm.fetchLlmStatus).toHaveBeenCalledTimes(2);
    expect(onChanged).toHaveBeenCalledOnce();
  });

  it('shows the server message when generation fails', async () => {
    const onChanged = vi.fn();
    llm.generateLlmSuggestions.mockImplementation((_s: string, _p: string, _m: string | null, onEvent: (event: LlmEvent) => void) => {
      onEvent(event('llm.failed', { message: 'No AI provider is configured.' }));
      return Promise.resolve();
    });
    const { result } = renderHook(() => useLlm('s1', true, onChanged));

    await act(() => result.current.generate('full', null));

    expect(result.current.error).toBe('No AI provider is configured.');
    expect(onChanged).not.toHaveBeenCalled();
  });

  it('opens and closes the preview, and runs Auto mode', async () => {
    const onChanged = vi.fn().mockResolvedValue(undefined);
    llm.fetchLlmPreview.mockResolvedValue({ tables: [] });
    guided.runAutoMode.mockResolvedValue({});
    const { result } = renderHook(() => useLlm('s1', true, onChanged));

    await act(() => result.current.openPreview('full', 'claude-opus-5-5'));
    expect(result.current.preview).toEqual({ tables: [] });
    expect(llm.fetchLlmPreview).toHaveBeenCalledWith('s1', 'full', 'claude-opus-5-5');
    act(() => {
      result.current.closePreview();
    });
    await act(() => result.current.auto());

    expect(result.current.preview).toBeNull();
    expect(guided.runAutoMode).toHaveBeenCalledWith('s1');
    expect(onChanged).toHaveBeenCalledOnce();
  });
});
