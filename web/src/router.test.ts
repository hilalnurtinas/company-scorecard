import { afterEach, describe, expect, it } from 'vitest';
import {
  matchRoute,
  navigate,
  newQuotePath,
  quotePath,
  quotesPath,
  revenueJobPath,
  revenueLinePath,
  targetMonthPath,
  targetQuarterPath,
  targetsYearPath,
  expenseCategoriesPath,
  expensePath,
  expensesMonthPath,
  newExpensePath,
  settingsPathFor,
  rememberReturnPath,
  safeReturnPath,
  takeReturnPath,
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

  // Spec 0037 Req 2 — iş panelinin kendi adresi; açan satır adreste değil `history.state`'te (R3).
  describe('iş paneli', () => {
    const JOB = 'e0000006-0000-4000-8000-000000000006';
    const LINE = 'd0000001-0000-4000-8000-000000000001';

    afterEach(() => {
      window.history.replaceState(null, '', '/');
    });

    it('iş adresi eşlendiğinde iken iş paneli rotası satır kimliksiz döner; satır adresi iş kimliksizdir', () => {
      expect(revenueJobPath(JOB)).toBe(`/is-ve-gelir-plani/isler/${JOB}`);
      expect(matchRoute(revenueJobPath(JOB))).toStrictEqual({
        name: 'revenue',
        lineId: undefined,
        jobId: JOB,
      });
      expect(matchRoute(revenueLinePath(LINE))).toStrictEqual({
        name: 'revenue',
        lineId: LINE,
        jobId: undefined,
      });
      expect(matchRoute('/is-ve-gelir-plani')).toStrictEqual({
        name: 'revenue',
        lineId: undefined,
        jobId: undefined,
      });
    });

    it.each([
      '/is-ve-gelir-plani/isler',
      '/is-ve-gelir-plani/isler/',
      '/is-ve-gelir-plani/isler/abc',
      '/is-ve-gelir-plani/isler/İŞ-006',
      `/is-ve-gelir-plani/isler/${JOB}/fazla`,
    ])('geçersiz iş adresi %s eşlendiğinde iken bilinmeyen adrestir', (path) => {
      expect(matchRoute(path)).toEqual({ name: 'unknown' });
    });

    it("durumla gezinildiğinde iken açan satır history.state'te durur, adreste görünmez; durumsuz gezinme onu taşımaz", () => {
      window.history.replaceState(null, '', revenueLinePath(LINE));
      navigate(revenueJobPath(JOB), { state: { fromLineId: LINE } });

      expect(window.location.pathname).toBe(revenueJobPath(JOB));
      expect(window.location.search).toBe('');
      expect(window.history.state).toEqual({ fromLineId: LINE });

      navigate(revenueLinePath(LINE));
      expect(window.history.state).toBeNull();

      navigate(revenueJobPath(JOB), { replace: true, state: { fromLineId: LINE } });
      expect(window.history.state).toEqual({ fromLineId: LINE });
    });
  });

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

  it('Ayarlar adresleri eşlendiğinde iken /ayarlar rol yönlendirme rotası, sekmeler kendi rotası olur (spec 0038 Req 10)', () => {
    expect(matchRoute('/ayarlar')).toEqual({ name: 'settings' });
    expect(matchRoute('/ayarlar/kullanicilar')).toEqual({ name: 'users' });
    expect(matchRoute('/ayarlar/eposta-ozeti')).toEqual({ name: 'weeklySummary' });
    expect(matchRoute('/ayarlar/eposta-ozeti/fazla')).toEqual({ name: 'unknown' });
    expect(settingsPathFor('owner')).toBe('/ayarlar/kullanicilar');
    for (const role of ['sales', 'finance', 'viewer'] as const) {
      expect(settingsPathFor(role)).toBe('/ayarlar/eposta-ozeti');
    }
  });

  it('özet kapatma adresi eşlendiğinde iken oturumsuz sayfa rotası döner; bağlantı yolda değil fragmentta (spec 0038 Req 11)', () => {
    expect(matchRoute('/ozet-kapat')).toEqual({ name: 'unsubscribe' });
    expect(matchRoute('/ozet-kapat/abc')).toEqual({ name: 'unknown' });
  });

  // Spec 0039 Req 8, AC-8: girişten sonra dönüş adresi yalnız uygulama içi yol.
  describe('dönüş adresi', () => {
    const JOB = 'e0000006-0000-4000-8000-000000000006';

    it.each([
      `/is-ve-gelir-plani/isler/${JOB}`,
      `/is-ve-gelir-plani/isler/${JOB}?sekme=tahsilat#not`,
      '/',
      '/hedefler/2026/ay/12',
      '/teklif-hatti/teklifler?durum=acik',
      '/giderler#kategori',
    ])('uygulama içi %s verildiğinde iken olduğu gibi kabul edilir', (path) => {
      expect(safeReturnPath(path)).toBe(path);
    });

    it.each([
      '//kotu.example',
      '//kotu.example/is-ve-gelir-plani',
      'https://kotu.example',
      'https://kotu.example/is-ve-gelir-plani',
      'http:/kotu.example',
      'javascript:alert(1)',
      'JavaScript:alert(1)',
      '/login',
      '/login?donus=/hedefler',
      '/login#x',
      '/./login',
      '/\\kotu.example',
      '/\tkotu',
      'is-ve-gelir-plani',
      '',
      null,
      undefined,
    ])('%s verildiğinde iken reddedilir ve karneye (/) gidilir', (path) => {
      expect(safeReturnPath(path)).toBe('/');
    });

    it('adres hatırlandığında iken bir kez okunur; reddedilen adres karne olur', () => {
      rememberReturnPath(`/is-ve-gelir-plani/isler/${JOB}?a=1#b`);
      expect(takeReturnPath()).toBe(`/is-ve-gelir-plani/isler/${JOB}?a=1#b`);
      expect(takeReturnPath()).toBe('/');

      rememberReturnPath('//kotu.example');
      expect(takeReturnPath()).toBe('/');
    });
  });
});
