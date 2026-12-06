import { describe, expect, it } from 'vitest';
import { diffSql, tokenize } from './sqlDiff';

describe('sqlDiff', () => {
  it('keeps strings, quoted names and macros whole', () => {
    expect(tokenize(`SELECT "Order Details".x, 'it''s', {{metric:revenue}} FROM t WHERE a <= 1.5`)).toEqual([
      'SELECT',
      '"Order Details"',
      '.',
      'x',
      ',',
      "'it''s'",
      ',',
      '{{metric:revenue}}',
      'FROM',
      't',
      'WHERE',
      'a',
      '<=',
      '1.5',
    ]);
  });

  it('marks the tokens only one query has, ignoring keyword case', () => {
    const diff = diffSql('SELECT SUM(price * qty) FROM lines', 'select SUM(price * qty * (1 - discount)) from lines');

    expect(diff.left.filter((token) => token.kind === 'changed')).toEqual([]);
    expect(diff.right.filter((token) => token.kind === 'changed').map((token) => token.text)).toEqual(['*', '(', '1', '-', 'discount', ')']);
  });

  it('handles removals and empty queries', () => {
    expect(
      diffSql('SELECT a, b FROM t', 'SELECT a FROM t')
        .left.filter((token) => token.kind === 'changed')
        .map((token) => token.text),
    ).toEqual([',', 'b']);
    expect(diffSql('', 'SELECT 1').right.every((token) => token.kind === 'changed')).toBe(true);
    expect(diffSql('SELECT 1 x', '').left.at(-1)).toEqual({
      text: 'x',
      kind: 'changed',
    });
  });
});
