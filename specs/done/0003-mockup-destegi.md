# Spec 0003 — Mockup desteği (Claude Artifacts)

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Self-critique: done

## Intent
Proje sahibi, arayüzü olan her işin onaylanmış bir görsel hedefe bağlanmasını ve arayüz
kalitesinin o hedefe göre ölçülmesini istiyor. Arayüzlü her spec, Claude Artifacts ile üretilmiş
bir mockup ile eşleşir; mockup spec onayıyla birlikte onaylanır ve teslimde gerçek ekranlar bu
mockup'a göre değerlendirilir. Tüm mockup'lar, domain brief'teki örnek ekranlardan çıkarılan
ortak bir tasarım dilini kullanır. Yapılmayan: piksel düzeyinde karşılaştırma; üretimde
kullanılacak bir bileşen kütüphanesi.

## Requirements
1. Brief'teki örnek ekranlardan (Karne, Teklif Hattı, İş ve Gelir Planı) ortak bir tasarım dili
   çıkarılır: renkler, yan menü, kahraman kart, tablo, durum rozetleri, tutar biçimi. Bir tasarım
   sistemi artifact'ı olarak üretilir ve bu spec'in ship kapısında onaylanır (G3).
2. "User experience" bölümü "none" olmayan her spec arayüzlüdür (G4). Analyst, ANALYZE'da spec
   başına **tek** bir mockup artifact'ı üretir; her ekran ve durum (boş, yükleniyor, hata, başarı,
   yetki yok) bir sekmedir (G5). Bağlantı spec'e yazılır. Mockup'larda uydurma Türkçe veri
   kullanılır; gerçek bir şirketin adı veya markası kullanılmaz (G10).
3. Mockup'ın HTML kaynağı repoda `docs/design/mockups/<NNNN>/` altında saklanır; sabit sürüm o
   commit'tir. Bu, ANEW şablonunun "tasarımın repoda kopyası olmaz" notundan bilinçli bir
   sapmadır: mockup kanıt değil tasarım girdisidir (ADR ile kayıt, G1). Onaydan sonra mockup
   değişirse bu bir spec değişikliğidir (R-08).
4. Mockup onayı spec onay kapısının içindedir; ayrı kapı yoktur. Mockup'sız arayüzlü spec
   onaylanamaz.
5. Teslimde her ekran ve durumun gerçek görüntüsü headless bir tarayıcıyla, repo ve `check`
   dışında alınır: masaüstü 1440×900, karne ekranı ayrıca mobil 390×844 (G6). Görüntü, süreç
   belgesindeki sabit yapısal kontrol listesiyle mockup'a karşı karşılaştırılır — bölgeler ve
   sıraları, etiketler (alan sözlüğü), durumlar, rozet renkleri, tutar biçimi (₺, tr-TR), mobil
   okunabilirlik (G7); sapmalar bulgu olur ve otomatik triyaja girer (spec 0001).
6. Ship kapısında mockup ve gerçek ekran yan yana, özel (private) bir artifact galeri
   sayfasında gösterilir; galeri repoya girmez (G8).
7. Ekran görüntüleri repoya girmez; oturumun geçici dizininde üretilir. Ship sonrası silme
   denenir; izin reddedilirse dizin ship özetinde listelenir (G2).

## User experience
none — no user interface (süreç değişikliği; tasarım dilinin kendisi bir artifact olarak üretilir
ve onaylanır — bkz. AC-1)

## Constraints & out of scope
- ANEW çekirdek dosyaları değiştirilmez (spec 0001 ile aynı ilke).
- Kapsam dışı: piksel farkı (visual regression) aracı, Figma entegrasyonu, üretim bileşen kütüphanesi.
- Bağımlılık: yapısal karşılaştırma ve otomatik triyaj için spec 0001.
- Ortam: headless tarayıcı (Playwright, `pnpm dlx`, repo dışında) ilk kullanımda tarayıcı indirir
  — R-13 olarak plan kapısında karara bağlanır (G6).
- Kanıt yöntemi (G9): uygulama henüz yok; AC-4/AC-5 geçici bir klonda, mockup'a karşı kasıtlı
  sapmalar içeren sahte bir "gerçek ekran" HTML'i ile prova edilir.

## Acceptance criteria
- [x] AC-1 — Brief'teki üç örnek ekranın görsel diline uyan bir tasarım sistemi artifact'ı
  vardır ve proje sahibi onaylamıştır.
- [x] AC-2 — Arayüzlü bir spec, her ekran ve durum için mockup bağlantısı olmadan onaylanamaz.
- [x] AC-3 — Spec'te mockup bağlantısı vardır; HTML kaynağı `docs/design/mockups/<NNNN>/` altında
  commit'lidir ve sapma bir ADR'de kayıtlıdır.
- [x] AC-4 — Teslimde her ekran ve durum için gerçek görüntü ile mockup karşılaştırması yapılır;
  sapmalar yapısal kontrol listesine göre bulgu olarak yazılır.
- [x] AC-5 — Ship kapısı mockup ↔ gerçek ekran galerisini gösterir.
- [x] AC-6 — Ekran görüntüleri repoda yoktur; ship sonrası geçici dizin silinmiştir ya da silme
  reddedildiyse ship özetinde listelenmiştir.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 3 |
| Review findings: real / noise / deferred | 22 / 2 / 0 |
| Regressions introduced | 0 |
| Bugs escaped to production | — (üretim yok) |
