import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { Ontology, PipelineEvent, Sample, Schema } from '../api/types';
import { useSession } from './useSession';

const api = vi.hoisted(() => ({
  createSession: vi.fn<(sampleId: string) => Promise<string>>(),
  uploadDatabase: vi.fn<(file: File) => Promise<{ sessionId: string; estimatedTriples: number; tripleLimit: number; willTruncate: boolean }>>(),
  fetchSchema: vi.fn<(sessionId: string) => Promise<Schema>>(),
  fetchOntology: vi.fn<(sessionId: string) => Promise<Ontology>>(),
  subscribe: vi.fn<(sessionId: string, onEvent: (event: PipelineEvent) => void, onError: () => void) => () => void>(),
}));

vi.mock('../api/client', () => ({
  createSession: api.createSession,
  uploadDatabase: api.uploadDatabase,
  fetchSchema: api.fetchSchema,
  fetchOntology: api.fetchOntology,
}));
vi.mock('../api/events', () => ({ subscribeToPipelineEvents: api.subscribe }));

const sample: Sample = { id: 'chinook', title: 'Chinook', description: '', license: 'MIT', attribution: '', synthetic: false };
const schema: Schema = { tables: [], foreignKeys: [] };
const ontology: Ontology = { baseIri: 'https://example.org/x/', classes: [], objectProperties: [], dataProperties: [] };

function completed(sequence: number): PipelineEvent {
  return { sequence, type: 'pipeline.completed', stage: null, timestamp: '', artifact: null, counts: null, message: null };
}

beforeEach(() => {
  vi.resetAllMocks();
  api.createSession.mockResolvedValue('session-1');
  api.fetchSchema.mockResolvedValue(schema);
  api.fetchOntology.mockResolvedValue(ontology);
});

describe('useSession', () => {
  it('creates a session, follows its events and loads the results when the pipeline completes', async () => {
    let emit: (event: PipelineEvent) => void = () => undefined;
    const unsubscribe = vi.fn();
    api.subscribe.mockImplementation((_sessionId, onEvent) => {
      emit = onEvent;
      return unsubscribe;
    });
    const { result, unmount } = renderHook(() => useSession());

    act(() => {
      result.current.start(sample);
    });
    await waitFor(() => {
      expect(result.current.state.sessionId).toBe('session-1');
    });
    act(() => {
      emit(completed(1));
    });

    await waitFor(() => {
      expect(result.current.state.ontology).toBe(ontology);
    });
    expect(result.current.state.schema).toBe(schema);
    expect(result.current.state.pipeline?.status).toBe('completed');
    expect(api.subscribe).toHaveBeenCalledWith('session-1', expect.any(Function), expect.any(Function));

    unmount();
    expect(unsubscribe).toHaveBeenCalled();
  });

  it('surfaces errors from session creation', async () => {
    api.createSession.mockRejectedValue(new Error('Unknown sample.'));
    const { result } = renderHook(() => useSession());

    act(() => {
      result.current.start(sample);
    });

    await waitFor(() => {
      expect(result.current.state.error).toBe('Unknown sample.');
    });
    expect(api.subscribe).not.toHaveBeenCalled();
  });

  it('uploads a database, keeps the truncation notice and follows the new session', async () => {
    const upload = { sessionId: 'upload-1', estimatedTriples: 300_000, tripleLimit: 200_000, willTruncate: true };
    api.uploadDatabase.mockResolvedValue(upload);
    api.subscribe.mockReturnValue(() => undefined);
    const { result } = renderHook(() => useSession());

    act(() => {
      result.current.startUpload(new File(['x'], 'shop.sqlite'));
    });

    expect(result.current.state.sample?.title).toBe('shop.sqlite');
    await waitFor(() => {
      expect(result.current.state.sessionId).toBe('upload-1');
    });
    expect(result.current.state.upload).toEqual(upload);
    expect(api.subscribe).toHaveBeenCalledWith('upload-1', expect.any(Function), expect.any(Function));
  });

  it('shows why an upload was rejected', async () => {
    api.uploadDatabase.mockRejectedValue(new Error('The file is not a SQLite database.'));
    const { result } = renderHook(() => useSession());

    act(() => {
      result.current.startUpload(new File(['x'], 'notes.txt'));
    });

    await waitFor(() => {
      expect(result.current.state.error).toBe('The file is not a SQLite database.');
    });
  });

  it('resets to the empty state', async () => {
    api.subscribe.mockReturnValue(() => undefined);
    const { result } = renderHook(() => useSession());
    act(() => {
      result.current.start(sample);
    });
    await waitFor(() => {
      expect(result.current.state.sessionId).toBe('session-1');
    });

    act(() => {
      result.current.reset();
    });

    expect(result.current.state.sample).toBeNull();
  });
});
