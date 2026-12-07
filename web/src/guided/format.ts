import type { AssumptionNote, Characteristic, DecisionValue, FieldMatch, GuidedStep, MetricFormat } from '../api/guided';
import type { Evidence, TableRole } from '../api/types';
import { isMessageKey, t } from '../i18n';

const roleKeys = {
  concept: 'role.concept',
  linkTable: 'role.linkTable',
  enumeration: 'role.enumeration',
} as const;

const characteristicKeys = {
  functional: 'characteristic.functional',
  inverseFunctional: 'characteristic.inverseFunctional',
  transitive: 'characteristic.transitive',
  symmetric: 'characteristic.symmetric',
} as const;

/** Server tokens are PascalCase enum names ("Functional", "InferChain"); the UI uses camelCase. */
function camel(token: string): string {
  return token.charAt(0).toLowerCase() + token.slice(1);
}

export function roleLabel(role: TableRole): string {
  return t(roleKeys[role]);
}

/** Readable name of a characteristic token, including the "also infer indirect chain" option. */
export function tokenLabel(token: string): string {
  const key = camel(token);
  if (key === 'inferChain') return t('characteristic.inferChain');
  return key in characteristicKeys ? t(characteristicKeys[key as Characteristic]) : token;
}

/** One-line summary of an answer for the card. */
export function formatAnswer(value: DecisionValue): string {
  if (value.role) return roleLabel(value.role);
  if (value.name) {
    const synonyms = value.name.synonyms.length > 0 ? ` (${value.name.synonyms.join(', ')})` : '';
    return `${value.name.label}${synonyms}`;
  }
  if (value.relationship) {
    const relationship = value.relationship;
    const parts = [relationship.name, t(`direction.${relationship.direction}`)];
    parts.push(...relationship.characteristics.map((characteristic) => tokenLabel(characteristic)));
    if (relationship.inferChain) parts.push(t('characteristic.inferChain'));
    if (relationship.inverse) parts.push(t('answer.inverse', { name: relationship.inverse }));
    if (relationship.defineValueClasses) parts.push(t('form.relationship.valueClasses'));
    return parts.join(' · ');
  }
  if (value.metric) {
    const metric = value.metric;
    const result = metric.result === null || metric.result === undefined ? '' : ` = ${formatMetricValue(metric.result, metric.format)}`;
    return `${metric.label}${result} · ${metric.expression}`;
  }
  return '—';
}

/** A metric value in its display format (English number formatting). */
export function formatMetricValue(value: number, format: MetricFormat): string {
  switch (format) {
    case 'currency':
      return value.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    case 'percent':
      return `${value.toLocaleString('en-US', { maximumFractionDigits: 1 })}%`;
    case 'minutes':
      return t('metric.minutes', { value: value.toLocaleString('en-US', { maximumFractionDigits: 1 }) });
    default:
      return value.toLocaleString('en-US', { maximumFractionDigits: 2 });
  }
}

/** Explains a field comparison, e.g. "Expected: also infer indirect chain". */
export function describeField(field: FieldMatch): string {
  const name = t(`field.${field.field}`);
  if (field.matched) return t('match.fieldMatched', { field: name });
  const details = [
    ...field.missing.map((token) => t('match.expected', { value: tokenLabel(token) })),
    ...field.unexpected.map((token) => t('match.notExpected', { value: tokenLabel(token) })),
  ];
  return details.length > 0 ? `${name}: ${details.join('; ')}` : t('match.fieldDiffers', { field: name });
}

/** Note for an explanation that assumes an earlier choice the user did not make. */
export function describeAssumption(note: AssumptionNote): string {
  if (note.step === 'classifyTables') {
    return t('assumption.role', {
      target: note.targetId,
      expected: roleLabel(camel(note.expected) as TableRole),
      actual: roleLabel(camel(note.actual) as TableRole),
    });
  }
  return note.actual === ''
    ? t('assumption.labelMissing', { target: note.targetId, expected: note.expected })
    : t('assumption.label', { target: note.targetId, expected: note.expected, actual: note.actual });
}

/** Which form an item uses. */
export function answerKind(step: GuidedStep): 'role' | 'name' | 'relationship' | null {
  if (step === 'classifyTables') return 'role';
  if (step === 'nameConcepts') return 'name';
  if (step === 'defineRelationships') return 'relationship';
  return null;
}

/** Whether two suggestions propose the same answer (role, label, or relationship name, direction and characteristics). */
export function sameProposal(left: DecisionValue, right: DecisionValue): boolean {
  if (left.role || right.role) return left.role === right.role;
  if (left.name || right.name) return (left.name?.label.trim().toLowerCase() ?? '') === (right.name?.label.trim().toLowerCase() ?? '');
  const a = left.relationship;
  const b = right.relationship;
  if (!a || !b) return false;
  const sorted = (values: string[]) => [...values].sort().join(',');
  return a.name.trim().toLowerCase() === b.name.trim().toLowerCase() && a.direction === b.direction && a.inferChain === b.inferChain && sorted(a.characteristics) === sorted(b.characteristics);
}

/** The model that produced an AI suggestion (recorded as the first evidence item). */
export function servedModel(evidence: readonly { kind: string; description: string }[]): string {
  return evidence.find((item) => item.kind === 'llm-model')?.description ?? '';
}

/** The text of a piece of evidence: from the resources when it carries a reason code, else the server's text. */
export function evidenceText(evidence: Evidence): string {
  const key = evidence.code ? `reason.${evidence.code}` : null;
  return key && isMessageKey(key) ? t(key, evidence.parameters ?? {}) : evidence.description;
}
