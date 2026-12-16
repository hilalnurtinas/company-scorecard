# Spec 0034 — Süresiz aylık tekrarlı işi sonlandırma

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0034-plan.md`
- Self-critique: done

## Intent
Spec 0033 süresiz aylık sözleşmeyi getirdi ama bitirmenin doğru bir yolunu bırakmadı: tek seçenek İPTAL;
o da tahsil edilmemiş geçmiş ayları İPTAL gösterir ve gerçekleşmiş bir sözleşmeyi "iptal" diye kaydeder.
Şirket sahibi ve finans sorumlusu, müşteri sözleşmeyi bitirdiğinde süresiz işi bir **son ay** seçerek
sonlandırmak istiyor: son aydan sonraki tahsil edilmemiş aylar plandan çıkar, sözleşme tutarı aynı işlemde
düşer (BR-6) ve plan artık uzamaz. İş, bitişli bir iş gibi sürer; kalan aylar tahsil edilince 0031'deki gibi
TAMAMLANDI yapılabilir.

Başarı ölçütleri: satır toplamı her an sözleşme tutarına eşittir; tahsil edilmiş hiçbir satır kaybolmaz;
sonlandırma olay kaydında görünür; gerçekleşme değişmez.

Bilinçli olarak yapılmayanlar: sonlandırmayı geri almak, aylık bedel değişikliği (zam), bitişli işi
uzatmak, sonlandırma gerekçesi.

## Requirements
1. **Kim, hangi işte.** AKTİF ve henüz sonlandırılmamış süresiz aylık tekrarlı işte Sahip ve Finans, İş
   bölümünde "Sonlandır" düğmesini görür. Satış ve Görüntüleyici görmez; sunucu bu rollerin isteğini
   reddeder. Süresiz olmayan, sonlandırılmış ya da kapalı (TAMAMLANDI, İPTAL) işte düğme yoktur ve istek
   reddedilir ("Bu iş sonlandırılamaz.").
2. **Son ay.** Bir takvim ayıdır; varsayılanı kurumun saat dilimine göre bu ay. En erken: işin başlangıç
   dönemi ile tahsilat geçmişi olan son satırın döneminin büyüğü — tahsil edilmiş (TAHSİL EDİLDİ) ya da
   tahsilatı geri alınmış (0013; salt ekleme geri alma kaydı olan) satır plandan hiç çıkmaz. En geç: bu ay + 11 (planın
   ufku). Daha erken: "Son ay tahsil edilmiş son aydan (Kasım 2026) önce olamaz." (tahsilat yoksa
   "Son ay başlangıç döneminden (Ekim 2026) önce olamaz."); daha geç: "Son ay en fazla Kasım 2027
   olabilir." — alanın yanında. Geçmiş ay seçilebilir.
3. **Önizleme.** Diyalog, sunucudan gelen önizlemeyi son ay değiştikçe gösterir: "Mart 2027'den sonraki 8
   satır (₺360.000,00) plandan çıkar; yeni sözleşme tutarı ₺270.000,00 (6 satır).", "Plan artık uzamaz;
   kalan satırlar tahsil edilince iş tamamlanabilir.", "Tahsil edilmiş 2 satır (₺90.000,00) değişmez.",
   "Bu işlem geri alınamaz." Hata varken önizleme yerine "Hatayı düzeltince önizleme görünür." Önyüz
   tutar hesaplamaz.
4. **Sonlandırma.** Onaylanınca tek işlemde: son aydan sonraki dönemlerin satırları (hepsi tahsil
   edilmemiştir — BEKLİYOR ya da GECİKTİ) plandan **silinir**; sözleşme tutarı silinen tutar kadar düşer
   (satır toplamı = sözleşme tutarı, BR-6); iş sonlandırılmış olarak işaretlenir (son ay, işlem günü,
   işlemi yapan); olay kaydına yazılır. Biri yazılamazsa hiçbiri yazılmaz. Son ay işin son satırının
   dönemiyse hiçbir satır silinmez, sözleşme değişmez; iş yine sonlandırılır.
5. **Sonrası.** Sonlandırılmış iş AKTİF kalır ve planı artık uzamaz (0033 kayan ufku uygulanmaz). Kalan
   satırların hepsi TAHSİL EDİLDİ olunca 0031'deki gibi TAMAMLANDI yapılabilir — 0033'ün "süresiz iş
   tamamlanamaz" kuralı sonlandırılmış işe uygulanmaz. İPTAL 0031'deki gibi mümkündür. Sonlandırma geri
   alınamaz ve ikinci kez yapılamaz. Tahsilat, tahsilatı geri alma ve GECİKTİ kalan satırlarda değişmez.
6. **Toplamlar.** Silinen satırlar planlı gelirden, projeksiyondan, bekleyen ve geciken tahsilat
   toplamlarından düşer. Gerçekleşme (tahsilat) değişmez; sonlandırma karnede "geçmiş ay değişti" işareti
   üretmez.
7. **Olay kaydı.** "Sonlandırıldı" olayı yazılır: iş numarası, son ay, silinen satır sayısı ve tutarı,
   işlemi yapan, zaman. Teklifin Geçmiş bölümü "Sonlandırıldı · son ay Mart 2027" gösterir. Olay kaydı salt
   eklemedir.
8. **Görünüm.** Sonlandırılmış işte "Dağıtım": "Aylık tekrarlı · süresiz, sonlandırıldı (son ay Mart 2027)
   × ₺45.000,00"; sözleşme tutarı etiketi "Sözleşme tutarı" olur ("planlanan" açıklaması kalkar); "Sonlandırma"
   satırı "14.12.2026 · Derya Akın" gösterir (tüm roller görür); "Sonlandır" düğmesi kalkar, "İşi tamamla" (0031 kuralıyla) ve
   "İşi iptal et" görünür.
9. **Eşzamanlılık.** Kullanıcı diyaloğu açtıktan sonra iş değiştiyse (plan uzaması, başka bir geçiş) sonlandırma
   uygulanmaz: "Bu iş siz işlem yaparken değişti. İş sonlandırılmadı." ve "İşi yeniden
   aç". Sonlandırma ile eşzamanlı plan uzatması bir dönemi silinmiş hâlde bırakmaz ve satır toplamını
   bozmaz. Diyalog açıkken yapılan bir tahsilat ya da tahsilatı geri alma işin sürümünü
   değiştirmez (0031'deki iptal gibi); sonlandırma son ay kuralını güncel veriyle yeniden denetler — tahsilat
   geçmişi olan satır hiçbir durumda silinmez, gerekirse Req 2'nin en erken ay hatası döner (R-08, BUILD'de;
   hilalnurtinas'ın 2026-12-16 gece toplu onayıyla, sabah gözden geçirilecek).
10. **Kiracı ve oturum.** Başka kurumun işi "bulunamadı" ile reddedilir, hiçbir şey yazılmaz (varlığı
    sızdırılmaz); oturumsuz istek reddedilir.

## User experience
- Flow: Teklif paneli → İş bölümü (süresiz AKTİF iş) → "Sonlandır" → **Süresiz işi sonlandır** diyaloğu:
  özet, son ay (varsayılan bu ay), sunucu önizlemesi → "Sonlandır" → İş bölümünde sonlandırılmış görünüm,
  Geçmiş'te "Sonlandırıldı · son ay …". "Vazgeç" ya da Esc hiçbir şey yazmaz.
- States:
  - İş bölümü · süresiz AKTİF (Sahip/Finans: "Sonlandır", "İşi iptal et"; "İşi tamamla" yok — 0033).
  - İş bölümü · süresiz, salt okunur rol (Satış, Görüntüleyici: düğme yok).
  - Diyalog · onay (önizleme), son ay hatası (önizleme yerine ipucu), kaydediliyor ("Sonlandırılıyor…",
    düğmeler kapalı), hata ("İş sonlandırılamadı. Bağlantınızı kontrol edip tekrar deneyin."; girdi
    korunur), çakışma ("Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.").
  - İş bölümü · sonlandırılmış (başarı).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0034/index.html @f07b95a
  (sekmeler: `#is-suresiz-aktif`, `#is-suresiz-salt-okunur-rol`, `#sonlandir-onay`,
  `#sonlandir-dogrulama-hatasi`, `#sonlandir-kaydediliyor`, `#sonlandir-hata`, `#sonlandir-cakisma`,
  `#is-suresiz-sonlandirilmis`).
- Accessibility: diyalog 0031'deki gibi odak tuzaklı (`role="dialog"`, `aria-modal`, Esc kapatır, odak
  "Sonlandır" düğmesine döner, açılışta başlıkta); son ay alanı etiketli, hata `aria-invalid` +
  `aria-describedby`; önizleme `aria-live="polite"`; hata uyarısı `role="alert"`; kontrast ≥ 4.5:1.

## Constraints & out of scope
- Sensitive area: Para hesapları, Hesaplanan değerler, Yetki ve roller, Kiracı izolasyonu, Salt ekleme
  kayıtları (`docs/domain.md`, hassas alan 1, 2, 3, 4, 7).
- Para: `decimal`/`numeric(18,2)`; silme ve sözleşme düşüşü tam tutarlarla, yuvarlama yok.
- Bu spec `docs/domain.md`'yi günceller: BR-5 (süresiz işin sonlandırılması; sonlandırılmış iş tamamlanabilir),
  BR-14 (sonlandırılmış iş uzamaz), "Dağıtım şablonu" ve EventLog ("Sonlandırıldı" olayı).
- Supersedes: 0033 Req 6'nın "süresiz iş tamamlanamaz" kuralı yalnız sonlandırılmamış süresiz iş için
  geçerli kalır (sonlandırılmış iş 0031 kuralıyla tamamlanır).
- Kapsam dışı: sonlandırmayı geri alma, gerekçe, bedel değişikliği (zam), bitişli işi uzatma, sonlandırılmış
  işin son ayını değiştirme, tahsil edilmiş satırların plandan çıkması.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel dosyadır
  (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı, 0034 netleştirme 6).

## Acceptance criteria
- [ ] AC-1 — Yetki ve uygunluk: Sahip ve Finans süresiz AKTİF sonlandırılmamış işte "Sonlandır"ı görür;
  Satış ve Görüntüleyici görmez ve sunucu 403 döner; süresiz olmayan, sonlandırılmış, TAMAMLANDI ve İPTAL
  işte düğme yoktur ve istek "Bu iş sonlandırılamaz." ile reddedilir, hiçbir şey yazılmaz.
- [ ] AC-2 — Son ay sınırları: tahsil edilmiş son ay (Kasım 2026) ve bu ay + 11 (Kasım 2027) kabul; bir ay
  öncesi ve bir ay sonrası reddedilir (mesajlar Req 2); tahsilatsız işte sınır başlangıç dönemidir;
  varsayılan bu aydır; geçmiş ay kabul edilir ve sonrasındaki GECİKTİ satırlar da silinir; tahsilatı
  geri alınmış satırın dönemi de en erken sınırdır (o satır ve geri alma kaydı değişmez).
- [ ] AC-3 — Önizleme: Mart 2027 için "8 satır (₺360.000,00)", "₺270.000,00 (6 satır)", "Tahsil edilmiş 2
  satır (₺90.000,00)" sunucudan gelir ve son ay değişince güncellenir; hata varken önizleme yerine ipucu;
  önizleme hiçbir şey yazmaz.
- [ ] AC-4 — Sonlandırma: Ekim 2026 başlangıçlı, 14 satırlı (₺630.000,00) işte son ay Mart 2027 → 6 satır,
  sözleşme ₺270.000,00, Σ satır = sözleşme; tahsil edilmiş satırlar ve kalan satırlar değişmez; son ay =
  son satırın dönemi → satır silinmez, sözleşme değişmez, iş sonlandırılmış olur.
- [ ] AC-5 — Sonrası: sonlandırılmış işin planı sonraki aylarda uzamaz; kalan satırlar tahsil edilince İş
  TAMAMLANDI yapılabilir (tahsil bekleyen varken 0031 kuralıyla reddedilir); İPTAL mümkündür; ikinci
  sonlandırma reddedilir.
- [ ] AC-6 — Hep-ya-hiç ve eşzamanlılık: satır silme, sözleşme düşüşü, işaret ve olaydan biri yazılamazsa
  hiçbiri yazılmaz; açılan sürümden sonra değişmiş iş 409 ile reddedilir ve "İşi yeniden aç" sunulur;
  sonlandırma ile eşzamanlı uzatma her durumda Σ satır = sözleşme bırakır ve son aydan sonra satır kalmaz.
- [ ] AC-7 — Olay kaydı: "Sonlandırıldı" olayı iş no, son ay, silinen satır sayısı ve tutarıyla yazılır;
  Geçmiş "Sonlandırıldı · son ay Mart 2027" gösterir; olay kaydı güncellenemez ve silinemez.
- [ ] AC-8 — Toplamlar: silinen satırlar karnenin projeksiyonundan, gelir planının bekleyen ve geciken
  toplamlarından düşer; gerçekleşme değişmez ve "geçmiş ay değişti" işareti üretilmez.
- [ ] AC-9 — Görünüm: sonlandırılmış iş "Aylık tekrarlı · süresiz, sonlandırıldı (son ay Mart 2027) ×
  ₺45.000,00", "Sözleşme tutarı" ve "Sonlandırma · 14.12.2026 · Derya Akın" gösterir; diyalog durumları
  (onay, son ay hatası, kaydediliyor, hata, çakışma) mockup 0034 ile aynı anlamdadır; klavyeyle baştan sona
  tamamlanır, odak tuzağı ve Esc çalışır.
- [ ] AC-10 — Kiracı ve oturum: başka kurumun işinde sonlandırma ve önizleme "bulunamadı" ile reddedilir,
  hiçbir şey yazılmaz; oturumsuz istek reddedilir.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 2 (taslak + öz-eleştiri kararları; BUILD'de R-08: Req 9 eşzamanlılık netleşmesi — gece toplu onay) |
| Fix rounds | 3 (review 1 → fix-1, review 2 → fix-2 yalnız belge, VERIFY 1 → fix-3; review 3 ve VERIFY 2 temiz) |
| Review findings: real / noise / deferred | 9 / 7 / 1 (real: review 1 M-1, L-1…L-3, I-2, I-4, review 2 I-1, VERIFY 1 Low-1, Info-3; noise: review 1 I-1, I-3, I-5, VERIFY 1 Info-1, Info-2 …; deferred: B-41) |
| Regressions introduced | 0 (BUILD'de G1 bulduğu satır ayrıntısı 500'ü birleştirmeden önce düzeltildi — A-1) |
| Bugs escaped to production | — (ship anında bilinmiyor) |
