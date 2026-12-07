import { tokenize, type DiffToken } from './sqlDiff';

/** A token and the whitespace written before it. */
export interface LaidOutToken {
  token: DiffToken;
  before: string;
}

const keywordsBeforeBracket = new Set(['from', 'join', 'in', 'as', 'on', 'and', 'or', 'where', 'select', 'not', 'exists', 'union', 'then', 'else', 'when']);

/** Clauses that start a new line, indented by how deep they sit in brackets. */
const clauses = new Set(['select', 'from', 'where', 'group', 'order', 'having', 'limit', 'union', 'with', 'join', 'left', 'inner', 'cross', 'outer']);
const joinModifiers = new Set(['left', 'inner', 'cross', 'outer', 'natural']);

/**
 * Whether a token is written after a space: not around a dot, not after an opening bracket, not before a closing
 * bracket or a comma, and not between a function name and its bracket.
 */
function spaced(previous: string | undefined, current: string): boolean {
  if (previous === undefined || previous === '.' || previous === '(' || current === '.' || current === ',' || current === ')') return false;
  return !(current === '(' && /^[A-Za-z_]\w*$/.test(previous) && !keywordsBeforeBracket.has(previous.toLowerCase()));
}

/**
 * Lays a query out for reading: one clause per line (SELECT, FROM, each JOIN, WHERE, GROUP BY, ORDER BY…), indented
 * inside brackets, with the usual spacing. Only whitespace changes, so the text is the same query.
 */
export function layoutSql(tokens: DiffToken[]): LaidOutToken[] {
  let depth = 0;
  return tokens.map((token, index) => {
    const previous = tokens[index - 1]?.text;
    const word = token.text.toLowerCase();
    const startsClause =
      index > 0 && clauses.has(word) && previous !== '(' && !(word === 'join' && previous !== undefined && joinModifiers.has(previous.toLowerCase())) && !(word === 'outer' && previous?.toLowerCase() === 'left');
    const before = startsClause ? `\n${'  '.repeat(depth)}` : spaced(previous, token.text) ? ' ' : '';
    if (token.text === '(') depth += 1;
    if (token.text === ')') depth = Math.max(0, depth - 1);
    return { token, before };
  });
}

/** A query as tokens to lay out; null when it holds comments, which the tokens would not keep. */
export function sqlTokens(sql: string): DiffToken[] | null {
  if (sql.includes('--') || sql.includes('/*')) return null;
  return tokenize(sql).map((text) => ({ text, kind: 'same' as const }));
}
