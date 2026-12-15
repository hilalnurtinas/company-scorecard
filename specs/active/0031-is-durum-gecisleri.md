# Spec 0031 — İş durum geçişleri

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0031-plan.md`
- Self-critique: done
- Source: kullanıcı talebi "iş durum geçişleri" (hilalnurtinas, 2026-12-14); BR-5'in spec 0011, 0012 ve 0013'te
  kapsam dışı bırakılan kısmı; netleştirme kararları — hilalnurtinas, 2026-12-14 (7 önerinin tümü kabul, tek spec);
  öz-eleştiri kararları (G1–G5) — hilalnurtinas, 2026-12-14; hassas alan 1, 3, 4, 7

## Intent
Finans sorumlusu ve şirket sahibi, bir işin bittiğini ya da sözleşmenin düştüğünü sistemde işaretlemek istiyor.
Bugün her iş sonsuza kadar AKTİF kalıyor; iptal edilen bir işin tahsil edilmeyecek taksitleri planlı gelirde,
projeksiyonda ve geciken tahsilatta "hayalet alacak" olarak duruyor ve karne olmayan parayı gösteriyor. Bu spec ile
iş, teklif panelindeki İş bölümünden **TAMAMLANDI** (tüm satırları tahsil edilmişse) ya da gerekçeyle **İPTAL**
olur; geçiş olay kaydına yazılır ve iptal edilen işin tahsil edilmemiş satırları toplamlardan düşer. Başarı: karne
ve gelir planı yalnız gerçekten beklenen parayı gösterir; işin neden ve kim tarafından kapatıldığı İş bölümünden
okunur. Bilinçli olarak yapılmayanlar: geçişi geri alma (yeniden açma), işin kendiliğinden tamamlanması, gelir
planının düzenlenmesi, teklifsiz (doğrudan sözleşme) iş, kısmi iptal.

## Requirements
1. **Durumlar** (BR-5): iş AKTİF açılır; AKTİF → TAMAMLANDI ve AKTİF → İPTAL tek geçerli geçişlerdir. TAMAMLANDI ve
   İPTAL son durumlardır: kapalı bir işte ikinci bir geçiş reddedilir ve hiçbir şey yazılmaz.
2. **Kim, nerede:** Sahip ve Finans, teklif panelindeki "İş" bölümünde AKTİF bir işin altında **"İşi tamamla"** ve
   **"İşi iptal et"** düğmelerini görür. Satış ve Görüntüleyici düğmeleri görmez; sunucu bu rollerin geçiş isteğini
   reddeder. Kapalı işte düğme yoktur.
3. **Tamamlama koşulu:** iş yalnız tüm gelir planı satırları TAHSİL EDİLDİ ise tamamlanır. BEKLİYOR ya da GECİKTİ
   satırı olan işte "İşi tamamla" pasif görünür ve altında "Tüm satırlar tahsil edilince tamamlanabilir · N satır
   tahsil bekliyor" yazar; sunucu böyle bir işte tamamlama isteğini "Tahsil bekleyen satır varken iş tamamlanamaz." ile reddeder ve hiçbir
   şey yazmaz. İş, tüm satırları tahsil edilince kendiliğinden tamamlanmaz.
4. **Tamamlama diyaloğu** (tek adım): iş no, müşteri, sözleşme tutarı, satır sayısı; "Tüm satırlar tahsil edildi:
   ₺360.000,00."; "İş TAMAMLANDI olur; satırlarında tahsilat ve tahsilat geri alma yapılamaz."; "Bu işlem geri
   alınamaz. Yanlış girilmiş bir tahsilat varsa önce onu düzeltin." Kullanıcı **"İşi tamamla"** ya da **"Vazgeç"**
   seçer.
5. **İptal diyaloğu** (tek adım): iş no, müşteri, sözleşme tutarı, satır sayısı; "Tahsil edilmemiş N satır (₺…)
   planlı gelirden, projeksiyondan ve geciken tahsilattan düşer; satırlar silinmez, İPTAL görünür."; tahsil edilmiş
   satır varsa "Tahsil edilmiş N satır (₺…) gerçekleşmede kalır."; "İş İPTAL olur; satırlarında tahsilat ve tahsilat
   geri alma yapılamaz."; "Bu işlem geri alınamaz." **Gerekçe** zorunludur: boşlukları kırpılmış en çok 500 karakter;
   yalnız boşluktan oluşan gerekçe boş sayılır. Kullanıcı **"İşi iptal et"** ya da **"Vazgeç"** seçer.
6. **İptalin satırlara etkisi:** satırlar silinmez; tutarları, dönemleri ve saklanan durumları değişmez; işin satır
   toplamı sözleşme tutarına eşit kalır (BR-6, değişmez 2). İptal edilen işin tahsil edilmemiş satırları **İPTAL**
   (nötr rozet) görünür; GECİKTİ hesaplanmaz. Tahsil edilmiş satırları TAHSİL EDİLDİ kalır.
7. **Hesaplanan değerler** (değişmez 4, saklanmaz): iptal edilen işin tahsil edilmemiş satırları şunlara girmez —
   gelir planı ekranının "Geciken tahsilat" ve "Bekleyen" kartları, karnenin geciken tahsilat kartı, karnenin ileri 3
   ay projeksiyonundaki planlı gelir (BR-17). Gerçekleşme değişmez: tahsil edilmiş satırlar tahsilat tarihinin ayında
   kalır (nakit esası, BR-9). Hedefler, teklif hattı ve kazanma oranı değişmez; teklif KAZANILDI kalır.
   İptal gerçekleşmeyi değiştirmediği için karnede "geçmiş ay değişti" işareti üretmez.
8. **Gelir planı süzgeçleri:** iptal edilen işin tahsil edilmemiş satırları "Açık" ve "GECİKTİ" süzgeçlerinde
   görünmez, "Tümü"nde İPTAL rozetiyle görünür; tahsil edilmiş satırları "TAHSİL EDİLDİ" ve "Tümü"nde görünür.
9. **Kapalı işte tahsilat:** TAMAMLANDI ya da İPTAL işin satırlarında "Tahsil edildi" ve "Tahsilatı geri al"
   düğmeleri görünmez; satır panelinde "İş durumu" satırı işin rozetini gösterir ve "İş iptal edildi; bu satır tahsil
   edilmez ve toplamlara girmez." ya da "İş tamamlandı; bu satırın tahsilatı geri alınamaz." yazar. Sunucu kapalı işin
   satırında tahsilat ve tahsilat geri alma isteğini "Bu iş kapalı; tahsilat yapılamaz." / "Bu iş kapalı; tahsilat
   geri alınamaz." ile reddeder ve hiçbir şey yazmaz.
10. **Kapalı işin görünümü:** İş bölümünde rozet TAMAMLANDI (yeşil) ya da İPTAL (nötr) olur (Badge README); altında
    "Tamamlanma: <tarih> · <kişi>" ya da "İptal: <tarih> · <kişi>" ve "Gerekçe: <metin>" görünür. Kapanış tarihi işlemin
    yapıldığı gündür (kurum takvimi), kullanıcı seçmez.
    Görünüm tüm rollere açıktır; gerekçe de tüm rollere görünür.
11. **Olay kaydı** (salt ekleme): her geçişte **"İş tamamlandı"** ya da **"İş iptal edildi"** olayı yazılır: işlemi
    yapan, işlem zamanı ve ek bilgi (iş no, eski → yeni durum; iptalde düşen satır sayısı ve tutarı). **Gerekçe olay
    kaydına girmez** (spec 0007 Req 7, 0013 deseni); iş kaydında bir kez saklanır, sonradan değiştirilemez. Gerekçe
    uygulama loglarına ve hata yanıtlarına yazılmaz. Olay, teklif panelinin ve işin satırlarının "Geçmiş"inde
    "İş tamamlandı · İŞ-007" / "İş iptal edildi · İŞ-006" olarak görünür.
12. **Hep-ya-hiç:** geçiş, kapanış bilgileri ve olay kaydı tek işlemde yazılır; biri yazılamazsa hiçbiri yazılmaz.
    Diyalog "Vazgeç", Esc ya da kapatmayla kapanırsa hiçbir şey yazılmaz.
13. **Eşzamanlılık:** aynı işte eşzamanlı iki işlemden (iki geçiş; geçiş ile o işin bir satırındaki tahsilat ya da
    tahsilat geri alma) yalnız biri uygulanır. Geçiş kaybederse "Bu iş siz işlem yaparken değişti. İş tamamlanmadı."
    / "… İş iptal edilmedi." ve "İşi yeniden aç" gösterilir, hiçbir şey yazılmaz; tahsilat ya da geri alma kaybederse
    kendi çakışma iletisini alır (spec 0012, 0013). Tamamlama ve geri alma yarışında, satırı tahsil bekleyen bir iş
    asla TAMAMLANDI olmaz.
14. **İzolasyon:** kullanıcı yalnız kendi kurumunun işinde geçiş yapabilir; başka kurumun iş kimliği verilirse iş yok
    sayılır (varlığı sızdırılmaz). Oturumsuz ya da süresi dolmuş oturumla istek yapılamaz.

## User experience
- Flow: Teklif Hattı → KAZANILDI teklif → yan panel → İş bölümü → "İşi tamamla" ya da "İşi iptal et" → diyalog (Req 4
  ya da Req 5 metinleri; iptalde gerekçe) → onay → diyalog kapanır, panelde "İş tamamlandı." ya da "İş iptal edildi."
  durum mesajı; İş bölümü yeni rozet, kapanış bilgisi ve satır rozetleriyle yenilenir; Geçmiş'e olay eklenir.
  "Vazgeç", Esc ya da kapatma hiçbir şey yazmaz. İş ve Gelir Planı ekranında iptal işin satırları İPTAL görünür,
  özet kartlar onları saymaz.
- States:
  - İş bölümü: AKTİF, bekleyen satır var (Sahip/Finans; "İşi tamamla" pasif ve açıklamalı, "İşi iptal et" etkin) ·
    AKTİF, tüm satırlar tahsil edildi (iki düğme etkin) · salt okunur rol (Satış, Görüntüleyici; düğme yok) ·
    TAMAMLANDI · İPTAL (gerekçeyle).
  - Tamamlama diyaloğu: onay · tamamlanıyor ("Tamamlanıyor…", düğmeler kapalı) · hata ("İş tamamlanamadı. Bağlantınızı
    kontrol edip tekrar deneyin.") · çakışma (Req 13).
  - İptal diyaloğu: onay · doğrulama hatası (alan yanında: "İptal gerekçesini yazın.", "Gerekçe en fazla 500 karakter
    olabilir.") · iptal ediliyor ("İptal ediliyor…", düğmeler ve gerekçe kapalı) · hata ("İş iptal edilemedi.
    Bağlantınızı kontrol edip tekrar deneyin."; gerekçe korunur) · çakışma (Req 13).
  - Başarı: "İş tamamlandı." / "İş iptal edildi." (`aria-live="polite"`).
  - Gelir planı: "Tümü" süzgecinde iptal işin satırı İPTAL · iptal işin satır paneli (düğmesiz, açıklamalı) ·
    tamamlanmış işin satır paneli ("Tahsilatı geri al" yok, açıklamalı).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0031/index.html (bu taslağın
  commit'i). Sekmeler: `#is-aktif-bekleyen`, `#is-aktif-tamamlanabilir`, `#is-salt-okunur-rol`, `#tamamla-onay`,
  `#tamamla-kaydediliyor`, `#tamamla-hata`, `#tamamla-cakisma`, `#is-tamamlandi`, `#iptal-onay`,
  `#iptal-dogrulama-hatasi`, `#iptal-kaydediliyor`, `#iptal-hata`, `#iptal-cakisma`, `#is-iptal`,
  `#gelir-plani-iptal-satir`, `#gelir-plani-tamamlanmis-satir`.
- Accessibility: diyaloglar odak tuzaklı (`role="dialog"`, `aria-modal`, Esc kapatır, odak açan düğmeye döner;
  başarıda panel başlığına); iptal diyaloğunda açılışta odak gerekçe alanına gider; gerekçe hatası `aria-invalid` ve
  `aria-describedby` ile okunur; pasif "İşi tamamla" açıklamasına `aria-describedby` ile bağlıdır; durum mesajı
  `aria-live="polite"`; rozetler metin taşır; kontrast ≥ 4.5:1; baştan sona klavyeyle tamamlanır. Giriş ekranı
  masaüstüdür (v1).

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu, Salt ekleme kayıtları, Yetki ve roller, Hesaplanan değerler (`docs/domain.md`,
  hassas alan 1, 3, 4, 7).
- Para: geçişte tutar hesabı yoktur; diyalogdaki ve kartlardaki toplamlar mevcut kurallarla (`decimal`, BR-15
  kuruşsuz kart toplamı `AwayFromZero`) hesaplanır.
- İPTAL satır görünümü saklanmaz; işin durumundan hesaplanır (GECİKTİ gibi; değişmez 4). Satırın saklanan durumu
  (BEKLİYOR / TAHSİL EDİLDİ, BR-7) değişmez.
- Olay kaydı salt eklemedir (değişmez 3); gerekçe olay kaydına girmez. Gerekçe iş kaydında bir kez yazılır;
  kapanıştan sonra değiştirme yolu yoktur.
- Bu spec `docs/domain.md`'yi günceller: BR-5'e koşullar (tamamlama yalnız tüm satırlar tahsil edilmişken; iptal
  gerekçeli; son durumlar; kapalı işte tahsilat ve geri alma yok); BR-7'ye "iptal işin tahsil edilmemiş satırı İPTAL
  görünür, GECİKTİ hesaplanmaz"; BR-17'ye iptal işin satırlarının projeksiyon ve geciken tahsilata girmediği; sözlükte
  Olay kaydı satırına "iş tamamlama ve iptal (gerekçe yok)".
- Supersedes: spec 0011 Req 13 ve spec 0012 Req 14'ün "İş bölümü salt okunur" kuralı Sahip ve Finans için (yalnız
  geçiş düğmeleri eklenir; diğer roller için salt okunur kalır).
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel dosyadır
  (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Size: 14 gereksinim, 11 kabul kriteri; iki kullanıcı yeteneği (tamamla, iptal et). Split: proposed 0031a tamamlama,
  0031b iptal; kept as one — hilalnurtinas, 2026-12-14, ortak kurallar (son durum, kapalı işte tahsilat yasağı, olay
  kaydı, eşzamanlılık) tek yerde doğrulanmalı.
- Kapsam dışı: geçişi geri alma / işi yeniden açma; kendiliğinden tamamlama; kısmi iptal ya da satır bazında iptal;
  sözleşme tutarını ya da gelir planını değiştirme; teklifsiz iş; iş listesi ekranı; toplu geçiş; bildirim/e-posta;
  karnede iptal edilen işler için ayrı gösterge; mobil giriş düzeni.

## Öz-eleştiri kararları (hilalnurtinas, 2026-12-14)
- **G1 — Pasif "İşi tamamla":** tamamlanamayan işte düğme gizlenmez, pasif ve açıklamalı görünür (Req 3); kullanıcı
  hem eylemin varlığını hem neden yapamadığını görür; pasif görünüm spec 0028'den.
- **G2 — Teklif rozeti değişmez:** iş iptal edilse de teklif "KAZANILDI → İŞ-NNN" kalır, kazanma oranı değişmez
  (Req 7); teklif gerçekten kazanıldı, işin sonu İş bölümünde görünür.
- **G3 — Geçmiş ay işareti yok:** iptal, gerçekleşmeyi ve hedefi değiştirmediği için karnede "geçmiş ay değişti"
  işareti üretmez (Req 7; BR-12, BR-17).
- **G4 — Süzgeçler:** iptal işin tahsil edilmemiş satırları yalnız "Tümü"nde İPTAL rozetiyle görünür; ayrı "İPTAL"
  süzgeci yoktur (Req 8).
- **G5 — Kapanış tarihi ve Geçmiş:** kapanış tarihi işlem günüdür, seçilmez (Req 10); geçiş olayı teklif panelinin
  ve satır panelinin Geçmiş'inde görünür (Req 11).

## Acceptance criteria
- [ ] AC-1 — Tamamlama: Sahip ve Finans, tüm satırları TAHSİL EDİLDİ olan AKTİF işi diyalogla tamamlar; iş TAMAMLANDI
  (yeşil rozet) olur, "Tamamlanma: tarih · kişi" görünür, "İş tamamlandı" olayı yazılır; satırlar ve toplamlar
  değişmez.
- [ ] AC-2 — Tamamlama engeli: BEKLİYOR ya da GECİKTİ satırı olan işte "İşi tamamla" pasif ve açıklamalıdır; aynı iş
  için doğrudan sunucu isteği "Tahsil bekleyen satır varken iş tamamlanamaz." ile reddedilir, hiçbir şey yazılmaz.
- [ ] AC-3 — İptal: Sahip ve Finans, AKTİF işi gerekçeyle iptal eder; iş İPTAL (nötr) olur, "İptal: tarih · kişi" ve
  gerekçe görünür; tahsil edilmemiş satırlar İPTAL, tahsil edilmiş satırlar TAHSİL EDİLDİ görünür; satırların tutarı,
  dönemi ve işin satır toplamı değişmez; "İş iptal edildi" olayı gerekçesiz yazılır.
- [ ] AC-4 — Hesaplanan değerler: iptalden sonra gelir planı "Geciken tahsilat" ve "Bekleyen" kartları, karnenin
  geciken tahsilat kartı ve ileri 3 ay projeksiyonundaki planlı gelir, iptal işin tahsil edilmemiş satırlarını
  (gecikmiş dahil) saymaz; gerçekleşme (ay, karne hedef kartı) değişmez; süzgeç davranışı Req 8'deki gibidir.
- [ ] AC-5 — Gerekçe doğrulaması: boş, yalnız boşluk ya da 500 karakterden uzun gerekçe alan yanında hatayla
  reddedilir, hiçbir şey yazılmaz; 500 karakterlik gerekçe kabul edilir.
- [ ] AC-6 — Son durumlar ve kapalı iş: TAMAMLANDI ya da İPTAL işte geçiş düğmesi yoktur ve ikinci geçiş isteği
  reddedilir; işin satırlarında "Tahsil edildi" ve "Tahsilatı geri al" düğmeleri görünmez, satır paneli iş durumunu
  ve açıklamayı gösterir; sunucu tahsilat ve geri alma isteklerini Req 9 iletileriyle reddeder, hiçbir şey yazılmaz.
- [ ] AC-7 — Eşzamanlılık: aynı işte eşzamanlı iki geçişten ve geçiş ile satır tahsilatı ya da geri alması
  arasından yalnız biri uygulanır; kaybeden Req 13 iletisini alır, hiçbir şey yazılmaz; tahsil bekleyen satırı olan
  iş hiçbir sırada TAMAMLANDI olmaz.
- [ ] AC-8 — Yetki ve izolasyon: Satış ve Görüntüleyici geçiş düğmelerini görmez, sunucu isteklerini reddeder; başka
  kurumun iş kimliğiyle istek "bulunamadı" döner ve hiçbir şey yazılmaz; oturumsuz istek reddedilir.
- [ ] AC-9 — Diyalog durumları: tamamlanıyor / iptal ediliyor (düğmeler kapalı), hata (iletisi; iptalde gerekçe
  korunur), "Vazgeç"/Esc (hiçbir şey yazılmaz, odak açan düğmeye döner), başarı mesajı (`aria-live`) mockup
  sekmeleriyle aynı anlamdadır.
- [ ] AC-10 — Hep-ya-hiç ve KVKK: geçişin herhangi bir parçası yazılamazsa iş AKTİF kalır ve olay yazılmaz; gerekçe
  olay kaydında, uygulama loglarında ve hata yanıtlarında yer almaz.
- [ ] AC-11 — Erişilebilirlik ve görünüm: tamamlama ve iptal yalnız klavyeyle yapılır; odak kuralları (UX,
  Accessibility) sağlanır; İş bölümü, diyaloglar ve gelir planı ekranları mockup 0031 sekmeleriyle yapısal kontrol
  listesine (`docs/process.md`) uyar.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 2 (taslak + öz-eleştiri kararları; onaydan sonra değişiklik yok) |
| Fix rounds | 2 (review round 1 → fix-1, round 2 → fix-2; round 3 temiz) |
| Review findings: real / noise / deferred | 5 / 3 / 0 (real: review 1 F-1…F-4, review 2 F-1 — hepsi Low/Info; noise: VERIFY 1 F-1…F-3, Info) |
| Regressions introduced | 0 |
| Bugs escaped to production | — (ship anında bilinmiyor) |
