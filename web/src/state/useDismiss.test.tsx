import { fireEvent, render, screen } from '@testing-library/react';
import { useCallback, useMemo, useRef, useState } from 'react';
import { describe, expect, it } from 'vitest';
import { useDismiss } from './useDismiss';

function Menu() {
  const [open, setOpen] = useState(true);
  const button = useRef<HTMLButtonElement>(null);
  const panel = useRef<HTMLDivElement>(null);
  const inside = useMemo(() => [button, panel], []);
  const close = useCallback(() => {
    setOpen(false);
  }, []);
  useDismiss(open, inside, close);
  return (
    <>
      <button ref={button} type="button" onClick={() => { setOpen(!open); }}>
        Menu
      </button>
      {open && <div ref={panel}>Inside</div>}
      <p>Outside</p>
    </>
  );
}

describe('useDismiss', () => {
  it('stays open on a press inside, closes on a press outside and on Escape', () => {
    render(<Menu />);
    fireEvent.pointerDown(screen.getByText('Inside'));
    expect(screen.getByText('Inside')).toBeInTheDocument();

    fireEvent.pointerDown(screen.getByText('Outside'));
    expect(screen.queryByText('Inside')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Menu' }));
    expect(screen.getByText('Inside')).toBeInTheDocument();
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(screen.queryByText('Inside')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Menu' })).toHaveFocus();
  });
});
