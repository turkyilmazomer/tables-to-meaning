import { useRef, type KeyboardEvent } from 'react';
import type { Ontology } from '../api/types';
import { t } from '../i18n';
import { edgeLabel } from '../graph/toCytoscapeElements';

interface GraphOutlineProps {
  ontology: Ontology;
  selectedClassId: string | null;
  /** Classes on the path of the open answer. */
  highlightedNodeIds?: string[];
  onSelectClass: (classId: string) => void;
}

function propertyLabel(id: string, label: string): string {
  return id.includes('.ref-') ? edgeLabel(id) : label;
}

/**
 * The ontology as a list: every concept with the relationships that leave it and arrive at it. It is the keyboard and
 * screen-reader way through the graph (arrow keys move between concepts, Enter selects), and selecting here selects in
 * the graph and the details.
 */
export function GraphOutline({ ontology, selectedClassId, highlightedNodeIds = [], onSelectClass }: GraphOutlineProps) {
  const list = useRef<HTMLUListElement>(null);
  const labels = new Map(ontology.classes.map((ontClass) => [ontClass.id, ontClass.label]));
  const highlighted = new Set(highlightedNodeIds);
  const classes = [...ontology.classes].sort((left, right) => left.label.localeCompare(right.label));

  // Up/Down move between the concepts' buttons; Home/End jump to the first and last.
  const onKeyDown = (event: KeyboardEvent<HTMLUListElement>) => {
    const buttons = [...(list.current?.querySelectorAll<HTMLButtonElement>('.graph-outline__concept') ?? [])];
    const index = buttons.findIndex((button) => button === document.activeElement);
    if (index < 0) return;
    const next = { ArrowDown: index + 1, ArrowUp: index - 1, Home: 0, End: buttons.length - 1 }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    buttons[Math.max(0, Math.min(buttons.length - 1, next))]?.focus();
  };

  return (
    <div className="graph-outline">
      <p className="graph-outline__hint">{t('outline.hint')}</p>
      <ul ref={list} className="graph-outline__list" aria-label={t('outline.title')} onKeyDown={onKeyDown}>
        {classes.map((ontClass) => {
          const outgoing = ontology.objectProperties.filter((property) => property.domain === ontClass.id);
          const incoming = ontology.objectProperties.filter((property) => property.range === ontClass.id && property.domain !== ontClass.id);
          const selected = selectedClassId === ontClass.id;
          return (
            <li key={ontClass.id} className={`graph-outline__item${highlighted.has(ontClass.id) ? ' graph-outline__item--path' : ''}`}>
              <button
                type="button"
                className={`graph-outline__concept${selected ? ' graph-outline__concept--selected' : ''}`}
                aria-pressed={selected}
                onClick={() => {
                  onSelectClass(ontClass.id);
                }}
              >
                <span className={`graph-outline__kind graph-outline__kind--${ontClass.role}`} aria-hidden="true" />
                <span className="graph-outline__name">{ontClass.label}</span>
                <span className="graph-outline__table">{ontClass.sourceTable}</span>
              </button>
              {(outgoing.length > 0 || incoming.length > 0) && (
                <ul className="graph-outline__relations">
                  {outgoing.map((property) => (
                    <li key={property.id}>
                      <span className="graph-outline__arrow" aria-hidden="true">
                        →
                      </span>
                      <span className="visually-hidden">{t('outline.to')}</span> <em>{propertyLabel(property.id, property.label)}</em>{' '}
                      {labels.get(property.range) ?? property.range}
                      {property.provenance.kind === 'inferred' && <span className="graph-outline__tag">{t('graph.legend.found')}</span>}
                    </li>
                  ))}
                  {incoming.map((property) => (
                    <li key={property.id} className="graph-outline__incoming">
                      <span className="graph-outline__arrow" aria-hidden="true">
                        ←
                      </span>
                      <span className="visually-hidden">{t('outline.from')}</span> <em>{propertyLabel(property.id, property.label)}</em>{' '}
                      {labels.get(property.domain) ?? property.domain}
                    </li>
                  ))}
                </ul>
              )}
            </li>
          );
        })}
      </ul>
    </div>
  );
}
