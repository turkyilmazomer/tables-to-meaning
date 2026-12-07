import { t } from '../i18n';
import { Icon, type IconName } from './Icon';

/** What supports the steps; each opens in the right panel so the steps stay in view. */
export type Tool = 'knowledgeGraph' | 'export' | 'ai' | 'assistant';

export interface ToolEntry {
  tool: Tool;
  /** One line that says what is inside without opening it. */
  summary: string;
}

const icons: Readonly<Record<Tool, IconName>> = { knowledgeGraph: 'graph', export: 'download', ai: 'sparkle', assistant: 'plug' };

export const toolTitleKeys = { knowledgeGraph: 'kg.title', export: 'export.title', ai: 'ai.title', assistant: 'agent.title' } as const;

interface ToolsListProps {
  entries: ToolEntry[];
  open: Tool | null;
  onOpen: (tool: Tool) => void;
}

export function ToolsList({ entries, open, onOpen }: ToolsListProps) {
  if (entries.length === 0) return null;
  return (
    <nav className="tools-list" aria-label={t('tools.title')}>
      <h3 className="section-label tools-list__title">{t('tools.title')}</h3>
      <ul>
        {entries.map((entry) => (
          <li key={entry.tool}>
            <button
              type="button"
              className={`tools-list__item${open === entry.tool ? ' tools-list__item--open' : ''}`}
              aria-pressed={open === entry.tool}
              onClick={() => {
                onOpen(entry.tool);
              }}
            >
              <Icon name={icons[entry.tool]} size={15} />
              <span className="tools-list__name">{t(toolTitleKeys[entry.tool])}</span>
              <span className="tools-list__summary">{entry.summary}</span>
              <Icon name="chevron" size={14} />
            </button>
          </li>
        ))}
      </ul>
    </nav>
  );
}
