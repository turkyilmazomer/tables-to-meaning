import { useId, useState, type ReactNode } from 'react';
import type { Ontology } from '../api/types';
import { t } from '../i18n';
import { Icon, type IconName } from './Icon';
import type { GraphControls } from './OntologyGraph';

export type GraphMode = 'graph' | 'outline';

interface GraphToolbarProps {
  ontology: Ontology;
  mode: GraphMode;
  onModeChange: (mode: GraphMode) => void;
  /** Present while the graph (not the outline) is shown. */
  controls: GraphControls | null;
  /** Picks a concept found by the search. */
  onFind: (classId: string) => void;
  /** The Ontology / Data switch, when the knowledge graph exists. */
  viewToggle?: ReactNode;
}

const controlButtons: readonly { key: keyof Omit<GraphControls, 'focus'>; icon: IconName; label: 'graph.zoomIn' | 'graph.zoomOut' | 'graph.fit' | 'graph.resetLayout' }[] = [
  { key: 'zoomIn', icon: 'plus', label: 'graph.zoomIn' },
  { key: 'zoomOut', icon: 'minus', label: 'graph.zoomOut' },
  { key: 'fit', icon: 'fit', label: 'graph.fit' },
  { key: 'resetLayout', icon: 'reset', label: 'graph.resetLayout' },
];

/** Above the ontology graph: Ontology/Data, find a concept, graph or outline, and the canvas controls. */
export function GraphToolbar({ ontology, mode, onModeChange, controls, onFind, viewToggle }: GraphToolbarProps) {
  const [query, setQuery] = useState('');
  const listId = useId();
  const find = (text: string) => {
    const wanted = text.trim().toLowerCase();
    if (wanted === '') return;
    const match =
      ontology.classes.find((ontClass) => ontClass.label.toLowerCase() === wanted || ontClass.sourceTable.toLowerCase() === wanted) ??
      ontology.classes.find((ontClass) => ontClass.label.toLowerCase().includes(wanted) || ontClass.sourceTable.toLowerCase().includes(wanted));
    if (match) {
      onFind(match.id);
      setQuery('');
    }
  };

  return (
    <div className="graph-toolbar">
      {viewToggle}
      <form
        className="graph-search"
        role="search"
        onSubmit={(event) => {
          event.preventDefault();
          find(query);
        }}
      >
        <Icon name="search" size={14} />
        <input
          type="search"
          value={query}
          list={listId}
          placeholder={t('graph.find')}
          aria-label={t('graph.find')}
          onChange={(event) => {
            const value = event.target.value;
            setQuery(value);
            // Picking a suggestion from the list fills in an exact name: focus it at once.
            if (ontology.classes.some((ontClass) => ontClass.label === value)) find(value);
          }}
        />
        <datalist id={listId}>
          {ontology.classes.map((ontClass) => (
            <option key={ontClass.id} value={ontClass.label} />
          ))}
        </datalist>
      </form>
      <div className="segmented" role="group" aria-label={t('graph.mode')}>
        {(['graph', 'outline'] as const).map((candidate) => (
          <button
            key={candidate}
            type="button"
            className={`segmented__option${mode === candidate ? ' segmented__option--active' : ''}`}
            aria-pressed={mode === candidate}
            onClick={() => {
              onModeChange(candidate);
            }}
          >
            <Icon name={candidate === 'graph' ? 'graph' : 'list'} size={14} />
            {t(`graph.mode.${candidate}`)}
          </button>
        ))}
      </div>
      {controls && (
        <div className="graph-controls" role="group" aria-label={t('graph.controls')}>
          {controlButtons.map((button) => (
            <button key={button.key} type="button" className="icon-button" aria-label={t(button.label)} title={t(button.label)} onClick={controls[button.key]}>
              <Icon name={button.icon} size={15} />
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
