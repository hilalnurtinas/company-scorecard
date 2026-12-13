# ADR 0009 — Teklif PDF'i için PDFsharp-MigraDoc ve gömülü Inter

- Status: Accepted (hilalnurtinas, plan 0027 onayıyla, 2026-12-13)
- Date: 2026-12-13

## Context
Spec 0027 teklifin her sürümünü sunucuda tek sayfalık A4 PDF olarak üretir. Belge müşteriye gider: Türkçe harfler
doğru görünmeli ve metin olarak kopyalanabilmeli (AC-6), en uzun konu/not tek sayfaya sığmalı (AC-5), gönderilmemiş
sürüm çapraz "TASLAK" filigranı taşımalı. Ürün ticari bir SaaS'tır; bağımlılığın lisansı gelirden bağımsız olarak
ücretsiz ve yeniden dağıtıma uygun olmalı. Sunucu Linux konteynerinde koşar; sistem yazı tipine güvenilemez.

## Decision
PDF, Infrastructure'da **PDFsharp-MigraDoc 6.x (MIT)** ile üretilir; Application yalnız `IQuoteDocumentRenderer`
arayüzünü ve düz değerli `QuoteDocument` girdisini tanır. Yazı tipi **Inter 4.1 (SIL OFL 1.1)** Regular ve Bold
TTF dosyaları Infrastructure'a lisans dosyasıyla birlikte gömülü kaynak olarak konur ve bir `IFontResolver` ile
verilir (sistem yazı tipi kullanılmaz). Mimari test Application'da `PdfSharp` ve `MigraDoc`'u yasaklar.

## Consequences
- Kazanç: lisans maliyeti ve gelir eşiği yok; yazı tipi alt kümelenip gömülür ve ToUnicode eşlemesiyle metin
  kopyalanabilir; belge her ortamda aynı çizilir; arayüzle aynı yazı ailesi.
- Bedel: MigraDoc'un yerleşim modeli sınırlıdır (karmaşık tablo/sayfa düzeni için emek ister); ~830 KB yazı tipi
  derlemeye gömülür; PDFsharp'ın küresel `GlobalFontSettings.FontResolver`'ı süreç başına bir kez atanır.
- Testler belgeyi **PdfPig** (Apache-2.0; yalnız test projeleri) ile okuyup sayfa sayısını ve metni doğrular.

## Alternatives considered
- **QuestPDF:** akıcı API, iyi yerleşim; topluluk lisansı yıllık gelir eşiğine bağlı, üstünde ücretli — ticari SaaS'ta
  ileride lisans yükü.
- **iText 7/8:** güçlü; AGPL ya da ticari lisans — SaaS kaynak açma yükümlülüğü.
- **HTML → PDF (Chromium/Playwright):** tasarım sistemini aynen kullanırdı; sunucuya tarayıcı taşır, bellek ve
  işletim yükü, soğuk başlangıç süresi (AC-10, < 3 sn) riski.

## Revisit triggers
- Belgeye çok sayfalı tablo (teklif kalemleri), logo/adres düzeni ya da şablon düzenleyici gelirse.
- PDFsharp'ın lisansı değişir ya da güvenlik açığı `dependency-audit`'te kapanmazsa.
