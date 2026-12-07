import { useState, type SyntheticEvent } from 'react';
import type { Characteristic, DecisionValue, Direction, MetricCheck, MetricFacts, MetricFormat, MetricValue, RelationshipFacts } from '../api/guided';
import type { TableRole } from '../api/types';
import { errorText, t } from '../i18n';
import { formatMetricValue, roleLabel, tokenLabel } from '../guided/format';

interface FormProps {
  current: DecisionValue | null;
  disabled: boolean;
  submitLabel: string;
  onSubmit: (answer: Partial<DecisionValue>) => void;
}

const roles: readonly TableRole[] = ['concept', 'linkTable', 'enumeration'];
const characteristics: readonly Characteristic[] = ['functional', 'inverseFunctional', 'transitive', 'symmetric'];
const metricFormats: readonly MetricFormat[] = ['number', 'currency', 'percent', 'minutes'];

/** Writes a column reference the way the server expects (quotes names that are not plain words). */
export function columnReference(table: string, column: string): string {
  const quote = (name: string) => (/^[A-Za-z_][A-Za-z0-9_]*$/.test(name) ? name : `"${name.replaceAll('"', '""')}"`);
  return `${quote(table)}.${quote(column)}`;
}

function prevent(event: SyntheticEvent<HTMLFormElement>, submit: () => void) {
  event.preventDefault();
  submit();
}

export function ClassifyForm({ current, disabled, submitLabel, onSubmit }: FormProps) {
  const [role, setRole] = useState<TableRole | null>(current?.role ?? null);
  return (
    <form
      className="answer-form"
      onSubmit={(event) => {
        prevent(event, () => {
          if (role) onSubmit({ role });
        });
      }}
    >
      <fieldset disabled={disabled}>
        <legend>{t('form.role.legend')}</legend>
        {roles.map((candidate) => (
          <label key={candidate} className="answer-form__choice">
            <input
              type="radio"
              name="role"
              value={candidate}
              checked={role === candidate}
              onChange={() => {
                setRole(candidate);
              }}
            />
            <span>
              <strong>{roleLabel(candidate)}</strong> — {t(`form.role.hint.${candidate}`)}
            </span>
          </label>
        ))}
      </fieldset>
      <button type="submit" className="button button--primary" disabled={disabled || !role}>
        {submitLabel}
      </button>
    </form>
  );
}

interface NameFormProps extends FormProps {
  /** Column labels the AI suggested; offered as attribute labels. */
  suggestedColumnLabels: Record<string, string> | null;
}

export function NameForm({ current, disabled, submitLabel, onSubmit, suggestedColumnLabels }: NameFormProps) {
  const columnLabels = current?.name?.columnLabels ?? suggestedColumnLabels;
  const [useColumnLabels, setUseColumnLabels] = useState(Boolean(current?.name?.columnLabels));
  const [label, setLabel] = useState(current?.name?.label ?? '');
  const [description, setDescription] = useState(current?.name?.description ?? '');
  const [synonyms, setSynonyms] = useState(current?.name?.synonyms.join(', ') ?? '');
  return (
    <form
      className="answer-form"
      onSubmit={(event) => {
        prevent(event, () => {
          onSubmit({
            name: {
              label,
              description: description.trim() === '' ? null : description,
              synonyms: synonyms.split(',').map((synonym) => synonym.trim()).filter((synonym) => synonym !== ''),
              columnLabels: useColumnLabels && columnLabels ? columnLabels : null,
            },
          });
        });
      }}
    >
      <fieldset disabled={disabled}>
        <label className="answer-form__field">
          {t('form.name.label')}
          <input
            value={label}
            onChange={(event) => {
              setLabel(event.target.value);
            }}
            required
          />
        </label>
        <label className="answer-form__field">
          {t('form.name.description')}
          <textarea
            rows={2}
            value={description}
            onChange={(event) => {
              setDescription(event.target.value);
            }}
          />
        </label>
        <label className="answer-form__field">
          {t('form.name.synonyms')}
          <input
            value={synonyms}
            placeholder={t('form.name.synonymsHint')}
            onChange={(event) => {
              setSynonyms(event.target.value);
            }}
          />
        </label>
        {columnLabels && Object.keys(columnLabels).length > 0 && (
          <div className="answer-form__group">
            <label className="answer-form__check">
              <input
                type="checkbox"
                checked={useColumnLabels}
                onChange={(event) => {
                  setUseColumnLabels(event.target.checked);
                }}
              />
              {t('form.name.columnLabels')}
            </label>
            <span className="panel__hint">{t('form.name.columnLabelsHint')}</span>
            <ul className="answer-form__labels">
              {Object.entries(columnLabels).map(([column, columnLabel]) => (
                <li key={column}>
                  <code>{column}</code> → {columnLabel}
                </li>
              ))}
            </ul>
          </div>
        )}
      </fieldset>
      <button type="submit" className="button button--primary" disabled={disabled || label.trim() === ''}>
        {submitLabel}
      </button>
    </form>
  );
}

interface RelationshipFormProps extends FormProps {
  facts: RelationshipFacts;
}

export function RelationshipForm({ current, disabled, submitLabel, onSubmit, facts }: RelationshipFormProps) {
  const value = current?.relationship;
  const [name, setName] = useState(value?.name ?? '');
  const [direction, setDirection] = useState<Direction>(value?.direction ?? 'forward');
  const [chosen, setChosen] = useState<Characteristic[]>(value?.characteristics ?? []);
  const [inferChain, setInferChain] = useState(value?.inferChain ?? false);
  const [inverse, setInverse] = useState(value?.inverse ?? '');
  const [valueClasses, setValueClasses] = useState(value?.defineValueClasses ?? false);

  const toggle = (characteristic: Characteristic) => {
    setChosen((previous) =>
      previous.includes(characteristic) ? previous.filter((item) => item !== characteristic) : [...previous, characteristic],
    );
  };

  return (
    <form
      className="answer-form"
      onSubmit={(event) => {
        prevent(event, () => {
          onSubmit({
            relationship: {
              name,
              direction,
              characteristics: chosen,
              inferChain: facts.selfReference && inferChain,
              inverse: inverse.trim() === '' ? null : inverse,
              defineValueClasses: facts.targetIsEnumeration && valueClasses,
            },
          });
        });
      }}
    >
      <fieldset disabled={disabled}>
        <label className="answer-form__field">
          {t('form.relationship.name')}
          <input
            value={name}
            onChange={(event) => {
              setName(event.target.value);
            }}
            required
          />
        </label>
        <label className="answer-form__field">
          {t('form.relationship.direction')}
          <select
            value={direction}
            onChange={(event) => {
              setDirection(event.target.value as Direction);
            }}
          >
            <option value="forward">{`${facts.fromLabel} → ${facts.toLabel}`}</option>
            <option value="reverse">{`${facts.toLabel} → ${facts.fromLabel}`}</option>
          </select>
        </label>
        <div className="answer-form__group" role="group" aria-label={t('form.relationship.characteristics')}>
          <span className="answer-form__group-label">{t('form.relationship.characteristics')}</span>
          {characteristics.map((characteristic) => (
            <label key={characteristic} className="answer-form__check">
              <input
                type="checkbox"
                checked={chosen.includes(characteristic)}
                onChange={() => {
                  toggle(characteristic);
                }}
              />
              {tokenLabel(characteristic)}
            </label>
          ))}
          {facts.selfReference && (
            <label className="answer-form__check">
              <input
                type="checkbox"
                checked={inferChain}
                onChange={(event) => {
                  setInferChain(event.target.checked);
                }}
              />
              {t('characteristic.inferChain')}
            </label>
          )}
          {facts.targetIsEnumeration && (
            <label className="answer-form__check">
              <input
                type="checkbox"
                checked={valueClasses}
                onChange={(event) => {
                  setValueClasses(event.target.checked);
                }}
              />
              {t('form.relationship.valueClasses')}
            </label>
          )}
        </div>
        <label className="answer-form__field">
          {t('form.relationship.inverse')}
          <input
            value={inverse}
            placeholder={t('form.relationship.inverseHint')}
            onChange={(event) => {
              setInverse(event.target.value);
            }}
          />
        </label>
      </fieldset>
      <button type="submit" className="button button--primary" disabled={disabled || name.trim() === ''}>
        {submitLabel}
      </button>
    </form>
  );
}

interface MetricFormProps extends FormProps {
  facts: MetricFacts;
  onCheck: (grain: string, expression: string) => Promise<MetricCheck>;
}

/** Step 4: choose a definition (Explore) or confirm the rule's (Build), edit it, check its value, submit. */
export function MetricForm({ current, disabled, submitLabel, onSubmit, facts, onCheck }: MetricFormProps) {
  const initial = current?.metric ?? facts.template;
  const [label, setLabel] = useState(initial?.label ?? '');
  const [description, setDescription] = useState(initial?.description ?? '');
  const [grain, setGrain] = useState(initial?.grain ?? facts.tables[0]?.name ?? '');
  const [expression, setExpression] = useState(initial?.expression ?? '');
  const [format, setFormat] = useState<MetricFormat>(initial?.format ?? 'number');
  const [check, setCheck] = useState<MetricCheck | null>(null);
  const [checking, setChecking] = useState(false);
  const grainTable = facts.tables.find((table) => table.name === grain);

  const choose = (choice: MetricValue) => {
    setLabel(choice.label);
    setDescription(choice.description ?? '');
    setGrain(choice.grain);
    setExpression(choice.expression);
    setFormat(choice.format);
    setCheck(null);
  };

  const runCheck = async () => {
    setChecking(true);
    try {
      setCheck(await onCheck(grain, expression));
    } catch (reason: unknown) {
      setCheck({ value: null, sql: null, error: reason instanceof Error ? reason.message : String(reason) });
    } finally {
      setChecking(false);
    }
  };

  return (
    <form
      className="answer-form"
      onSubmit={(event) => {
        prevent(event, () => {
          onSubmit({ metric: { label, description: description.trim() === '' ? null : description, grain, expression, format } });
        });
      }}
    >
      <fieldset disabled={disabled}>
        {facts.choices.length > 0 && (
          <div className="answer-form__group" role="radiogroup" aria-label={t('form.metric.choices')}>
            <span className="answer-form__group-label">{t('form.metric.choices')}</span>
            {facts.choices.map((choice) => (
              <label key={`${choice.grain}:${choice.expression}`} className="answer-form__choice">
                <input
                  type="radio"
                  name="metricChoice"
                  checked={choice.grain === grain && choice.expression === expression}
                  onChange={() => {
                    choose(choice);
                  }}
                />
                <span>
                  <strong>{choice.label}</strong> <code className="metric-code">{choice.expression}</code>{' '}
                  <span className="facts__type">{t('form.metric.grainOf', { table: choice.grain })}</span>
                </span>
              </label>
            ))}
          </div>
        )}
        <label className="answer-form__field">
          {t('form.metric.label')}
          <input
            value={label}
            onChange={(event) => {
              setLabel(event.target.value);
            }}
            required
          />
        </label>
        <label className="answer-form__field">
          {t('form.name.description')}
          <input
            value={description}
            onChange={(event) => {
              setDescription(event.target.value);
            }}
          />
        </label>
        <label className="answer-form__field">
          {t('form.metric.grain')}
          <select
            value={grain}
            onChange={(event) => {
              setGrain(event.target.value);
              setCheck(null);
            }}
          >
            {facts.tables.map((table) => (
              <option key={table.name} value={table.name}>
                {table.label === table.name ? table.name : `${table.label} (${table.name})`}
              </option>
            ))}
          </select>
          <span className="panel__hint">{t('form.metric.grainHint')}</span>
        </label>
        <label className="answer-form__field">
          {t('form.metric.expression')}
          <textarea
            value={expression}
            rows={3}
            spellCheck={false}
            onChange={(event) => {
              setExpression(event.target.value);
              setCheck(null);
            }}
            required
          />
          <span className="panel__hint">{t('form.metric.expressionHint')}</span>
        </label>
        {grainTable && (
          <div className="metric-columns" aria-label={t('form.metric.columns')}>
            {grainTable.columns.map((column) => (
              <button
                key={column}
                type="button"
                className="chip"
                onClick={() => {
                  setExpression((previous) => `${previous}${previous === '' || previous.endsWith(' ') || previous.endsWith('(') ? '' : ' '}${columnReference(grainTable.name, column)}`);
                  setCheck(null);
                }}
              >
                {column}
              </button>
            ))}
          </div>
        )}
        <label className="answer-form__field">
          {t('form.metric.format')}
          <select
            value={format}
            onChange={(event) => {
              setFormat(event.target.value as MetricFormat);
            }}
          >
            {metricFormats.map((candidate) => (
              <option key={candidate} value={candidate}>
                {t(`metricFormat.${candidate}`)}
              </option>
            ))}
          </select>
        </label>
      </fieldset>
      <div className="answer-form__actions">
        <button type="button" className="button" disabled={disabled || checking || expression.trim() === '' || grain === ''} onClick={() => void runCheck()}>
          {t('form.metric.check')}
        </button>
        <button type="submit" className="button button--primary" disabled={disabled || label.trim() === '' || expression.trim() === '' || grain === ''}>
          {submitLabel}
        </button>
      </div>
      {check && (
        <div className="metric-check" aria-live="polite">
          {check.error === null && check.value !== null ? (
            <p className="metric-check__value">{t('form.metric.value', { value: formatMetricValue(check.value, format) })}</p>
          ) : (
            <p role="alert" className="decision-card__error">
              {errorText(check.code, check.parameters, check.error ?? '')}
            </p>
          )}
          {check.sql && (
            <details>
              <summary>{t('form.metric.sql')}</summary>
              <pre className="metric-check__sql">{check.sql}</pre>
            </details>
          )}
        </div>
      )}
    </form>
  );
}
