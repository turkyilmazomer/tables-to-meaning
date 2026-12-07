import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { AutoModeCard } from './AutoModeCard';
import { MobileTabs } from './MobileTabs';
import { MoreSection } from './MoreSection';

describe('Layout', () => {
  it('keeps secondary panels closed with a one-line summary until opened', async () => {
    render(
      <MoreSection title="Export" summary="Turtle, RDF/XML">
        <p>inside</p>
      </MoreSection>,
    );

    expect(screen.getByText('Turtle, RDF/XML')).toBeVisible();
    expect(screen.getByText('inside')).not.toBeVisible();
    await userEvent.click(screen.getByText('Export'));
    expect(screen.getByText('inside')).toBeVisible();
  });

  it('keeps Auto mode in view with the hint of the path', async () => {
    const onAuto = vi.fn();
    render(<AutoModeCard busy={false} walkthrough onAuto={onAuto} />);

    await userEvent.click(screen.getByRole('button', { name: 'Fill steps 1–4 automatically' }));
    expect(onAuto).toHaveBeenCalledOnce();
    expect(screen.getByText(/^Apply the walkthrough's answers/)).toBeInTheDocument();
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
