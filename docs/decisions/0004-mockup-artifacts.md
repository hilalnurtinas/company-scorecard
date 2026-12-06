# ADR 0004 — Arayüzlü spec'ler için Claude Artifacts mockup'ları

- Status: Accepted
- Date: 2026-12-06

## Context
Proje sahibi, arayüzü olan her işin onaylanmış bir görsel hedefe bağlanmasını ve arayüz
kalitesinin o hedefe göre ölçülmesini istiyor (spec 0003). Domain brief'te üç ana ekranın
örnek görünümü var (sayfa 3–4). ANEW, spec'in "User experience" bölümünde tasarıma yalnız bağlantı
verilmesini ve tasarımın repoya kopyalanmamasını önerir (`specs/TEMPLATE.md` "Design reference" ve
`specs/TEMPLATE-mini.md` "Design" satırları); UI kriterleri
için ekran görüntüsünü insan ship'te değerlendirir (`docs/testing.md`, Evidence for UI criteria).

## Decision
Arayüzlü her spec, ANALYZE'da Claude Artifacts ile üretilen **tek** bir mockup artifact'ına
bağlanır; mockup, brief'ten çıkarılan ortak tasarım sistemini kullanır ve spec onayıyla birlikte
onaylanır. Mockup'ın HTML kaynağı repoda (`docs/design/mockups/<NNNN>/`) saklanır ve sabit
sürüm o commit'tir — ANEW şablon notundan **bilinçli sapma**: mockup kanıt değil tasarım
girdisidir; ekran görüntüleri (kanıt) yine repoya girmez. Teslimde gerçek ekranlar sabit bir
yapısal kontrol listesiyle mockup'a karşı karşılaştırılır; sapmalar otomatik triyaja (ADR-0002)
girer; ship'te mockup ↔ gerçek galerisi gösterilir. Kurallar `docs/process.md`, "Mockup ve
arayüz kalitesi" bölümündedir.

## Consequences
- Kazanç: her arayüz işi onaylı, sürümlü bir görsel hedefe bağlı; mockup kaybolmaz.
- Kazanç: tutarlı görsel dil (tasarım sistemi) ve tekrarlanabilir bir kalite listesi.
- Maliyet: repoda HTML mockup dosyaları birikir (kod değil, tasarım girdisi).
- Maliyet: karşılaştırma yapısaldır, piksel düzeyinde değildir; ince görsel farkları insan
  ship galerisinde görür.
- Maliyet: ekran görüntüsü için headless tarayıcı (Playwright) gerekir; ilk kullanımda indirme.

## Alternatives considered
- **Yalnız artifact bağlantısı (ANEW önerisi):** artifact sonradan değişebilir veya silinebilir;
  sabit sürüm garantisi zayıf — reddedildi.
- **Piksel karşılaştırması (visual regression):** mockup ile gerçek uygulamanın verisi farklı,
  sürekli yanlış alarm üretir — reddedildi.
- **Figma:** ekibin kullandığı bir araç değil; ek hesap ve entegrasyon — reddedildi.

## Revisit triggers
- Bir tasarımcının ekibe katılması veya Figma benzeri bir araca geçiş.
- Yapısal listenin kaçırdığı görsel hataların ship sonrası bulunması.
- Mockup dosyalarının repoyu belirgin biçimde büyütmesi.
