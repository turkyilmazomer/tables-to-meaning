import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { consoleKeysUrl, consoleSpendLimitsUrl, KeyField } from './KeyField';

function Harness() {
  const [key, setKey] = useState('');
  return <KeyField apiKey={key} onChange={setKey} need="Needed for your own questions; ready-made questions work without one." />;
}

describe('KeyField', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
    sessionStorage.clear();
  });

  it('says where the key goes, suggests a separate key with a spend limit and links to both Console pages', () => {
    render(<Harness />);

    const field = screen.getByLabelText(/Your Claude API key/);
    expect(field).toHaveAttribute('type', 'password');
    expect(field).toHaveAttribute('autocomplete', 'off');
    expect(field).toHaveAccessibleDescription(/never stored, logged or shared/);
    expect(screen.getByText(/ready-made questions work without one/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Create a key' })).toHaveAttribute('href', consoleKeysUrl);
    expect(screen.getByRole('link', { name: 'Set a spend limit' })).toHaveAttribute('href', consoleSpendLimitsUrl);
    expect(screen.getByRole('link', { name: 'Create a key' })).toHaveAttribute('rel', 'noopener noreferrer');
  });

  it('never writes the key to browser storage or a cookie, and forgets it on request', async () => {
    const setItem = vi.spyOn(Storage.prototype, 'setItem');
    render(<Harness />);

    await userEvent.type(screen.getByLabelText(/Your Claude API key/), 'sk-ant-secret-123');

    expect(setItem).not.toHaveBeenCalled();
    expect(Object.keys(localStorage)).toEqual([]);
    expect(Object.keys(sessionStorage)).toEqual([]);
    expect(document.cookie).not.toContain('sk-ant');
    await userEvent.click(screen.getByRole('button', { name: 'Forget key' }));
    expect(screen.getByLabelText(/Your Claude API key/)).toHaveValue('');
    expect(screen.queryByRole('button', { name: 'Forget key' })).not.toBeInTheDocument();
  });
});
