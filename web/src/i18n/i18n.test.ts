import { afterEach, describe, expect, it } from 'vitest';
import { problemMessage } from '../api/client';
import en from './en.json';
import tr from './tr.json';
import { errorText, formatNumber, getLocale, initialLocale, isMessageKey, setLocale, t } from './index';

const placeholders = (text: string) => [...new Set([...text.matchAll(/\{(\w+)\}/g)].map((match) => match[1]))].sort();

describe('i18n', () => {
  afterEach(() => {
    setLocale('en');
    localStorage.clear();
  });

  it('has no empty English messages', () => {
    expect(Object.entries(en).filter(([, value]) => value.trim() === '')).toEqual([]);
  });

  it('replaces placeholders and leaves unknown ones visible', () => {
    expect(t('detail.rows', { value: 42 })).toBe('42 rows');
    expect(t('detail.rows')).toBe('{value} rows');
  });

  it('recognizes message keys', () => {
    expect(isMessageKey('count.tables')).toBe(true);
    expect(isMessageKey('count.unknown')).toBe(false);
  });

  it('has every key in Turkish with the same placeholders, and no empty text', () => {
    const english = en as Record<string, string>;
    const turkish = tr as Record<string, string>;

    expect(Object.keys(turkish).sort()).toEqual(Object.keys(english).sort());
    const mismatched = Object.keys(english).filter((key) => placeholders(english[key] ?? '').join() !== placeholders(turkish[key] ?? '').join());
    expect(mismatched).toEqual([]);
    expect(Object.entries(turkish).filter(([, text]) => text.trim() === '')).toEqual([]);
  });

  it('starts with the remembered choice, else Turkish for a Turkish browser, else English', () => {
    const remembered = (value: string | null) => ({ getItem: () => value });

    expect(initialLocale(remembered('en'), ['tr-TR'])).toBe('en');
    expect(initialLocale(remembered('tr'), ['en-US'])).toBe('tr');
    expect(initialLocale(remembered(null), ['tr-TR', 'en'])).toBe('tr');
    expect(initialLocale(remembered(null), ['de-DE', 'en-US'])).toBe('en');
    expect(initialLocale(remembered('fr'), ['tr'])).toBe('tr');
    expect(initialLocale({ getItem: () => { throw new Error('denied'); } }, ['tr'])).toBe('tr');
  });

  it('switches the language, remembers it and sets the page language', () => {
    setLocale('tr');

    expect(getLocale()).toBe('tr');
    expect(localStorage.getItem('ttm.lang')).toBe('tr');
    expect(document.documentElement.lang).toBe('tr');
    expect(t('step.complete')).toBe('Adımı tamamla');
    expect(formatNumber(1234567.5)).toBe('1.234.567,5');
    setLocale('en');
    expect(t('step.complete')).toBe('Complete step');
    expect(formatNumber(1234567.5)).toBe('1,234,567.5');
  });

  it('words a server error from its code with numbers in the UI language, and falls back to the title', () => {
    setLocale('tr');
    expect(errorText('upload.tooManyRows', { rows: '2000001', limit: '2000000' }, 'English title')).toBe('Veritabanında 2.000.001 satır var; sınır 2.000.000.');
    expect(errorText('guard.invalid', { detail: 'no such column: Nope' }, 'x')).toBe('Sorgu geçerli bir SQL değil: no such column: Nope');
    expect(errorText('unknown.code', {}, 'English title')).toBe('English title');
    expect(errorText(null, null, 'English title')).toBe('English title');
    expect(problemMessage({ title: 'Session not found or expired.', code: 'session.expired' }, 'Not Found')).toMatch(/^Bu oturumun süresi doldu/);
    expect(problemMessage({}, 'Not Found')).toBe('Not Found');
  });
});
