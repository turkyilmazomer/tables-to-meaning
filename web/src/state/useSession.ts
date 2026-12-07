import { useCallback, useEffect, useReducer, useRef } from 'react';
import { ApiError, createSession, fetchOntology, fetchSchema, uploadDatabase, type UploadedSession } from '../api/client';
import { t } from '../i18n';
import { fetchOverview } from '../api/guided';
import { subscribeToPipelineEvents } from '../api/events';
import type { Ontology, PipelineEvent, Sample, Schema } from '../api/types';
import { completedPipelineState, initialPipelineState, pipelineReducer, type PipelineState } from './pipelineReducer';

export interface SessionState {
  sample: Sample | null;
  sessionId: string | null;
  pipeline: PipelineState | null;
  schema: Schema | null;
  ontology: Ontology | null;
  error: string | null;
  connectionLost: boolean;
  expired: boolean;
  /** For an uploaded database: the triple estimate and whether the knowledge graph will be truncated. */
  upload: UploadedSession | null;
}

type Action =
  | { type: 'start'; sample: Sample }
  | { type: 'resumed'; sample: Sample; sessionId: string; completed: boolean }
  | { type: 'created'; sessionId: string }
  | { type: 'uploaded'; upload: UploadedSession }
  | { type: 'event'; event: PipelineEvent }
  | { type: 'loaded'; schema: Schema; ontology: Ontology }
  | { type: 'error'; message: string }
  | { type: 'connectionLost' }
  | { type: 'ontology'; ontology: Ontology }
  | { type: 'expired' }
  | { type: 'reset' };

const emptyState: SessionState = {
  sample: null,
  sessionId: null,
  pipeline: null,
  schema: null,
  ontology: null,
  error: null,
  connectionLost: false,
  expired: false,
  upload: null,
};

/** The sample-like card an uploaded database is shown with. */
export function uploadedSample(id: string, title: string): Sample {
  return { id, title, description: '', license: '', attribution: '', synthetic: false };
}

export function sessionReducer(state: SessionState, action: Action): SessionState {
  switch (action.type) {
    case 'start':
      return { ...emptyState, sample: action.sample, pipeline: initialPipelineState() };
    case 'resumed':
      return {
        ...emptyState,
        sample: action.sample,
        sessionId: action.sessionId,
        pipeline: action.completed ? completedPipelineState() : initialPipelineState(),
      };
    case 'created':
      return { ...state, sessionId: action.sessionId };
    case 'uploaded':
      return { ...state, sessionId: action.upload.sessionId, upload: action.upload };
    case 'event':
      return state.pipeline ? { ...state, pipeline: pipelineReducer(state.pipeline, action.event) } : state;
    case 'loaded':
      return { ...state, schema: action.schema, ontology: action.ontology };
    case 'error':
      return { ...state, error: action.message };
    case 'connectionLost':
      return state.pipeline?.status === 'running' ? { ...state, connectionLost: true } : state;
    case 'ontology':
      return { ...state, ontology: action.ontology };
    case 'expired':
      return { ...state, expired: true };
    case 'reset':
      return emptyState;
  }
}

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

const sessionHashPrefix = '#s=';

/** Reads the session id kept in the URL fragment (never sent to the server or logs). */
export function sessionIdFromHash(hash: string): string | null {
  return hash.startsWith(sessionHashPrefix) ? decodeURIComponent(hash.slice(sessionHashPrefix.length)) || null : null;
}

function writeSessionHash(sessionId: string | null) {
  const url = sessionId ? `${sessionHashPrefix}${encodeURIComponent(sessionId)}` : window.location.pathname + window.location.search;
  window.history.replaceState(null, '', url);
}

/** Drives one Explore session: create → stream pipeline events → load schema and ontology. */
export function useSession() {
  const [state, dispatch] = useReducer(sessionReducer, emptyState);
  const teardown = useRef<(() => void) | null>(null);

  const stop = useCallback(() => {
    teardown.current?.();
    teardown.current = null;
  }, []);

  /** Starts a new run of async work that is cancelled by the next start, resume or reset. */
  const begin = useCallback(() => {
    stop();
    const controller = new AbortController();
    const subscriptions: (() => void)[] = [];
    teardown.current = () => {
      controller.abort();
      subscriptions.forEach((unsubscribe) => {
        unsubscribe();
      });
    };
    const fail = (error: unknown) => {
      if (!controller.signal.aborted) dispatch({ type: 'error', message: errorMessage(error) });
    };
    const loadResults = async (sessionId: string) => {
      const [schema, ontology] = await Promise.all([
        fetchSchema(sessionId, controller.signal),
        fetchOntology(sessionId, controller.signal),
      ]);
      dispatch({ type: 'loaded', schema, ontology });
    };
    const follow = (sessionId: string) => {
      subscriptions.push(
        subscribeToPipelineEvents(
          sessionId,
          (event) => {
            dispatch({ type: 'event', event });
            if (event.type === 'pipeline.completed') loadResults(sessionId).catch(fail);
          },
          () => {
            dispatch({ type: 'connectionLost' });
          },
        ),
      );
    };
    return { controller, fail, loadResults, follow };
  }, [stop]);

  const start = useCallback(
    (sample: Sample) => {
      const run = begin();
      dispatch({ type: 'start', sample });
      createSession(sample.id, run.controller.signal)
        .then((sessionId) => {
          dispatch({ type: 'created', sessionId });
          writeSessionHash(sessionId);
          run.follow(sessionId);
        })
        .catch(run.fail);
    },
    [begin],
  );

  /** Uploads a database (Build path) and follows its pipeline; a rejected file is reported as an error. */
  const startUpload = useCallback(
    (file: File) => {
      const run = begin();
      dispatch({ type: 'start', sample: uploadedSample('upload', file.name) });
      uploadDatabase(file, run.controller.signal)
        .then((upload) => {
          dispatch({ type: 'uploaded', upload });
          writeSessionHash(upload.sessionId);
          run.follow(upload.sessionId);
        })
        .catch(run.fail);
    },
    [begin],
  );

  /** Resumes a session after a page reload; expired sessions clear the URL and report an error. */
  const resume = useCallback(
    (sessionId: string, findSample: (sampleId: string) => Sample | undefined) => {
      const run = begin();
      fetchOverview(sessionId, run.controller.signal)
        .then(async (overview) => {
          const sample = overview.sampleId === null
            ? uploadedSample(sessionId, t('upload.yourDatabase'))
            : (findSample(overview.sampleId) ?? uploadedSample(overview.sampleId, overview.sampleId));
          const completed = overview.pipelineStatus === 'completed';
          dispatch({ type: 'resumed', sample, sessionId, completed });
          if (completed) await run.loadResults(sessionId);
          else run.follow(sessionId);
        })
        .catch((error: unknown) => {
          if (error instanceof ApiError && error.status === 404) {
            writeSessionHash(null);
            dispatch({ type: 'reset' });
            dispatch({ type: 'expired' });
            return;
          }
          run.fail(error);
        });
    },
    [begin],
  );

  /** Reloads the ontology after a guided decision changed it. */
  const refreshOntology = useCallback(() => {
    const sessionId = state.sessionId;
    if (!sessionId || !state.schema) return;
    fetchOntology(sessionId)
      .then((ontology) => {
        dispatch({ type: 'ontology', ontology });
      })
      .catch((error: unknown) => {
        dispatch({ type: 'error', message: errorMessage(error) });
      });
  }, [state.sessionId, state.schema]);

  const reset = useCallback(() => {
    stop();
    writeSessionHash(null);
    dispatch({ type: 'reset' });
  }, [stop]);

  useEffect(() => stop, [stop]);

  return { state, start, startUpload, resume, reset, refreshOntology };
}
