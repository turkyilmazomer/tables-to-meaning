import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { AutoModeCard } from './AutoModeCard';
import { MobileTabs } from './MobileTabs';
import { AssistantBanner } from './AssistantPanel';
import { ToolCard } from './ToolCard';
import { ToolsList } from './ToolsList';

describe('Layout', () => {
  it('lists the tools with a one-line summary and opens one on the right', async () => {
    const onOpen = vi.fn();
    render(<ToolsList entries={[{ tool: 'knowledgeGraph', summary: '88,518 triples' }, { tool: 'export', summary: 'Turtle, RDF/XML' }]} open="export" onOpen={onOpen} />);

    expect(screen.getByRole('navigation', { name: 'Tools' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Export/ })).toHaveAttribute('aria-pressed', 'true');
    await userEvent.click(screen.getByRole('button', { name: /Knowledge graph.*88,518 triples/ }));
    expect(onOpen).toHaveBeenCalledWith('knowledgeGraph');
  });

  it('shows a tool in a card that can be closed', async () => {
    const onClose = vi.fn();
    render(
      <ToolCard title="Export" onClose={onClose}>
        <p>inside</p>
      </ToolCard>,
    );

    expect(screen.getByRole('heading', { name: 'Export' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Close' }));
    expect(onClose).toHaveBeenCalledOnce();
  });

  it('offers the assistant in one line that opens its panel', async () => {
    const onOpen = vi.fn();
    render(<AssistantBanner open={false} onOpen={onOpen} />);

    await userEvent.click(screen.getByRole('button', { name: /Ask your AI assistant/ }));
    expect(onOpen).toHaveBeenCalledOnce();
  });

  it('keeps Auto mode in view with the hint of the path', async () => {
    const onAuto = vi.fn();
    render(<AutoModeCard busy={false} walkthrough onAuto={onAuto} />);

    await userEvent.click(screen.getByRole('button', { name: 'Fill steps 1–4 automatically' }));
    expect(onAuto).toHaveBeenCalledOnce();
    expect(screen.getByRole('button', { name: 'Fill steps 1–4 automatically' })).toHaveAccessibleDescription(/^Apply the walkthrough's answers/);
  });

  it('switches the narrow-screen area and marks new details', async () => {
    const onChange = vi.fn();
    render(<MobileTabs view="steps" onChange={onChange} detailBadge />);

    expect(screen.getByRole('button', { name: /Steps/ })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByLabelText('new')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: /Graph/ }));
    expect(onChange).toHaveBeenCalledWith('graph');
  });
});
