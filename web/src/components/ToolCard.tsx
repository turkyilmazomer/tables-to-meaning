import type { ReactNode } from 'react';
import { t } from '../i18n';
import { Icon } from './Icon';

interface ToolCardProps {
  title: string;
  onClose: () => void;
  children: ReactNode;
}

/** A tool (knowledge graph, export, AI, assistant) opened in the right panel. */
export function ToolCard({ title, onClose, children }: ToolCardProps) {
  return (
    <article className="tool-card" aria-labelledby="tool-card-title">
      <header className="tool-card__head">
        <h3 id="tool-card-title" className="tool-card__title">
          {title}
        </h3>
        <button type="button" className="icon-button" aria-label={t('ai.close')} title={t('ai.close')} onClick={onClose}>
          <Icon name="close" size={16} />
        </button>
      </header>
      <div className="tool-card__body">{children}</div>
    </article>
  );
}
