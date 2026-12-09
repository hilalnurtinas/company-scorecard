# Spec 0010 — Mobilde menü şeridinin yüksekliği (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0010-plan.md`
- Self-critique: done
- Source: `specs/backlog.md` B-16 (spec 0004 VERIFY round 1)
- Design: Mockup: https://claude.ai/artifact/VpUe62nfMe3Ygi5Bya2Qb5 · kaynak: docs/design/mockups/0010/index.html @803dcf9 — değişen durumlar: Karne · boş, yükleniyor, hata (390×844)
- Supersedes: 0004/AC-7 (yalnız mobil üst şeridin yüksekliği; mockup 0004'ün 390×844 görünümü) — AC-7'nin geri kalanı aynen geçerli

## Intent
Telefonda (≤560 px) yan menü sayfanın üstünde yatay bir şerittir; sayfa içeriği kısa olduğunda
(karne boş ya da hata durumu) şerit boş alanı paylaşıp uzuyor ve hata durumunda ekranın üçte
birini kaplıyor. Şerit her zaman yalnız içeriği kadar yüksek olmalı; boş alan sayfa içeriğine
kalmalı. Değişiklik tasarım sisteminin kabuğunda (`Sidebar`, `sk-shell`) yapılır ve tüm sayfalara
uygulanır.

## Changed behavior
- [ ] CB-1 — 390×844'te menü şeridinin yüksekliği içeriği kadardır (tek satır: marka + bağlantılar)
  ve sayfa içeriğinin uzunluğundan bağımsızdır: Karne · boş, yükleniyor ve hata durumlarında aynı
  yükseklik; şeridin altında boş koyu alan kalmaz.
- [ ] CB-2 — Sayfa içeriği ekranı doldurmadığında artan yükseklik içerik alanına (üst çubuk ve
  sayfa) kalır; sayfa arka planı ekranın altına kadar uzanır.
- [ ] CB-3 — Tasarım sisteminin kaynağı (`docs/design/design-system/project/components/bundle.css`)
  ve `Sidebar` README'si bu kuralı taşır; uygulamadaki kopya (`web/src/styles/bundle.css`)
  `gen:styles` ile yeniden üretilir, elle düzenlenmez.

## Preserved behavior
- [ ] PB-1 — Masaüstünde (1440×900) kabuk aynıdır: solda 220 px koyu yan menü, sağda içerik; menü
  ekran yüksekliği boyunca uzanır.
- [ ] PB-2 — 390×844'te sayfa yatay kaymaz; menü şeridi kendi içinde yatay kayar; karnede
  kahraman kartlar 2×2 (0004 AC-7'nin geri kalanı).
- [ ] PB-3 — Teklif Hattı ve Müşteriler sayfaları mobilde aynı kabukla açılır; içerik uzun olduğunda
  sayfa normal kayar, şerit üstte kalır (yapışkan değil — bugünkü gibi).

## Out of scope
- Menünün mobilde açılır/kapanır (hamburger) bir menüye dönüşmesi; yapışkan şerit.
- Masaüstü yan menüsünün genişliği ya da görünümü.
- Yayımlanmış tasarım sistemi artifact'inin güncellenmesi (`docs/process.md`'deki bağlantı) —
  ayrı karar; bu spec repodaki kaynağı günceller.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
