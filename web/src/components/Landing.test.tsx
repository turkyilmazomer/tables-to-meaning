import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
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

  it('opens a sample from its card or takes your own file, shows the six steps and trying the ontology with an AI assistant', () => {
    const onUpload = vi.fn();
    render(<LandingPage onUpload={onUpload} />);

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Give your tables meaning.');
    for (const id of ['chinook', 'northwind', 'aero']) {
      expect(screen.getByRole('link', { name: new RegExp(`^${id}`, 'i') })).toHaveAttribute('href', `/app?sample=${id}`);
    }
    expect(screen.getByRole('heading', { level: 2, name: 'What percentage of flight legs departed on time?' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /^NVIDIA Auto Ontology/ })).toHaveAttribute('href', '/layers?sample=aero&layer=nvidia');
    expect(screen.getByRole('heading', { level: 2, name: 'Explore a sample database' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2, name: 'Work with your own SQLite database' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'See a finished example' })).toHaveAttribute('href', '/example');
    expect(screen.queryByRole('img', { name: /The workspace in step 5/ })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Aero/ })).toHaveAttribute('href', '/app?sample=aero');
    expect(screen.getAllByRole('listitem').filter((item) => item.closest('.landing__steps'))).toHaveLength(6);
    expect(screen.getByRole('heading', { name: 'Use it with your own AI assistant' })).toBeInTheDocument();
    expect(screen.getByText(/MCP \(Model Context Protocol\), an open standard/)).toBeInTheDocument();
    expect(screen.getAllByRole('listitem').filter((item) => item.closest('.landing-flow'))).toHaveLength(4);
    expect(screen.getByText(/it goes through steps 1 to 4 itself/)).toBeInTheDocument();
    expect(screen.getByText(/create a connection code and paste the ready message/)).toBeInTheDocument();
    expect(screen.getByText(`${window.location.origin}/mcp`)).toBeInTheDocument();
    expect(screen.getByText(/open the chinook sample/)).toBeInTheDocument();
    expect(screen.getByText(/No API key is entered anywhere/)).toBeInTheDocument();
    expect(screen.getByText(/Sample data: Chinook \(MIT/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Aero.*Synthetic data/ })).toHaveAttribute('href', '/app?sample=aero');
    for (const name of ['Claude', 'ChatGPT', 'Code editors', 'Others']) {
      expect(screen.getByRole('tab', { name })).toBeInTheDocument();
    }
    expect(screen.getByRole('link', { name: /Setup for each assistant/ })).toHaveAttribute('href', assistantGuideUrl('en'));
    expect(screen.getByText(/Do not upload a database with personal data/)).toBeInTheDocument();
  });

  it('opens the workspace with the chosen SQLite file, and says when a session has expired', async () => {
    window.history.replaceState(null, '', '/?expired=1');
    const onUpload = vi.fn();
    render(<LandingPage onUpload={onUpload} />);

    expect(screen.getByRole('alert')).toHaveTextContent('That session has expired');
    const upload = screen.getByRole('button', { name: 'Upload a SQLite file' });
    expect(upload).toBeDisabled();
    const file = new File(['SQLite format 3'], 'shop.sqlite');
    await userEvent.upload(screen.getByLabelText('SQLite file'), file);
    await userEvent.click(upload);
    expect(onUpload).toHaveBeenCalledWith(file);
    window.history.replaceState(null, '', '/');
  });

  it('shows the read-only example with its prepared answers and no live feed', async () => {
    const eventSource = vi.fn();
    vi.stubGlobal('EventSource', eventSource);
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(() =>
      json({ title: 'Chinook', description: 'Music', ontology: traceOntology, answers: [answer, { ...answer, id: 'second', question: 'Second question?' }] }),
    );
    render(<WatchView exampleId="chinook" />);

    expect(await screen.findByRole('heading', { name: answer.question })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Tables to Meaning · Example · Chinook');
    expect(screen.getByRole('link', { name: 'Tables to Meaning' })).toHaveAttribute('href', '/');
    expect(screen.getByRole('link', { name: 'Try this sample yourself' })).toHaveAttribute('href', '/app?sample=chinook');
    expect(fetchMock.mock.calls[0]?.[0]).toBe('/api/example/chinook');
    expect(eventSource).not.toHaveBeenCalled();
    vi.unstubAllGlobals();
  });
});
