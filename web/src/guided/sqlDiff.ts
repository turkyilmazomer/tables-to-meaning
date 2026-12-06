/** A token of one side of a SQL diff. */
export interface DiffToken {
  text: string;
  /** In both queries, or only in this one. */
  kind: 'same' | 'changed';
}

const tokenPattern = /'(?:[^']|'')*'|"(?:[^"]|"")*"|\[[^\]]*]|[A-Za-z_][A-Za-z0-9_]*|\d+(?:\.\d+)?|\{\{[^}]*}}|<=|>=|<>|!=|\|\||\S/g;

/** Splits a query into tokens (whitespace is dropped; strings and quoted names stay whole). */
export function tokenize(sql: string): string[] {
  return sql.match(tokenPattern) ?? [];
}

function same(left: string, right: string): boolean {
  return /^[A-Za-z_]/.test(left) ? left.toLowerCase() === right.toLowerCase() : left === right;
}

/**
 * Token-level diff of two queries (longest common subsequence; keywords compared case-insensitively). Each side lists
 * its tokens, marked as shared or changed.
 */
export function diffSql(left: string, right: string): { left: DiffToken[]; right: DiffToken[] } {
  const a = tokenize(left);
  const b = tokenize(right);
  const width = b.length + 1;
  const table = new Array<number>((a.length + 1) * width).fill(0);
  const length = (i: number, j: number) => table[i * width + j] ?? 0;
  for (let i = a.length - 1; i >= 0; i--) {
    for (let j = b.length - 1; j >= 0; j--) {
      table[i * width + j] = same(a[i] ?? '', b[j] ?? '') ? length(i + 1, j + 1) + 1 : Math.max(length(i + 1, j), length(i, j + 1));
    }
  }

  const leftTokens: DiffToken[] = [];
  const rightTokens: DiffToken[] = [];
  let i = 0;
  let j = 0;
  while (i < a.length && j < b.length) {
    const left = a[i] ?? '';
    const right = b[j] ?? '';
    if (same(left, right)) {
      leftTokens.push({ text: left, kind: 'same' });
      rightTokens.push({ text: right, kind: 'same' });
      i++;
      j++;
    } else if (length(i + 1, j) >= length(i, j + 1)) {
      leftTokens.push({ text: left, kind: 'changed' });
      i++;
    } else {
      rightTokens.push({ text: right, kind: 'changed' });
      j++;
    }
  }
  leftTokens.push(...a.slice(i).map((text) => ({ text, kind: 'changed' as const })));
  rightTokens.push(...b.slice(j).map((text) => ({ text, kind: 'changed' as const })));
  return { left: leftTokens, right: rightTokens };
}
