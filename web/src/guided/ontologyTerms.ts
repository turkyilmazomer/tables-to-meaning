import type { DecisionValue, RelationshipFacts } from '../api/guided';
import { t } from '../i18n';

/** One statement an answer adds to the ontology: the OWL/RDF term and what it says, in words. */
export interface OntologyStatement {
  term: string;
  text: string;
}

const characteristics = {
  functional: { term: 'owl:FunctionalProperty', key: 'becomes.characteristic.functional' },
  inverseFunctional: { term: 'owl:InverseFunctionalProperty', key: 'becomes.characteristic.inverseFunctional' },
  transitive: { term: 'owl:TransitiveProperty', key: 'becomes.characteristic.transitive' },
  symmetric: { term: 'owl:SymmetricProperty', key: 'becomes.characteristic.symmetric' },
} as const;

function characteristicStatement(token: string): OntologyStatement | null {
  const key = camel(token);
  if (!(key in characteristics)) return null;
  const known = characteristics[key as keyof typeof characteristics];
  return { term: known.term, text: t(known.key) };
}

function camel(token: string): string {
  return token.charAt(0).toLowerCase() + token.slice(1);
}

/**
 * What an answer becomes in the ontology, following the mapping the server applies (docs/how-it-works.md): a role
 * becomes a class, a link or a list of values; a name becomes labels; a relationship becomes an object property with
 * its characteristics; a metric becomes a certified definition that queries use through its placeholder.
 */
export function ontologyStatements(targetId: string, answer: DecisionValue | null, relationship: RelationshipFacts | null = null): OntologyStatement[] {
  if (!answer) return [];
  if (answer.role === 'concept') return [{ term: 'owl:Class', text: t('becomes.concept', { target: targetId }) }];
  if (answer.role === 'linkTable') return [{ term: 'owl:ObjectProperty', text: t('becomes.linkTable') }];
  if (answer.role === 'enumeration') return [{ term: 'skos:ConceptScheme', text: t('becomes.enumeration') }];
  if (answer.name) {
    const name = answer.name;
    return [
      { term: 'rdfs:label', text: `"${name.label}"` },
      ...(name.description ? [{ term: 'rdfs:comment', text: `"${name.description}"` }] : []),
      ...name.synonyms.map((synonym) => ({ term: 'skos:altLabel', text: `"${synonym}"` })),
    ];
  }
  if (answer.relationship) {
    const value = answer.relationship;
    const [from, to] = relationship
      ? value.direction === 'reverse'
        ? [relationship.toLabel, relationship.fromLabel]
        : [relationship.fromLabel, relationship.toLabel]
      : [null, null];
    return [
      { term: 'owl:ObjectProperty', text: from && to ? t('becomes.property', { name: value.name, from, to }) : value.name },
      ...value.characteristics.map(characteristicStatement).filter((statement) => statement !== null),
      ...(value.inverse ? [{ term: 'owl:inverseOf', text: t('becomes.inverse', { name: value.inverse }) }] : []),
      ...(value.inferChain ? [{ term: 'rdfs:subPropertyOf', text: t('becomes.chain', { name: value.name }) }] : []),
      ...(value.defineValueClasses ? [{ term: 'owl:hasValue', text: t('becomes.valueClasses') }] : []),
    ];
  }
  if (answer.metric) {
    return [{ term: `{{metric:${targetId}}}`, text: t('becomes.metric', { grain: answer.metric.grain }) }];
  }
  return [];
}
