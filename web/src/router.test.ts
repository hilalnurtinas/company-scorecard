import { describe, expect, it } from 'vitest';
import {
  matchRoute,
  newQuotePath,
  quotePath,
  quotesPath,
  revenueLinePath,
  targetMonthPath,
  targetQuarterPath,
  targetsYearPath,
  expenseCategoriesPath,
  expensePath,
  expensesMonthPath,
  newExpensePath,
} from './router';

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

  it('gelir planı adresleri eşlendiğinde iken liste panelsiz, satır kimliğiyle panel açık eşlenir', () => {
    const LINE = 'd0000001-0000-4000-8000-000000000001';
    expect(matchRoute('/is-ve-gelir-plani')).toEqual({ name: 'revenue', lineId: undefined });
    expect(matchRoute(`/is-ve-gelir-plani/${LINE}`)).toEqual({ name: 'revenue', lineId: LINE });
    expect(revenueLinePath(LINE)).toBe(`/is-ve-gelir-plani/${LINE}`);
  });

  it.each(['/is-ve-gelir-plani/abc', '/is-ve-gelir-plani/', '/is-ve-gelir-plani/İŞ-001'])(
    'geçersiz satır kimlikli %s eşlendiğinde iken bilinmeyen adrestir',
    (path) => {
      expect(matchRoute(path)).toEqual({ name: 'unknown' });
    },
  );

  it('hedef adresleri eşlendiğinde iken yılsız, yıllı, ay ve çeyrek paneli açık eşlenir (spec 0015)', () => {
    expect(matchRoute('/hedefler')).toEqual({
      name: 'targets',
      year: undefined,
      panel: { kind: 'none' },
    });
    expect(matchRoute('/hedefler/2026')).toEqual({
      name: 'targets',
      year: 2026,
      panel: { kind: 'none' },
    });
    expect(matchRoute('/hedefler/2026/ay/1')).toEqual({
      name: 'targets',
      year: 2026,
      panel: { kind: 'month', index: 1 },
    });
    expect(matchRoute('/hedefler/2025/ay/12')).toEqual({
      name: 'targets',
      year: 2025,
      panel: { kind: 'month', index: 12 },
    });
    expect(matchRoute('/hedefler/2027/ceyrek/4')).toEqual({
      name: 'targets',
      year: 2027,
      panel: { kind: 'quarter', index: 4 },
    });
    expect(targetsYearPath(2026)).toBe('/hedefler/2026');
    expect(targetMonthPath(2026, 11)).toBe('/hedefler/2026/ay/11');
    expect(targetQuarterPath(2026, 4)).toBe('/hedefler/2026/ceyrek/4');
  });

  it.each([
    '/hedefler/',
    '/hedefler/26',
    '/hedefler/abcd',
    '/hedefler/2026/',
    '/hedefler/2026/ay',
    '/hedefler/2026/ay/0',
    '/hedefler/2026/ay/13',
    '/hedefler/2026/ay/01',
    '/hedefler/2026/ceyrek/0',
    '/hedefler/2026/ceyrek/5',
    '/hedefler/2026/yil',
    '/hedefler/2026/ay/12/fazla',
  ])('geçersiz hedef adresi %s eşlendiğinde iken bilinmeyen adrestir', (path) => {
    expect(matchRoute(path)).toEqual({ name: 'unknown' });
  });
  it('gider adresleri eşlendiğinde iken aysız, aylı, yeni, gider ve kategoriler paneli eşlenir (spec 0019)', () => {
    const id = 'd0000001-0000-4000-8000-000000000003';
    expect(matchRoute('/giderler')).toEqual({
      name: 'expenses',
      period: undefined,
      panel: { kind: 'none' },
    });
    expect(matchRoute('/giderler/2026-12')).toEqual({
      name: 'expenses',
      period: '2026-12',
      panel: { kind: 'none' },
    });
    expect(matchRoute('/giderler/2026-12/yeni')).toEqual({
      name: 'expenses',
      period: '2026-12',
      panel: { kind: 'new' },
    });
    expect(matchRoute(`/giderler/2026-12/${id}`)).toEqual({
      name: 'expenses',
      period: '2026-12',
      panel: { kind: 'expense', id },
    });
    expect(matchRoute('/giderler/2026-12/kategoriler')).toEqual({
      name: 'expenses',
      period: '2026-12',
      panel: { kind: 'categories' },
    });
    for (const unknown of [
      '/giderler/2026-13',
      '/giderler/2026-1',
      '/giderler/2026-12/x',
      '/giderler/2026-12/yeni/fazla',
    ]) {
      expect(matchRoute(unknown)).toEqual({ name: 'unknown' });
    }
    expect(expensesMonthPath('2026-12')).toBe('/giderler/2026-12');
    expect(newExpensePath('2026-12')).toBe('/giderler/2026-12/yeni');
    expect(expensePath('2026-12', id)).toBe(`/giderler/2026-12/${id}`);
    expect(expenseCategoriesPath('2026-12')).toBe('/giderler/2026-12/kategoriler');
  });

  it('müşteri teklif adresi eşlendiğinde iken oturumsuz sayfa rotası döner (spec 0029)', () => {
    expect(matchRoute('/musteri-teklif')).toEqual({ name: 'sharedQuote' });
  });
});
