import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { Sample } from '../api/types';
import { orderSamples, SamplePicker } from './SamplePicker';

const samples: [Sample, Sample, Sample] = [
  { id: 'chinook', title: 'Chinook', description: 'Music store', license: 'MIT', attribution: 'Luis Rocha', synthetic: false },
  { id: 'northwind', title: 'Northwind', description: 'Trading company', license: 'MIT', attribution: 'JP White', synthetic: false },
  { id: 'aero', title: 'Aero', description: 'Airline', license: 'Apache-2.0', attribution: 'Generated', synthetic: true },
];

describe('SamplePicker', () => {
  it('renders a card per sample and reports the chosen one', async () => {
    const onSelect = vi.fn();
    render(<SamplePicker samples={samples} error={null} onSelect={onSelect} />);

    await userEvent.click(screen.getByRole('button', { name: 'Open Northwind' }));

    expect(screen.getAllByRole('button')).toHaveLength(3);
    expect(screen.getByText('MIT · Luis Rocha')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Open Aero' })).toHaveTextContent('Synthetic data');
    expect(screen.getByRole('button', { name: 'Open Chinook' })).not.toHaveTextContent('Synthetic data');
    expect(onSelect).toHaveBeenCalledWith(samples[1]);
  });

  it('puts Chinook first with a start-here note that says why', () => {
    render(<SamplePicker samples={[samples[2], samples[1], samples[0]]} error={null} onSelect={vi.fn()} />);

    const cards = screen.getAllByRole('button');
    expect(cards[0]).toHaveAccessibleName('Open Chinook');
    expect(cards[0]).toHaveTextContent('First time? Start here');
    expect(cards[0]).toHaveTextContent(/artists, albums, tracks and invoices/);
    expect(cards[1]).not.toHaveTextContent('First time?');
    expect(orderSamples([samples[2], samples[1]]).map((sample) => sample.id)).toEqual(['aero', 'northwind']);
  });

  it('shows loading and error states', () => {
    const { rerender } = render(<SamplePicker samples={null} error={null} onSelect={vi.fn()} />);
    expect(screen.getByText('Loading samples…')).toBeInTheDocument();

    rerender(<SamplePicker samples={null} error="Network down" onSelect={vi.fn()} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Samples could not be loaded: Network down');
  });
});
