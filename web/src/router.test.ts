import { describe, expect, it } from 'vitest';
import { matchRoute, newQuotePath, quotePath, quotesPath } from './router';

const CUSTOMER = '44444444-4444-4444-8444-444444444444';
const QUOTE = 'c0000040-0000-4000-8000-000000000040';
const LIST = '/teklif-hatti/teklifler';

describe('router', () => {
  it('teklif adresleri eşlendiğinde iken süzgeçsiz panel rotaları süzgeçsiz kalır', () => {
    expect(matchRoute(LIST)).toEqual({
      name: 'quotes',
      panel: { kind: 'none' },
      customerId: undefined,
    });
    expect(matchRoute(`${LIST}/yeni`)).toEqual({
      name: 'quotes',
      panel: { kind: 'new' },
      customerId: undefined,
    });
    expect(matchRoute(`${LIST}/${QUOTE}`)).toEqual({
      name: 'quotes',
      panel: { kind: 'quote', id: QUOTE },
      customerId: undefined,
    });
  });

  it('süzülmüş teklif adresleri eşlendiğinde iken panel açıkken de süzgeç korunur', () => {
    const base = `${LIST}/musteri/${CUSTOMER}`;
    expect(matchRoute(base)).toEqual({
      name: 'quotes',
      panel: { kind: 'none' },
      customerId: CUSTOMER,
    });
    expect(matchRoute(`${base}/yeni`)).toEqual({
      name: 'quotes',
      panel: { kind: 'new' },
      customerId: CUSTOMER,
    });
    expect(matchRoute(`${base}/${QUOTE}`)).toEqual({
      name: 'quotes',
      panel: { kind: 'quote', id: QUOTE },
      customerId: CUSTOMER,
    });
  });

  it.each([
    `${LIST}/musteri/abc`,
    `${LIST}/musteri/abc/yeni`,
    `${LIST}/musteri/${CUSTOMER}/abc`,
    `${LIST}/musteri/${CUSTOMER}/${QUOTE}/fazla`,
    `${LIST}/musteri/${CUSTOMER}/`,
  ])('geçersiz kimlikli %s eşlendiğinde iken bilinmeyen adrestir', (path) => {
    expect(matchRoute(path)).toEqual({ name: 'unknown' });
  });

  it('adres kurulduğunda iken süzgeç verilmişse süzülmüş adres döner', () => {
    expect(quotesPath()).toBe(LIST);
    expect(quotesPath(CUSTOMER)).toBe(`${LIST}/musteri/${CUSTOMER}`);
    expect(newQuotePath()).toBe(`${LIST}/yeni`);
    expect(newQuotePath(CUSTOMER)).toBe(`${LIST}/musteri/${CUSTOMER}/yeni`);
    expect(quotePath(QUOTE)).toBe(`${LIST}/${QUOTE}`);
    expect(quotePath(QUOTE, CUSTOMER)).toBe(`${LIST}/musteri/${CUSTOMER}/${QUOTE}`);
  });
});
