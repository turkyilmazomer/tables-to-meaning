import type { ForeignKey, OntClass, Table } from '../api/types';
import { evidenceText } from '../guided/format';
import { formatNumber, t } from '../i18n';
import { ColumnProfileTable } from './ColumnProfileTable';

interface ClassDetailsProps {
  ontClass: OntClass;
  table: Table | undefined;
  foreignKeys: ForeignKey[];
}

function RelationshipItem({ foreignKey }: { foreignKey: ForeignKey }) {
  const inferred = foreignKey.provenance.kind === 'inferred';
  return (
    <li className="relationship">
      <span className="relationship__path">
        {foreignKey.fromTable}.{foreignKey.fromColumns.join(', ')} → {foreignKey.toTable}.{foreignKey.toColumns.join(', ')}
      </span>
      <span className={inferred ? 'badge badge--inferred' : 'badge badge--muted'}>
        {inferred ? t('detail.inferredBadge') : t('detail.declaredBadge')}
      </span>
      {inferred && (
        <ul className="relationship__evidence">
          {foreignKey.provenance.evidence.map((evidence) => (
            <li key={evidence.kind}>{evidenceText(evidence)}</li>
          ))}
        </ul>
      )}
    </li>
  );
}

/** Source table, column profiles and relationships of the selected class. */
export function ClassDetails({ ontClass, table, foreignKeys }: ClassDetailsProps) {
  const related = foreignKeys.filter(
    (foreignKey) => foreignKey.fromTable === ontClass.sourceTable || foreignKey.toTable === ontClass.sourceTable,
  );

  return (
    <article className="class-details" aria-labelledby="class-details-title">
      <h3 id="class-details-title" className="class-details__title">
        {ontClass.label}
      </h3>
      <p className="class-details__meta">
        {t('detail.sourceTable')}: <code>{ontClass.sourceTable}</code>
        {table && <> · {t('detail.rows', { value: formatNumber(table.rowCount) })}</>}
      </p>

      <h4 className="class-details__heading">{t('detail.columns')}</h4>
      {table && <ColumnProfileTable columns={table.columns} />}

      <h4 className="class-details__heading">{t('detail.relationships')}</h4>
      {related.length === 0 ? (
        <p className="panel__hint">{t('detail.noRelationships')}</p>
      ) : (
        <ul className="relationship-list">
          {related.map((foreignKey) => (
            <RelationshipItem key={foreignKey.id} foreignKey={foreignKey} />
          ))}
        </ul>
      )}
    </article>
  );
}
