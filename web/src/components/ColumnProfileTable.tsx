import type { Column } from '../api/types';
import { formatNumber, t } from '../i18n';

interface ColumnProfileTableProps {
  columns: Column[];
}

function percent(ratio: number): string {
  return `${(ratio * 100).toFixed(ratio > 0 && ratio < 0.01 ? 1 : 0)}%`;
}

/** Columns of the selected table with their value profiles, laid out to fit a narrow side panel. */
export function ColumnProfileTable({ columns }: ColumnProfileTableProps) {
  return (
    <ul className="column-list" aria-label={t('detail.columns')}>
      {columns.map((column) => (
        <li key={column.name} className="column-card" aria-label={column.name}>
          <div className="column-card__header">
            <span className="column-card__name">{column.name}</span>
            {column.primaryKey && <span className="badge">{t('column.primaryKey')}</span>}
            {column.unique && !column.primaryKey && <span className="badge badge--muted">{t('column.unique')}</span>}
            <span className="column-card__type">{column.declaredType || '—'}</span>
          </div>
          <dl className="column-card__stats">
            <div>
              <dt>{t('column.nulls')}</dt>
              <dd>{column.profile ? percent(column.profile.nullRatio) : t('column.noProfile')}</dd>
            </div>
            <div>
              <dt>{t('column.distinct')}</dt>
              <dd>{column.profile ? formatNumber(column.profile.distinctCount) : t('column.noProfile')}</dd>
            </div>
            <div>
              <dt>{t('column.pattern')}</dt>
              <dd>{column.profile ? t(`pattern.${column.profile.pattern}`) : t('column.noProfile')}</dd>
            </div>
          </dl>
          {column.profile && column.profile.topValues.length > 0 && (
            <p className="column-card__values">
              <span className="column-card__label">{t('column.topValues')}:</span> {column.profile.topValues.join(', ')}
            </p>
          )}
        </li>
      ))}
    </ul>
  );
}
