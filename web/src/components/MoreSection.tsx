import type { ReactNode } from 'react';

interface MoreSectionProps {
  title: string;
  /** One line that says what is inside without opening it. */
  summary: string;
  children: ReactNode;
}

/** A closed-by-default section for what supports the steps (knowledge graph, export, AI), so the steps stay in view. */
export function MoreSection({ title, summary, children }: MoreSectionProps) {
  return (
    <details className="more-section">
      <summary className="more-section__summary">
        <span className="more-section__title">{title}</span>
        <span className="more-section__line">{summary}</span>
      </summary>
      <div className="more-section__body">{children}</div>
    </details>
  );
}
