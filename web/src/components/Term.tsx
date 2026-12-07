import { useId, useState } from 'react';
import type { TermId } from '../guided/guide';
import { t } from '../i18n';

/** A word with its definition, shown on hover, focus or click (keyboard and touch users included). */
export function Term({ id }: { id: TermId }) {
  const [open, setOpen] = useState(false);
  const tooltipId = useId();
  return (
    <span className="term" onMouseEnter={() => { setOpen(true); }} onMouseLeave={() => { setOpen(false); }}>
      <button
        type="button"
        className="term__word"
        aria-describedby={open ? tooltipId : undefined}
        aria-expanded={open}
        onClick={() => { setOpen((value) => !value); }}
        onFocus={() => { setOpen(true); }}
        onBlur={() => { setOpen(false); }}
        onKeyDown={(event) => {
          if (event.key === 'Escape') setOpen(false);
        }}
      >
        {t(`term.${id}`)}
      </button>
      {open && (
        <span role="tooltip" id={tooltipId} className="term__definition">
          {t(`term.${id}.definition`)}
        </span>
      )}
    </span>
  );
}
