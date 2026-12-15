import { describe, expect, it } from 'vitest';
import { defaultLanguage, initialLanguage, resources } from './index';

function keys(value: unknown, prefix = ''): string[] {
  if (typeof value !== 'object' || value === null) return [prefix];
  return Object.entries(value).flatMap(([k, v]) => keys(v, prefix ? `${prefix}.${k}` : k));
}

describe('translations', () => {
  it('have the same keys in hy, ru and en', () => {
    const en = keys(resources.en.translation).sort();
    expect(keys(resources.hy.translation).sort()).toEqual(en);
    expect(keys(resources.ru.translation).sort()).toEqual(en);
  });

  it('default to Armenian and remember a supported choice only', () => {
    expect(defaultLanguage).toBe('hy');
    expect(initialLanguage({ getItem: () => null })).toBe('hy');
    expect(initialLanguage({ getItem: () => 'ru' })).toBe('ru');
    expect(initialLanguage({ getItem: () => 'de' })).toBe('hy');
  });
});
