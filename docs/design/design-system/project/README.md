# Şirket Karnesi

KOBİ yönetim karnesinin görsel dili: teklif → iş → gelir planı → tahsilat → hedef zincirini tek
bakışta okutan, sakin ve sayı odaklı bir arayüz. Kaynak: domain brief v1.0 (Aralık 2026), sayfa
3–4'teki üç ekran (Karne, Teklif Hattı, İş ve Gelir Planı). Tüm mockup'lar bu sistemi kullanır
(`docs/process.md`, "Mockup ve arayüz kalitesi").

## İçerik ilkeleri
- **Sayı önce gelir.** Bir ekranın ilk okunan şeyi tutardır; açıklama altında, `ink-muted` ile.
- **Alan sözlüğü:** arayüzde yalnız `docs/domain.md` terimleri — "Tahsilat", "Teklif Hattı",
  "Gelir Planı", "Gerçekleşme". "Ödeme", "Fırsat", "Satış hunisi" kullanılmaz.
- **Tutar biçimi:** kurumun para birimi (v1: `₺`) önde, tr-TR, bin ayracı nokta, kuruşsuz
  varsayılan; tabloda ve formda tam tutar (`₺395.000`); yalnız kahraman kartlarda kısaltma: tr-TR
  compact sayı, en çok 1 ondalık, sembol önde (`₺4,5 Mn`, `₺3,3 Mn`, `₺612 B`). Tüm tutarlar KDV hariçtir ve sayfa başlığının altında bir kez
  söylenir ("Tüm tutarlar KDV hariç").
- **Durumlar büyük harf ve Türkçe;** durum ↔ renk eşlemesinin tek kaynağı `components/Badge/README.md`
  tablosudur (teklif, iş ve gelir planı satırı durumlarının hepsi).
- **Kimlikler** (`TKF-2026-041 · R2`, `İŞ-055`) başlığın altında `meta` stiliyle.
- Boş ve hata metinleri ne olduğunu ve ne yapılacağını söyler; teknik ayrıntı yok.

## Görsel temeller
- **Yerleşim:** solda sabit koyu yan menü (`nav`, 220px; 560px altında içeriğin üstünde yatay
  şerit — `Sidebar`), üstte sayfa başlığı ve kullanıcı
  (ad + rol + avatar), içerik `surface` zemin üzerinde `space-6` kenar boşluğuyla.
- **Kartlar:** `surface-raised`, 1px `line` kenar, `radius-lg` (12px), dinlenmede `shadow-sm`; üzerine gelinen
  kart `shadow-md`, diyalog ve giriş kartı `shadow-lg` (spec 0026; önceki "gölge yok" ilkesinin yerine). KPI
  kartlarının üstünde 3px `brand` çizgi (gecikme ve negatif net kartında `danger`). Karnenin ilk kahraman kartı:
  `nav` → `nav-2` degrade zemin, `on-nav` metin, altında `brand-strong` → `brand` degrade ilerleme çubuğu.
- **Yan menü:** `nav` → `nav-2` dikey degrade; markanın önünde `brand` işaret karesi; her öğenin önünde 18px
  çizgi ikon (aria-hidden; ad metindir); etkin öğe `radius-md` yuvarlak `brand` zemin.
- **Kahraman sayılar:** dört kart yan yana (masaüstü), mobilde 2×2; `eyebrow` etiket + `hero-number`
  + tek satır `meta` açıklama.
- **Tablolar:** başlık satırı `eyebrow` stilinde ve `ink-muted`; satırlar `line` ile ayrılır;
  tutar sütunları sağa değil, brief'teki gibi sola hizalı ve `tabular-nums`; seçili satır
  `brand-soft`.
- **Grafik:** hedef çubukları `target`, gerçekleşme `brand`; açıklama altta.
- **Renk anlamı:** başarı `success`, gecikme/kayıp `danger`, revizyon `warning`, süreçte `info`,
  pasif `neutral-soft` — durum bazında eşleme `Badge` tablosunda. Vurgu rengi (`brand`) durum anlatmaz.
- **Düğmeler:** `.sk-btn` (ikincil) ve `.sk-btn-primary`; pasif (`disabled`) düğme %55 görünürlükte, gölgesiz ve
  ok imleçli — birincil dahil (spec 0028). Meşgul bir eylem `aria-disabled` taşır ve kendi görünümünü kullanır.
- **Tipografi:** Inter (Google Fonts), tek aile; sayılar `tabular-nums`.

## Durumlar
Spec'in "User experience" bölümünde listelenen her durum mockup'ta ayrı bir sekmedir (kural:
`docs/process.md`, "Mockup ve arayüz kalitesi"). Olası durumlar: başarı (veri dolu), boş,
yükleniyor (iskelet satırlar), hata (yeniden dene), yetki yok (görüntüleyici için açıklama).
`States` bileşeni bunların ortak görünümünü verir.

## Erişilebilirlik
Metin her iki temada zeminine karşı en az 4.5:1. Durum rozetleri yalnız renge dayanmaz; her
zaman metin taşır. Odak halkası `brand`.
