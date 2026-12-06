# Spec 0001 — Otomatik triyaj (kalıcı triyaj politikası)

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0001-plan.md`
- Self-critique: done

## Intent
Proje sahibi, review ve verify bulgularının her birinde insan onayı beklenmesinin teslimi
yavaşlattığını düşünüyor. Bundan sonra bulguların triyajını ajan, önceden verilmiş kalıcı bir
politikaya göre yapar: High ve Medium bulgular ajanın önerisiyle hemen düzeltilir; Low ve diğer
bulgular iki tur denenir, kalanı backlog'a gider ve proje sahibi sonra toplu karar verir.
Başarı: bir özellik, triyaj kapısında beklemeden review → düzeltme → verify döngüsünü tamamlar ve
her triyaj kararı dosyada görünür kalır. Yapılmayan: spec, plan ve ship kapıları kaldırılmaz;
ANEW'in değişmez kurallarının metni değiştirilmez — politika, insanın önceden verdiği onay olarak
kayda geçer (clarify kararı, 2026-12-06).

## Requirements
1. **Kalıcı politika kaydı.** Politika proje sahibinin önceden verdiği onay olarak tek bir
   karar kaydında (ADR) ve projenin süreç belgesinde yazılıdır; `AGENTS.md` ona tek satırla işaret
   eder. Değişmez kurallar bloğunun metni değişmez.
2. **Şiddet** — bulgunun şiddetini yalnız reviewer belirler; ajan şiddeti düşüremez, yalnız
   yükseltebilir (G2).
3. **Medium ve üstü bulgular (Critical, High, Medium)** — her alanda (hassas alanlar dahil) ajan, reviewer'ın önerisini ya
   da kendi en uygun önerisini seçer, bulguyu "real" olarak triyaj kaydına yazar ve insan onayı
   beklemeden düzeltme turunu başlatır.
4. **Low ve Info bulgular** — en fazla 2 otomatik düzeltme turu denenir; Low düzeltmeleri
   aynı turdaki High/Medium düzeltmelerine eklenir ve bir Low bulgunun hakkı, düzeltilmeye
   çalışıldığı 2 turdur (G3). 2. turdan sonra hâlâ duran her bulgu backlog'a
   `Deferred by: auto (ADR-0002), <YYYY-MM-DD>, 2 turda çözülmedi` olarak, reviewer'ın önerisi
   aynen taşınarak yazılır (G6) ve akış durmadan devam eder.
5. **Gürültü** — ajan bir bulguyu gürültü sayarsa reddi gerekçesiyle triyaj kaydına yazar;
   gerekçesiz red yoktur.
6. **Tur sınırı** — toplam 3 düzeltme turundan sonra hâlâ açık bir Medium ve üstü (Critical
   dahil) bulgu varsa 4. tur başlamaz, akış durur ve insana sorulur (ANEW R-06; sınır bulgudan
   bağımsız, toplam tur sayısıdır). Bu, otomatik akıştaki tek triyaj beklemesidir.
7. **Görünürlük** — her otomatik triyaj kararı (bulgu, şiddet, karar, gerekçe, tur) planın triyaj
   bölümünde yazılıdır; ship kapısında otomatik kararların özeti ve o özelliğin backlog'a düşen
   kayıtları gösterilir.
8. **Verify bulguları** — verify'da kanıtsız kalan bir kriter için eksik kanıtı tamamlayan
   düzeltme otomatik yapılır; bir kriteri kapsamdan çıkarmak otomatik yapılmaz, ship kapısında
   insana sorulur (ANEW-0012).
9. **Kalan kapılar** — spec onayı, plan onayı ve ship kapısı aynen kalır. Otomatik triyaj,
   "temiz" bir review'da triyaj kapısının onayını da kapsar: akış doğrudan verify'a geçer.
   Yeniden review kuralı aynen kalır: Medium veya üstü bulgu içeren bir düzeltme turu yeniden
   review'a gider; yalnız Low/Info içeren tur verify'a geçer (G4).
10. **Geri alınabilirlik** — politika süreç belgesindeki tek bir ayarla açılır/kapanır
   (`Triage policy: auto | human`); `human` olduğunda ANEW'in varsayılan insan triyajı geri gelir (G1).

## User experience
none — no user interface

## Constraints & out of scope
- ANEW çekirdek dosyaları (`workflows/`, `prompts/`, `scripts/`, `docs/decisions/anew/`)
  değiştirilmez; özelleştirme projeye ait dosyalarda ve Claude Code adaptör komutlarında yaşar
  (clarify kararı 7: `/upgrade` birleştirme yükü).
- **Kanıt yöntemi (G5, G7):** bu spec yalnız belge ve komut dosyası değiştirir; `check.conf`'ta
  henüz adım yoktur, `check` yeşili boş geçer. AC-2…AC-8 repo dışında bir provayla kanıtlanır:
  geçici dizinde sahte bir spec ve hazır bulgu raporlarıyla (High, Low, 3 tur çözülmeyen Medium,
  gürültü, kanıtsız kriter) akış çalıştırılır; sonuç ship kapısında tekrar üretilemeyen kanıt
  olarak gösterilir (`docs/testing.md`, Evidence policy 3). İlk gerçek kullanım spec 0002'nin review'ıdır.
- `AGENTS.md` ≤ 40 satır kalır; değişmez kurallar bloğu kelimesi kelimesine korunur.
- Kapsam dışı: paralel çalışma (spec 0002), mockup (spec 0003), strict mod davranışı (proje lite).
- Split: proposed 0001 otomatik triyaj · 0002 paralel worktree · 0003 mockup; accepted —
  proje sahibi, 2026-12-06.

## Acceptance criteria
- [x] AC-1 — Politika bir ADR'de proje sahibinin kalıcı onayı olarak yazılıdır; süreç belgesi
  ve `AGENTS.md` ona işaret eder; `AGENTS.md` ≤ 40 satır ve değişmez kurallar bloğu
  `main`'dekiyle birebir aynıdır.
- [x] AC-2 — Bir review Medium ve üstü (Critical dahil) bulgu döndürdüğünde akış insan onayı istemeden düzeltme
  turuna geçer ve triyaj kaydında karar + gerekçe yazılıdır (hassas alanda da).
- [x] AC-3 — Low/Info bulgu 2 turdan sonra duruyorsa backlog'a otomatik ertelenmiş kayıt olarak
  (kaynak spec, tur, öneri, "auto" ertelemesi) yazılır ve akış durmaz.
- [x] AC-4 — Toplam 3 fix turundan sonra hâlâ açık bir Medium ve üstü (Critical dahil) bulgu
  varsa 4. tur başlamaz; akış durur ve insana tek bir karar sorusu gelir.
- [x] AC-5 — Gürültü sayılan her bulgunun triyaj kaydında yazılı bir gerekçesi vardır.
- [x] AC-6 — Verify'da kanıtsız kriter için eksik kanıt otomatik tamamlanır; kapsamdan çıkarma
  önerisi yalnız ship kapısında insana sunulur.
- [x] AC-7 — Ship kapısı otomatik triyaj kararlarının özetini ve bu özelliğin backlog kayıtlarını
  gösterir.
- [x] AC-8 — `Triage policy: human` yapıldığında triyaj yeniden insana sorulur.
- [x] AC-9 — `dash scripts/doctor` 0 fail verir; ANEW çekirdek dosyalarında değişiklik yoktur
  (`git diff main -- workflows prompts scripts docs/decisions/anew` boş).
- [x] AC-10 — Reviewer'ın verdiği şiddet triyaj kaydında aynen yer alır; ajanın düşürdüğü bir
  şiddet yoktur (yükseltme gerekçesiyle yazılıdır).

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 3 (A-1, A-3, A-4) |
| Fix rounds | 4 (fix-4: insan açtı, R-06 continue, A-5) |
| Review findings: real / noise / deferred | 21 / 1 / 5 (5 ertelenen fix-4'te kapatıldı) |
| Regressions introduced | 0 |
| Bugs escaped to production | — (üretim yok) |
