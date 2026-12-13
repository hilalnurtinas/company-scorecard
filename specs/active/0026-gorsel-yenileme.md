# Spec 0026 — Görsel yenileme: derinlik, hiyerarşi, ikonlu menü (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0026-plan.md`
- Self-critique: done
- Source: değişiklik isteği "frontende de el at, çok düz" (hilalnurtinas, 2026-12-13; canlı sunum öncesi)
- Design: Mockup: yayımlanmadı (insan kararı, kayıtlı tercih) · kaynak: docs/design/mockups/0026/index.html (bu
  taslağın commit'i) — sekmeler: #giris, #karne-dolu, #teklifler-dolu, #gelir-plani-dolu, #giderler-dolu,
  #hedefler-dolu, #teklif-panel
- Supersedes: tasarım sistemi README "Kartlar: … gölge yok" ilkesi (docs/design/design-system/project/README.md;
  shipped spec dosyası değil)

## Intent
Uygulama canlı sunumda gösterilecek; ekranlar doğru ama görsel olarak düz (gölge yok, düz yan menü, yazıyla dolu
tablolar). Tasarım sistemine iki kademeli gölge, daha büyük köşe yarıçapı, degrade vurgular ve menü ikonları
eklenir; tüm ekranlar aynı bileşen sınıflarını kullandığı için tek yerde değişir. Davranış, metin ve yerleşim
değişmez.

## Changed behavior
- [x] CB-1 — Kartlar, kutular, tablo kapları, paneller ve diyaloglar `shadow-sm/md/lg` gölgesi ve `radius-lg`
  (12px) köşeyle görünür; KPI kartı ve tablo satırı üzerine gelindiğinde vurgulanır; birincil düğme degrade ve
  gölgelidir. Yeni tokenlar (`brand-strong`, `nav-2`, `radius-lg`, `shadow-*`) `tokens.json`'dadır ve açık/koyu
  temada üretilir.
- [x] CB-2 — Yan menü degrade zeminlidir; markanın önünde bir işaret (logo karesi), her menü öğesinin önünde
  dekoratif bir ikon (aria-hidden) vardır; etkin öğe yuvarlatılmış vurgudur. 560px altındaki şeritte ikon ve
  işaret gizlenir.
- [x] CB-3 — Karne: kahraman kart degrade zemin ve parlayan degrade ilerleme çubuğu; diğer KPI kartlarının üstünde
  3px vurgu çizgisi (gecikme ve negatif net kartında `danger`); grafik çubukları yuvarlatılmış, gerçekleşme
  degrade, arka planda yatay kılavuz çizgileri.
- [x] CB-4 — Tablolar: başlık satırı hafif zeminli, satır üzerine gelince vurgu; durum rozetleri hap biçiminde ve
  önünde renk noktası (renk eşlemesi aynı); ilk sütundaki kimlik (TKF-…, İŞ-…) 900px ve üstünde tek satırda.
- [x] CB-5 — Giriş ekranı marka degradeli zemin, gölgeli kart ve marka işaretiyle görünür.
- [x] CB-6 — İçerik ve giriş kartı yumuşak belirir; `prefers-reduced-motion` ve uygulamanın hareket anahtarı
  (`VITE_REDUCED_MOTION=1`) altında animasyon ve geçiş yoktur.

## Preserved behavior
- [x] PB-1 — Her ekranın bölgeleri ve sırası, başlık ve etiket metinleri, rozet durum ↔ renk eşlemesi
  (`components/Badge/README.md`) ve tutar biçimi aynıdır (`docs/process.md` yapısal kontrol listesi 1–6).
- [x] PB-2 — Erişilebilirlik: menü bağlantılarının erişilebilir adları aynıdır ("Karne", "Teklif Hattı", …);
  odak halkası `brand`; metin kontrastı her iki temada en az 4.5:1 (yeni zeminler dahil: `nav-2`, degrade
  kahraman kart).
- [x] PB-3 — Mobil 390×844: dört kahraman sayı yatay kaydırmasız okunur; menü üst şerit olarak kayar.
- [x] PB-4 — Mevcut web testleri değişmeden yeşil; `check:styles` üretilmiş stillerin tasarım sistemiyle eş
  olduğunu doğrular.

## Out of scope
- Metin, yerleşim, yeni ekran ya da yeni bileşen davranışı; koyu tema anahtarı (tema yalnız sistem tercihiyle).
- B-32 (önerilen giderler tablosunun 390px taşması) ve B-28 (aktarım panelinde klavye sırası).
- Grafik kütüphanesi ya da ikon paketi eklemek (ikonlar satır içi SVG yolları).
- Önceki mockup'ları güncellemek (ship edilmiş spec'lerin mockup'ları değişmez; yeni görünüm 0026'da yaşar).

## Constraints
- Mockup yayımlanmadı: kullanıcının kayıtlı tercihi (spec mockup'ları ve ship galerisi yerel dosya) —
  `docs/process.md` "Artifacts'a özel yayımlanır" adımından bilinçli sapma (0023, 0024 ile aynı).
- Mockup, yeni stillerle gerçek ekranların uydurma demo verisiyle render edilmiş statik kopyasıdır (betik yok);
  tasarım sistemi stilleri satır içidir.

## Definition of Done
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
