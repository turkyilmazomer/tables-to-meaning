import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { answer, traceOntology } from '../test/queryFixtures';
import { routeOf } from '../routes';
import { assistantGuideUrl } from './AssistantPanel';
import { LandingPage } from './LandingPage';
import { WatchView } from './WatchView';

vi.mock('./OntologyGraph', () => ({ OntologyGraph: () => <div data-testid="graph" /> }));

const json = (body: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }));

describe('Landing page and routes', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('routes the start page, the app, the example and watch pages, and keeps old session links in the app', () => {
    expect(routeOf('/')).toEqual({ page: 'landing' });
    expect(routeOf('/app')).toEqual({ page: 'app' });
    expect(routeOf('/app/')).toEqual({ page: 'app' });
    expect(routeOf('/example')).toEqual({ page: 'example' });
    expect(routeOf('/watch/XE0-PSxKYNbOefJYd90nxg')).toEqual({ page: 'watch', watchId: 'XE0-PSxKYNbOefJYd90nxg' });
    expect(routeOf('/', '#session=abc')).toEqual({ page: 'app' });
    expect(routeOf('/unknown')).toEqual({ page: 'app' });
  });

  it('starts with a sample or your own file, shows the product, the six steps and asking with an AI assistant', () => {
    render(<LandingPage />);

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(/See what your tables mean/);
    expect(screen.getByRole('link', { name: /Start with the Chinook sample/ })).toHaveAttribute('href', '/app?sample=chinook');
    expect(screen.getByRole('link', { name: 'Use your own SQLite file' })).toHaveAttribute('href', '/app');
    expect(screen.getByRole('link', { name: /look at a finished example/ })).toHaveAttribute('href', '/example');
    expect(screen.getAllByRole('img', { name: /The workspace in step 5/ })).toHaveLength(2);
    expect(screen.getByRole('link', { name: /Aero/ })).toHaveAttribute('href', '/app?sample=aero');
    expect(screen.getAllByRole('listitem').filter((item) => item.closest('.landing__steps'))).toHaveLength(6);
    expect(screen.getByRole('heading', { name: 'Ask your AI assistant' })).toBeInTheDocument();
    expect(screen.getByText(/ontology\.omerturkyilmaz\.com\/mcp/)).toBeInTheDocument();
    for (const name of ['Claude', 'ChatGPT', 'Gemini', 'Mistral Le Chat']) {
      expect(screen.getByText(name)).toBeInTheDocument();
    }
    expect(screen.getByRole('link', { name: /Setup for each assistant/ })).toHaveAttribute('href', assistantGuideUrl('en'));
    expect(screen.getByText(/Do not upload a database with personal data/)).toBeInTheDocument();
  });

  it('shows the read-only example with its prepared answers and no live feed', async () => {
    const eventSource = vi.fn();
    vi.stubGlobal('EventSource', eventSource);
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(() =>
      json({ title: 'Chinook', description: 'Music', ontology: traceOntology, answers: [answer, { ...answer, id: 'second', question: 'Second question?' }] }),
    );
    render(<WatchView exampleId="chinook" />);

    expect(await screen.findByRole('heading', { name: answer.question })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Example · Chinook');
    expect(screen.getByRole('link', { name: 'Open the app' })).toHaveAttribute('href', '/app');
    expect(fetchMock.mock.calls[0]?.[0]).toBe('/api/example/chinook');
    expect(eventSource).not.toHaveBeenCalled();
    vi.unstubAllGlobals();
  });
});
