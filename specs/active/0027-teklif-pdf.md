# Spec 0027 — Teklif PDF'i

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0027-plan.md`
- Self-critique: done
- Source: kullanıcı talebi "teklif pdf olarak da oluşmalı" (hilalnurtinas, 2026-12-13); `docs/domain.md` v1 kapsam
  dışı listesindeki "teklif PDF'i" maddesi bu spec'le v1'e alındı (hilalnurtinas, 2026-12-13); hassas alan 1, 2,
  4, 6
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0027/index.html (bu taslağın commit'i)

## Intent
Satış Sorumlusu sistemde hazırladığı teklifi müşteriye göndermek için bugün ayrıca bir Word ya da Excel belgesi
hazırlıyor. Bu yüzden teklif sistem dışında ikinci bir hayat sürüyor ve "tekliflerin ≥%80'i sistemde" ölçütü
zorlaşıyor. Bu spec ile teklifin herhangi bir sürümü (R0, R1, …) tek tıkla, kurum adını taşıyan, tek sayfalık,
düzgün biçimlenmiş bir PDF olarak indirilir. Başarı: müşteriye giden belge sistemden üretilir ve hangi sürüm
olduğu belgede yazar.

Bilinçli olarak yapılmayanlar: e-postayla gönderim, e-imza, kalem/satır bazlı fiyat tablosu, KDV hesabı, kurum
logosu ve adresi, şablon düzenleyici, İngilizce belge, toplu indirme.

## Requirements
1. **Giriş noktası:** Teklif panelinde "PDF indir" eylemi teklifin **geçerli sürümünün** belgesini indirir.
   Sürümler listesinden açılan bir sürümün görünümünde aynı eylem **o sürümün** belgesini indirir.
2. **Hangi teklifler:** Durumu ne olursa olsun (TASLAK, GÖNDERİLDİ, REVİZYONDA, KAZANILDI, KAYBEDİLDİ,
   VAZGEÇİLDİ) kayıtlı her teklifin her sürümü için belge üretilebilir. Henüz kaydedilmemiş yeni teklif formunda
   eylem yoktur. Panelde kaydedilmemiş değişiklik varken eylem pasiftir ve "Önce değişiklikleri kaydedin."
   ipucunu gösterir (durum eylemleriyle aynı kural); belge her zaman kayıtlı değerlerle üretilir.
3. **Taslak işareti:** Seçilen sürüm henüz gönderilmemişse (TASLAK teklifin R0'ı ya da REVİZYONDA teklifin açık
   revizyonu) belgenin her sayfasında çapraz "TASLAK" filigranı bulunur ve dosya adı `-TASLAK` ile biter.
   Gönderilmiş sürümün belgesinde filigran yoktur.
4. **Belgenin içeriği** (bu sırayla): kurum adı; "TEKLİF" başlığı; teklif numarası ve sürüm
   (`TKF-2026-014 · R1`); teklif tarihi; geçerlilik tarihi (yoksa satır hiç yazılmaz); müşteri unvanı; konu;
   tutar; not (yoksa bölüm hiç yazılmaz); altta "Oluşturulma: GG.AA.YYYY" (kurum saat dilimiyle bugün). Değerler
   seçilen sürümün kayıtlı değerleridir, sonradan değişen bir sürümün değil (BR-3); kurum adı ve müşteri unvanı
   belgenin üretildiği andaki adlardır (belge saklanmaz, her indirmede yeniden üretilir).
5. **Tutar:** kurumun para birimiyle, tr-TR, sembollü ve kuruşlu tam tutar (`₺1.250.000,50`) ve hemen yanında
   "KDV hariç" ibaresi. KDV hesaplanmaz, toplam ya da ara toplam gösterilmez (BR-15).
6. **Yazılmayanlar:** müşterinin iletişim bilgileri (e-posta, telefon, adres), sorumlu kullanıcının adı ve
   e-postası, teklifin durumu (taslak filigranı dışında), kayıp nedeni, iş numarası, olay geçmişi.
7. **Biçim:** A4 dikey, Türkçe; Türkçe harfler (ç ğ ı İ ö ş ü) doğru görünür ve belgeden metin olarak
   aynen kopyalanabilir (kopyalanan metne görünmez karakter girmez). Uzun metin sayfadan yana taşmadan satır
   kaydırılır. Notta art arda gelen boş satırlar teke indirilir. Not belgede en çok 40 satır kaplıyorsa
   (kaydırılan satırlar dahil, görünen satır) ve başlıkta kurum adı en çok 4, konu ve müşteri unvanı birlikte
   en çok 12 görünen satır kaplıyorsa bütün içerik tek sayfaya sığar (en büyük tutar dahil); sığmayan içerik
   ikinci sayfaya taşar,
   alt bilgi ("Sayfa n / m") ve taslak filigranı her sayfada bulunur.
8. **Dosya adı:** `<teklif no>-<sürüm>.pdf` (ör. `TKF-2026-014-R1.pdf`; taslakta `TKF-2026-014-R1-TASLAK.pdf`).
   Dosya adında müşteri ya da konu yer almaz.
9. **Yetki:** teklifi görebilen her rol (Sahip, Satış, Finans, Görüntüleyici) belgeyi indirebilir; indirme hiçbir
   şeyi değiştirmez. Oturumsuz istek reddedilir.
10. **Kiracı izolasyonu:** yalnız oturumdaki kurumun teklifleri için belge üretilir; başka kurumun teklifi ya da
    sürümü "bulunamadı" sayılır ve varlığı sızdırılmaz. Olmayan sürüm de "bulunamadı"dır.
11. **Kayıt ve loglar:** belge üretimi olay kaydına (EventLog) yazılmaz. Müşteri unvanı, konu, not ve tutar
    loglara ve hata iletilerine yazılmaz.
12. **Hız:** bir belge < 3 sn'de iner (domain performans hedefi ölçeğinde).

## User experience
- Flow: Teklif Hattı → Teklifler → teklif satırı → teklif paneli → "PDF indir" → düğme "PDF hazırlanıyor…" olur ve
  pasifleşir → tarayıcı dosyayı indirir, düğme eski haline döner. Eski sürüm: panel → Sürümler → sürüm (ör. R0) →
  sürüm görünümü → "Bu sürümü PDF indir" → aynı akış.
- States:
  - **Hazır** (gönderilmiş sürüm): "PDF indir" etkin.
  - **Taslak sürüm:** "PDF indir" etkin; yanında "Taslak filigranlı iner." notu.
  - **Hazırlanıyor:** düğme pasif, metni "PDF hazırlanıyor…", ekran okuyucuya duyurulur; ikinci tıklama ikinci
    indirme başlatmaz.
  - **Hata:** panelde "PDF oluşturulamadı. Tekrar deneyin." iletisi ve "Tekrar dene"; teknik ayrıntı gösterilmez.
  - **Eski sürüm:** sürüm görünümünde "Bu sürümü PDF indir".
  - **Görüntüleyici:** durum eylemleri yok, "PDF indir" var.
  - **Kaydedilmemiş değişiklik:** "PDF indir" pasif, yanında "Önce değişiklikleri kaydedin.".
  - **Yeni teklif formu:** "PDF indir" yok.
  - **Belge:** gönderilmiş sürümün belgesi ve taslak filigranlı belge (mockup'ta A4 önizleme sekmeleri).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0027/index.html
- Accessibility: "PDF indir" klavyeyle (Tab, Enter/Boşluk) erişilir, erişilebilir adı "Teklif PDF'ini indir
  (TKF-… R…)"; hazırlanıyor ve hata durumları `aria-live` ile duyurulur; odak indirme sonrası düğmede kalır.
- Mockup notu: "kaydedilmemiş değişiklik" sekmesi paneli salt okunur görünümle çizer; gerçek ekranda TASLAK
  teklifin düzenleme formu durur (spec 0006), yapısal karşılaştırma yalnız düğme satırına uygulanır.
- Mobile: düğme panel genişliğinde; masaüstü dışı ayrı düzen yok (giriş ekranları masaüstü, domain v1 kapsamı).

## Constraints & out of scope
- Hassas alan 1 (kiracı izolasyonu: her yeni uç nokta için "başka kurumun verisine erişilemez" testi), 2 (para:
  tutar yeniden hesaplanmaz, kayıtlı `decimal` değer biçimlenir), 4 (roller: yetki sunucuda), 6 (KVKK: belge
  sistem dışına çıkar, iletişim bilgisi yazılmaz; loglar Req 11).
- Belge sunucuda üretilir; kullanılacak PDF kütüphanesinin lisansı ticari SaaS kullanımına uygun olmalı ve
  plan aşamasında bir ADR ile seçilir (yeni üçüncü taraf bağımlılık).
- `docs/domain.md` v1 kapsam satırı bu spec'le güncellendi (teklif PDF'i v1 kapsamında, spec 0027).
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı; `docs/process.md` adım 2'den bilinçli sapma).
- Dışarıda: e-postayla gönderim; e-imza; kalem/satır tablosu; KDV hesabı ve KDV dahil gösterim (backlog B-3);
  kurum logosu, adresi, vergi bilgisi (kurum ayarları ayrı spec); şablon düzenleyici; İngilizce/çok dilli belge;
  birden çok teklifi tek seferde indirme; belgenin sistemde saklanması/arşivlenmesi; indirme kaydı.

## Öz-eleştiri kararları (hilalnurtinas, spec onayıyla, 2026-12-13)
- **Revizyondaki taslak sürüm de filigranlı** (Req 3): müşteriye yanlışlıkla gönderilmemiş revizyon gitmesin;
  ölçüt teklifin durumu değil sürümün gönderilmiş olup olmamasıdır.
- **Kaydedilmemiş değişiklikte pasif** (Req 2): kullanıcı ekranda gördüğünün inmesini bekler; kayıtlı değerle
  inen belge sessiz bir uyumsuzluk olurdu. Panelin mevcut kuralı (durum eylemleri) yeniden kullanılır.
- **Sorumlu kullanıcı belgede yok** (Req 6): KVKK; müşteri iletişim kişisi bilgisi kurum ayarları spec'iyle
  birlikte değerlendirilir.
- **Kapalı tekliflerde filigran yok** (Req 2, 3): KAZANILDI/KAYBEDİLDİ/VAZGEÇİLDİ teklifin belgesi arşiv
  amaçlı iner; durum belgede yazmaz, yanlış gönderim riski düşük ve kullanıcının kararıdır.
- **Belge saklanmaz** (Req 4): her indirme kayıtlı sürümden yeniden üretilir; sürüm değerleri değişmez (BR-3),
  yalnız kurum adı/müşteri unvanı güncel haliyle gelir.
- **Kütüphane seçimi ADR'ye** (Constraints): lisans ve Türkçe yazı tipi gömme plan aşamasında karara bağlanır.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).

## Spec değişiklikleri
- R-08, review round 1 M-1 ve M-2 (hilalnurtinas, 2026-12-13): Req 7 ve AC-5 — tek sayfa garantisi en çok
  40 satırlık notla sınırlandı (satır sonlarıyla dolu not hiçbir okunur puntoda sığmaz), boş satırlar teke
  iner, daha uzun not taşar; kopyalanan metne görünmez karakter girmez. Netleştirme (hilalnurtinas,
  2026-12-13): 40, belgede görünen satırdır (kaydırma dahil); metin satırı sayılırsa tek uzun satır ~17
  satıra kayabildiği için garanti verilemez.
- R-08, review round 3 M-1 ve L-1 (hilalnurtinas, 2026-12-13): tek sayfa garantisi başlık için de görünen
  satırla sınırlandı — kurum adı ≤ 4, konu ve unvan birlikte ≤ 12 görünen satır. Karakter sayısıyla verilen
  garanti, uzun kelimeli ya da geniş simgeli girdide üç kez açık verdi; görünen satır harf ve simgeden
  bağımsızdır.

## Acceptance criteria
- [ ] AC-1 — Geçerli sürüm: GÖNDERİLDİ, R1'i gönderilmiş bir teklifte "PDF indir" `TKF-…-R1.pdf` dosyasını
  indirir; belgede Req 4'teki alanlar sırasıyla, R1'in değerleriyle yer alır, filigran yoktur.
- [ ] AC-2 — Eski sürüm: aynı teklifte Sürümler → R0 → "Bu sürümü PDF indir" `…-R0.pdf` indirir ve R0'ın
  tutarını, tarihlerini, konusunu ve notunu taşır (R1'inkileri değil).
- [ ] AC-3 — Taslak: TASLAK teklifin R0'ı ve REVİZYONDA teklifin açık revizyonu filigranlı ve `-TASLAK` adlı
  iner; panel "Taslak filigranlı iner." notunu gösterir. Gönderilmiş sürümde filigran ve not yoktur.
- [ ] AC-4 — Tüm durumlar: KAZANILDI, KAYBEDİLDİ ve VAZGEÇİLDİ tekliflerin belgesi iner; belgede durum, kayıp
  nedeni ya da iş numarası yazmaz. Yeni teklif formunda eylem yoktur.
- [ ] AC-5 — Alan sınırları: geçerlilik tarihi ve notu olmayan sürümde o satır/bölüm yoktur; kurum adı 4, konu
  ve unvan birlikte 12 görünen satır (sürekli harf, aralıklı uzun kelime ve geniş simge girdileriyle) ve belgede
  40 görünen satırı aşmayan not ve `999.999.999.999,99` tutarlı sürümün belgesi tek A4
  sayfadır ve metin taşmaz; art arda boş satırlar teke iner; sayfaya sığmayan not ikinci sayfaya taşar ve
  taslakta her sayfa filigranlıdır; 26 karakterlik IBAN ve 40 karakterlik e-posta belgeden aynen okunur.
- [ ] AC-6 — Tutar ve Türkçe: `1250000.50` tutarı `₺1.250.000,50` ve "KDV hariç" olarak yazar; "Çağrı Işıklı İnşaat
  Ürün Şti." unvanı ve konudaki Türkçe harfler belgeden metin olarak kopyalandığında aynen gelir.
- [ ] AC-7 — Gizlilik: belgede müşterinin e-postası/telefonu ve sorumlunun adı/e-postası yoktur; belge üretimi
  olay kaydına satır eklemez; üretim sırasında yazılan loglarda unvan, konu, not ve tutar geçmez.
- [ ] AC-8 — Yetki ve izolasyon: dört rol de belgeyi indirir ve indirme teklifte hiçbir şeyi değiştirmez;
  oturumsuz istek reddedilir; başka kurumun teklifi ya da olmayan bir sürüm için yanıt "bulunamadı"dır ve içerik
  dönmez.
- [ ] AC-9 — Arayüz durumları: indirme sürerken düğme pasif ve "PDF hazırlanıyor…" (ikinci tıklama ikinci istek
  açmaz); üretim başarısız olursa "PDF oluşturulamadı. Tekrar deneyin." ve "Tekrar dene" görünür, teknik ayrıntı
  görünmez; kaydedilmemiş değişiklik varken düğme pasif ve "Önce değişiklikleri kaydedin." görünür, kayıttan
  sonra etkinleşir; Görüntüleyici panelde "PDF indir"i görür; düğme klavyeyle çalışır ve durumlar duyurulur.
- [ ] AC-10 — Hız: tek belge < 3 sn'de iner.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 3 (R-08: Req 7/AC-5 tek sayfa sınırı; görünen satır netleştirmesi; başlık görünen satır sınırı) |
| Fix rounds | 5 (4. ve 5. tur R-06 ile insan kararı: A-4, A-5) |
| Review findings: real / noise / deferred | 13 / 3 / 5 (review 1–6 + VERIFY 1–2; ertelenen B-33, B-34 sonradan kapandı; açık: B-35, B-36, B-37) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (henüz canlıda değil) |
