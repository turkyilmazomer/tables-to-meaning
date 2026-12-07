import type { ReactNode } from 'react';
import type { Ontology, Schema } from '../api/types';
import { t } from '../i18n';
import { ClassDetails } from './ClassDetails';

interface DetailPanelProps {
  ontology: Ontology | null;
  schema: Schema | null;
  selectedClassId: string | null;
  /** The decision card for the selected guided item; takes precedence over class details. */
  card?: ReactNode;
  /** What to do now, shown when nothing is selected. */
  guide?: ReactNode;
}

/** Right panel: the decision card, or details of the selected concept. */
export function DetailPanel({ ontology, schema, selectedClassId, card, guide }: DetailPanelProps) {
  const ontClass = ontology?.classes.find((candidate) => candidate.id === selectedClassId);
  const table = schema?.tables.find((candidate) => candidate.name === ontClass?.sourceTable);

  const content = () => {
    if (card) return card;
    if (ontClass && schema) return <ClassDetails ontClass={ontClass} table={table} foreignKeys={schema.foreignKeys} />;
    return guide ?? <p className="panel__hint">{t('detail.empty')}</p>;
  };

  return (
    <aside className="panel panel--detail" aria-labelledby="detail-title">
      <h2 id="detail-title" className="visually-hidden">
        {t('detail.title')}
      </h2>
      {content()}
    </aside>
  );
}
