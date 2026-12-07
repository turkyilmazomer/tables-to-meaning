import { describe, expect, it } from 'vitest';
import type { Sample } from '../api/types';
import { sessionIdFromHash, sessionReducer, type SessionState } from './useSession';

const sample: Sample = { id: 'chinook', title: 'Chinook', description: '', license: 'MIT', attribution: '', synthetic: false };
const empty: SessionState = { sample: null, sessionId: null, pipeline: null, schema: null, ontology: null, error: null, connectionLost: false, expired: false, upload: null };

describe('sessionReducer', () => {
  it('starts a fresh session for a sample', () => {
    const state = sessionReducer({ ...empty, error: 'old' }, { type: 'start', sample });

    expect(state.sample).toBe(sample);
    expect(state.pipeline?.status).toBe('running');
    expect(state.error).toBeNull();
  });

  it('reports a lost connection only while the pipeline is running', () => {
    const running = sessionReducer(empty, { type: 'start', sample });
    expect(sessionReducer(running, { type: 'connectionLost' }).connectionLost).toBe(true);

    const completed = sessionReducer(running, {
      type: 'event',
      event: { sequence: 1, type: 'pipeline.completed', stage: null, timestamp: '', artifact: null, counts: null, message: null },
    });
    expect(sessionReducer(completed, { type: 'connectionLost' }).connectionLost).toBe(false);
  });

  it('resets to the empty state', () => {
    expect(sessionReducer(sessionReducer(empty, { type: 'start', sample }), { type: 'reset' })).toEqual(empty);
  });
});

describe('sessionIdFromHash', () => {
  it('reads the session id from the URL fragment', () => {
    expect(sessionIdFromHash('#s=abc_-DEF')).toBe('abc_-DEF');
    expect(sessionIdFromHash('#s=')).toBeNull();
    expect(sessionIdFromHash('#other')).toBeNull();
    expect(sessionIdFromHash('')).toBeNull();
  });
});
