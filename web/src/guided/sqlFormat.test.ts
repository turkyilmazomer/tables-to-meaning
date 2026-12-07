import { describe, expect, it } from 'vitest';
import { layoutSql, sqlTokens } from './sqlFormat';

function text(sql: string): string {
  const tokens = sqlTokens(sql);
  if (!tokens) return sql;
  return layoutSql(tokens).map(({ token, before }) => before + token.text).join('');
}

describe('layoutSql', () => {
  it('puts each clause on its own line and keeps the query', () => {
    const sql = 'SELECT g.Name, SUM(il.UnitPrice * il.Quantity) AS revenue FROM InvoiceLine il JOIN Track t ON il.TrackId = t.TrackId LEFT JOIN Genre g ON t.GenreId = g.GenreId GROUP BY g.Name ORDER BY revenue DESC LIMIT 5';

    expect(text(sql)).toBe(
      [
        'SELECT g.Name, SUM(il.UnitPrice * il.Quantity) AS revenue',
        'FROM InvoiceLine il',
        'JOIN Track t ON il.TrackId = t.TrackId',
        'LEFT JOIN Genre g ON t.GenreId = g.GenreId',
        'GROUP BY g.Name',
        'ORDER BY revenue DESC',
        'LIMIT 5',
      ].join('\n'),
    );
  });

  it('indents clauses inside brackets and keeps strings whole', () => {
    expect(text("SELECT COUNT(*) FROM Employee WHERE ReportsTo = (SELECT EmployeeId FROM Employee WHERE LastName = 'O''Hara')")).toBe(
      ["SELECT COUNT(*)", 'FROM Employee', 'WHERE ReportsTo = (SELECT EmployeeId', '  FROM Employee', "  WHERE LastName = 'O''Hara')"].join('\n'),
    );
  });

  it('leaves a query with comments as it is', () => {
    expect(sqlTokens('SELECT 1 -- one')).toBeNull();
  });
});
