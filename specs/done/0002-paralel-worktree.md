# Spec 0002 — Paralel koşular (worktree)

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: done

## Intent
Proje sahibi, birbirinden bağımsız işlerin sırayla beklemesini istemiyor. Ajan iş ihtiyaçlarını
planlarken bağımsız parçaları belirler ve bunları ayrı git worktree'lerinde paralel yürütür; hem
bir planın içindeki bağımsız adımlar hem de birbirinden bağımsız spec'ler aynı anda ilerleyebilir.
Başarı: bağımsız işlerin toplam süresi kısalır, paralel işler birbirinin dosyasını ezmez ve her
birleştirmeden sonra tam doğrulama yeşildir. Yapılmayan: kapılar paylaşılmaz — her spec'in kendi
spec, plan ve ship onayı vardır; üretici yine kendi işini doğrulamaz.

## Requirements
1. Plan, birbirinin dosyalarına dokunmayan adımları ayrı "paralel grup"lara ayırır ve her grubun
   dokunacağı dosya kümesini yazar; farklı grupların dosya kümeleri ayrık olmalıdır (kümeleri
   kesişen adımlar aynı grupta durur).
2. Her paralel grup ayrı bir worktree'de ayrı bir builder tarafından yürütülür; sonuçlar özellik
   dalına plan sırasıyla birleştirilir; her birleştirmeden sonra hızlı doğrulama, tümü bitince tam
   doğrulama çalışır. Worktree'ler repo klasörünün **dışında**, kardeş bir klasörde açılır
   (`../company-scorecard-wt/<spec>-<grup>`) — repo içinde ikinci kopya olmaz (G1).
3. Birleştirme çakışması olursa akış o grup için durur ve plan sapması rampası (R-07) uygulanır —
   ayrık dosya kümelerine rağmen çakışma planın yanlış olduğunu gösterir; diğer gruplar etkilenmez (G5).
4. Birbirinden bağımsız spec'ler aynı anda yürüyebilir; her biri kendi dalında ve worktree'sinde.
   Aynı anda gelen insan kapıları sıraya girer: her mesajda tek karar, spec numarası sırasıyla (G2).
5. Aynı anda en fazla 3 iş çalışır; sayılan, aynı anda çalışan builder, reviewer ve QA alt
   ajanlarının toplamıdır (G3). Fazlası sıraya alınır.
6. Review grup başına değil, tüm gruplar birleştikten sonra özellik dalının tamamı üzerinde bir
   kez yapılır; otomatik triyaj (ADR-0002) bu review'a uygulanır (G6).
7. Planda 2 veya daha fazla paralel grup varsa paralel yürütme varsayılandır; gruplama plan
   onayıyla birlikte onaylanır. Tek gruplu plan sırayla yürür (G7).
8. İş bitince worktree'ler kaldırılır (`git worktree list` yalnız ana çalışma ağacını gösterir).

## User experience
none — no user interface

## Constraints & out of scope
- ANEW çekirdek dosyaları değiştirilmez (spec 0001 ile aynı ilke).
- Kapsam dışı: CI'da paralellik (remote yok), 3'ten fazla eşzamanlı iş.
- **Paralel `check` çalıştırmalarının birbirini etkilememesi ve residue testi** bu spec'te
  kanıtlanamaz (`check.conf`'ta adım yok); walking skeleton spec'ine kriter olarak taşınır (G4).
- Kanıt yöntemi (G8): repo dışında geçici bir klonda sahte iki gruplu ve çakışan planlarla prova;
  ship kapısında tekrar üretilemeyen kanıt olarak gösterilir. ANEW çekirdeği değişmez.

## Acceptance criteria
- [x] AC-1 — Plan şablonu ekinde paralel grup ve dosya kümesi alanı vardır; iki farklı grubun
  dosya kümesi kesişen plan onaya sunulmaz.
- [x] AC-2 — İki bağımsız gruplu bir planda gruplar ayrı worktree'lerde aynı anda yürür ve
  özellik dalına sırayla birleşir; tam doğrulama yeşildir.
- [x] AC-3 — Birleştirme çakışmasında yalnız o grup durur; insana tek karar sorusu gelir.
- [x] AC-4 — 4. bir iş başlatılmak istendiğinde sıraya alınır; aynı anda 3'ten fazla çalışmaz.
- [x] AC-5 — Paralel iki spec'in aynı anda gelen kapı soruları tek tek, numara sırasıyla sorulur.
- [x] AC-6 — İş bitince worktree listesinde yalnız ana çalışma ağacı kalır; repo klasörü içinde
  worktree veya kopya yoktur.
- [x] AC-7 — Gruplar birleştikten sonra review bir kez, özellik dalının tamamı üzerinde yapılır.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (A-1) |
| Fix rounds | 5 (fix-4 R-06 continue A-2, fix-5 ship kararı A-3 — ikisi de insan açtı) |
| Review findings: real / noise / deferred | 12 / 0 / 5 (B-12 ship öncesi kapatıldı; açık: B-9, B-10, B-11, B-13) |
| Regressions introduced | 0 |
| Bugs escaped to production | — (üretim yok) |
