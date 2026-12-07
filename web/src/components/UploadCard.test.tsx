import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { SamplePicker } from './SamplePicker';

describe('UploadCard', () => {
  it('uploads the chosen file and states the limits and the privacy rule', async () => {
    const onUpload = vi.fn();
    render(<SamplePicker samples={[]} error={null} onSelect={vi.fn()} onUpload={onUpload} />);

    expect(screen.getByText(/up to 20 MB, 100 tables and 2 million rows/)).toBeInTheDocument();
    expect(screen.getByText(/deleted after 24 hours/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Upload' })).toBeDisabled();
    const file = new File(['SQLite format 3'], 'shop.sqlite');
    await userEvent.upload(screen.getByLabelText('SQLite file'), file);
    await userEvent.click(screen.getByRole('button', { name: 'Upload' }));

    expect(onUpload).toHaveBeenCalledWith(file);
  });
});
