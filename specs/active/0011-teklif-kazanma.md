# Spec 0011 — Teklif kazanma ve iş açılması

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0011-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu ve şirket sahibi, müşterinin kabul ettiği teklifi sistemde **kazanıldı** olarak
kapatmak istiyor. Aynı adımda bir **iş** (`İŞ-NNN`) açılır ve teklif → iş → gelir planı zinciri
başlar (BR-4). Karnenin gerçek verisi bu zincirden akacak. Kullanıcı kazanma tarihini seçer, kısa
bir sihirbazda dağıtım şablonunu (tek seferlik ya da N eşit aylık taksit) ve başlangıç dönemini
belirler. Sözleşme tutarı teklifin geçerli tutarıdır, değiştirilemez. Gelir planı satırları
otomatik üretilir ve toplamları her zaman sözleşme tutarına eşittir (BR-6).

Başarı ölçütleri:
- Geçiş ile iş açılışı hep-ya-hiç yazılır; sihirbaz yarıda bırakılırsa teklif değişmez.
- KAZANILDI son durumdur.
- Geçiş olay kaydına yazılır.

Bilinçli olarak yapılmayanlar: aylık tekrarlı ve elle dağıtım şablonu, teklifsiz doğrudan
sözleşme, İş ve Gelir Planı ekranı, gelir planının düzenlenmesi, tahsilat, iş durum geçişleri
(BR-5), kazanma oranı ve karne kartları.

## Requirements
1. Sahip veya Satış rolündeki kullanıcı GÖNDERİLDİ ya da REVİZYONDA bir teklifi **kazanıldı**
   olarak kapatır. İzinli geçiş listesine iki çift eklenir: GÖNDERİLDİ → KAZANILDI, REVİZYONDA →
   KAZANILDI. KAZANILDI son durumdur; ondan hiçbir geçiş yoktur. TASLAK → KAZANILDI ve son
   durumlardan (KAYBEDİLDİ, VAZGEÇİLDİ) KAZANILDI'ya geçiş geçersizdir; istek reddedilir, teklif,
   iş ve olay kaydı değişmez.
2. **Kazanma tarihi** seçilir: varsayılan kurumun saat dilimine göre bugün; bugünden ileri ve
   geçerli sürümün (son gönderilmiş sürüm) gönderim tarihinden önce olamaz. Bugün ve gönderim
   tarihi kabul edilir.
3. **Sözleşme tutarı** teklifin geçerli tutarıdır (BR-3: son gönderilmiş sürümün tutarı) ve
   sihirbazda değiştirilemez. REVİZYONDA tekliften kazanılırsa gönderilmemiş taslak sürüm
   "gönderilmedi" olarak donar (0008'deki kapanış davranışı); sihirbaz bunu kazanmadan önce
   uyarıyla gösterir ("R2 gönderilmedi; sözleşme tutarı R1'in tutarıdır."). `docs/domain.md`
   BR-4 bu spec'le "sözleşme tutarı teklifin geçerli (son gönderilmiş) sürümünün tutarıdır"
   olarak netleşir.
4. **Dağıtım şablonu** iki seçenekten biridir:
   - **Tek seferlik:** başlangıç döneminde sözleşme tutarının tamamı tek satır.
   - **N eşit aylık taksit:** N 2–12 arası tam sayı; satırlar başlangıç döneminden başlayarak
     ardışık aylara düşer. İlk N−1 taksit, tutar/N'nin kuruşa `AwayFromZero` yuvarlanmış
     değeridir; son taksit sözleşme tutarından ilk N−1 taksitin toplamı çıkarılarak bulunur
     (BR-6: bölünemeyen kuruş farkı son taksitte). Her taksit en az ₺0,01'dir; bunu sağlamayan
     taksit sayısı reddedilir ("Her taksit en az ₺0,01 olmalı.", taksit sayısı alanının yanında).
   Şablonun varsayılanı tek seferliktir.
5. **Başlangıç dönemi** bir takvim ayıdır (`YYYY-AA`): varsayılan kazanma tarihinin ayı; ondan önceki
   ay seçilemez, en fazla 12 ay ileri seçilebilir. Kazanma tarihi değişirse varsayılan başlangıç
   dönemi ona uyar; kullanıcı elle seçtiyse seçimi korunur ama kurala aykırıysa hata gösterilir.
   Kazanma tarihi geçmiş bir aydaysa başlangıç dönemi de geçmiş ay olabilir; bu satır BR-12
   anlamında geçmiş ay düzeltmesi sayılmaz (gerçekleşme değişmez) ve tahsil edilmemişse GECİKTİ
   hesaplanır (BR-7). Karnedeki "geçmiş ay değişti" işareti karne spec'inindir.
6. Sihirbaz kaydetmeden önce oluşacak planın **önizlemesini** gösterir: her satır için dönem ve
   tutar (kuruşlu), altında satır toplamı ve sözleşme tutarı. Önizleme sihirbazın girdileriyle
   anında güncellenir.
7. Kaydedildiğinde tek işlemde: teklif KAZANILDI olur ve kazanma tarihi saklanır; kurumun iş
   sayacından yeni bir **iş** açılır (`İŞ-NNN`, BR-16; sözleşme tutarı, kazanma tarihi, müşteri,
   kaynak teklif, durum AKTİF, şablon ve parametreleri); gelir planı satırları BEKLİYOR durumunda
   yazılır; olay kaydına geçiş yazılır. Bunlardan biri yazılamazsa hiçbiri yazılmaz. Bir teklif
   için en fazla bir iş açılır.
8. Satır toplamı her zaman sözleşme tutarına eşittir (BR-6, invariant 2); eşitliği bozan bir plan
   yazılmaz.
9. **İş numarası** kurum başına sayaçtır: kurumun ilk işi `İŞ-001`, sonrakiler birer artar; 999'dan
   sonra `İŞ-1000` olarak sürer. Numara kurum içinde benzersizdir; aynı anda iki kazanma iki ayrı
   numara alır, numara atlanmaz ya da tekrar etmez (BR-16).
10. Sihirbaz iptal edilir ya da kapatılırsa hiçbir şey yazılmaz; teklif önceki durumunda kalır.
11. İki kullanıcı aynı teklifte aynı anda kazanma, başka bir geçiş ya da düzenleme yaparsa yalnız
    biri uygulanır; diğerine teklifin değiştiği söylenir (0007 deseni).
12. **Olay kaydı:** "Kazanıldı" geçiş olayı yazılır: eski ve yeni durum, işlemi yapan, işlem
    zamanı ve ek bilgi (kazanma tarihi, iş numarası, şablon, taksit sayısı). Geçmiş bölümü bunu
    "Kazanıldı · İŞ-001" olarak gösterir. İşe ait ayrı olay türleri bu spec'te yoktur.
13. Kazanılmış teklifin panelinde salt okunur bir **İş** bölümü vardır: iş numarası, AKTİF rozeti,
    sözleşme tutarı, kazanma tarihi, şablon ("Tek seferlik" ya da "6 eşit aylık taksit") ve plan
    satırları (dönem · tutar · BEKLİYOR rozeti). Panelde geçiş düğmesi yoktur.
14. Teklifler listesinde kazanılmış teklifin durum rozeti "KAZANILDI → İŞ-001" biçimindedir
    (`Badge/README.md`). Durum süzgecine **KAZANILDI** seçeneği eklenir; KAZANILDI açık değildir
    ve açık hat özet kartlarına girmez; Yaş sütunu kazanılan teklifte "—" gösterir. Başarılı kazanmadan sonra liste ve özet kartlar yenilenir.
15. Finans ve Görüntüleyici kazanma yapamaz: "Kazanıldı" düğmesi gösterilmez, sunucu bu rollerin
    isteğini reddeder. Tüm roller İş bölümünü ve geçmişi görür.
16. Kullanıcı yalnız kendi kurumunun teklifini kazanır ve işini görür; başka kurumun teklif kimliği
    verilse de o teklif yok sayılır (varlığı sızdırılmaz). Oturumsuz ya da süresi dolmuş oturumla
    kazanma yapılamaz.

## User experience
- Flow:
  - Kazan: GÖNDERİLDİ ya da REVİZYONDA teklif paneli → "Kazanıldı" → **Teklifi kazan** sihirbazı
    (diyalog, iki adım):
    1. **Kazanma:** sözleşme tutarı (salt okunur, "Geçerli tutar (R1)"), REVİZYONDA ise taslak
       uyarısı, kazanma tarihi → "Devam".
    2. **Gelir planı:** şablon (Tek seferlik · Eşit aylık taksit), taksit sayısı (eşit taksitte),
       başlangıç dönemi, önizleme tablosu ve toplam → "Kazan ve iş aç" (onay metni: "Kazanma geri
       alınamaz. Yeni bir iş açılır ve gelir planı yazılır."; iş numarası kayıttan önce
       gösterilmez) ya da "Geri" (adım 1'e döner, girdiler korunur).
  - Sonuç: panel KAZANILDI, İş bölümü ve Geçmiş'te "Kazanıldı · İŞ-001"; liste satırında
    "KAZANILDI → İŞ-001".
- States:
  - Teklif paneli: GÖNDERİLDİ (+ "Kazanıldı" düğmesi) · REVİZYONDA (+ "Kazanıldı") · kazanılmış
    (salt okunur + İş bölümü + Geçmiş, düğme yok) · salt okunur rol (düğme yok, İş bölümü görünür).
  - Sihirbaz adım 1: dolu · REVİZYONDA uyarılı · tarih doğrulama hatası (alan yanında: "Kazanma
    tarihi bugünden ileri olamaz.", "Kazanma tarihi gönderim tarihinden (05.12.2026) önce olamaz.").
  - Sihirbaz adım 2: tek seferlik önizleme · eşit taksit önizleme (son taksitte kuruş farkı) ·
    doğrulama hatası ("Taksit sayısı 2 ile 12 arasında olmalı.", "Her taksit en az ₺0,01 olmalı.", "Başlangıç dönemi kazanma ayından
    önce olamaz.", "Başlangıç dönemi en fazla 12 ay ileri olabilir.") · kaydediliyor
    ("Kaydediliyor…", düğmeler kapalı) · hata ("Teklif kazanılamadı. Bağlantınızı kontrol edip
    tekrar deneyin."; girdiler korunur) · çakışma ("Bu teklif siz işlem yaparken değişti…",
    "Teklifi yeniden aç").
  - Teklifler listesi: "KAZANILDI → İŞ-NNN" rozetli satır · KAZANILDI süzgeci · KAZANILDI
    süzgecinde sonuç yok ("Bu durumda teklif yok", "Süzgeci temizle").
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0011/index.html @9298cf4
- Accessibility: sihirbaz odak tuzaklı diyalog (`role="dialog"`, `aria-modal`, Esc kapatır, odak
  "Kazanıldı" düğmesine döner); adım başlığı "Adım 1/2" metniyle okunur ve adım değişince odak
  başlığa gider; şablon radyo grubu (`fieldset`/`legend`); önizleme tablosu başlıklı
  (`caption`, `th scope`); önizleme toplamı `aria-live="polite"`; rozetler metin taşır; kontrast
  ≥ 4.5:1.

## Constraints & out of scope
- Sensitive area: Para hesapları, Salt ekleme kayıtları, Yetki ve roller, Kiracı izolasyonu
  (`docs/domain.md`, hassas alan 1, 2, 3, 4).
- Bu spec `docs/domain.md`'yi günceller: BR-4'te sözleşme tutarı "geçerli (son gönderilmiş)
  sürümün tutarı"; BR-1 izinli geçişlerine GÖNDERİLDİ → KAZANILDI ve REVİZYONDA → KAZANILDI.
- Supersedes: 0009/PB-2'nin yalnız "KAZANILDI" maddesi (GÖNDERİLDİ ve REVİZYONDA'dan KAZANILDI
  artık geçerli) ve 0009/CB-1'in çift sayısı (sekiz → on; AC-3 — plan 0011 R5, hilalnurtinas,
  2026-12-09); 0007 AC-4 ve 0009 PB-2'nin geri kalanı aynen geçerli. 0007'nin durum
  süzgecine KAZANILDI seçeneği eklenir (0007 Req 10).
- Para: `decimal`/`numeric(18,2)`, `AwayFromZero` (`docs/conventions.md`); dağıtım kuralı
  Requirement 4.
- Split: BR-4'ün tamamı iki spec'e bölündü (S1, hilalnurtinas, 2026-12-09). Bu spec: KAZANILDI,
  sihirbaz, tek seferlik ve N eşit aylık taksit. Sonraki spec: İş ve Gelir Planı ekranı, aylık
  tekrarlı (bitişli/süresiz) ve elle şablon, teklifsiz doğrudan sözleşme — süresiz sözleşmede
  sözleşme tutarının anlamı orada karara bağlanır.
- Size: 16 gereksinim; tek kullanıcı yeteneği (teklifi kazanıp iş açmak). Geçiş, iş ve plan
  satırları aynı işlemde doğrulanmalı; daha fazla bölünmez.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Kapsam dışı: aylık tekrarlı ve elle şablon; teklifsiz iş; İş ve Gelir Planı ekranı (menüde
  "yakında" kalır); gelir planı ve işin düzenlenmesi; iş durum geçişleri (BR-5); tahsilat;
  kazanma geri alma; kazanma oranı; karne kartları ve projeksiyon; işe ait olay türleri.

## Acceptance criteria
- [ ] AC-1 — Sahip ve Satış GÖNDERİLDİ teklifi kazanır: teklif KAZANILDI, kazanma tarihi saklanır,
  AKTİF bir iş açılır; sözleşme tutarı geçerli tutara eşittir.
- [ ] AC-2 — REVİZYONDA teklif kazanılır: sözleşme tutarı son gönderilmiş sürümün tutarıdır, taslak
  sürüm "gönderilmedi" olarak kalır ve değişmez; sihirbaz adım 1 uyarıyı gösterir.
- [ ] AC-3 — İzinli geçiş listesi tam olarak on çifttir (0009'un sekizi + iki KAZANILDI çifti);
  TASLAK, KAYBEDİLDİ, VAZGEÇİLDİ ve KAZANILDI'dan KAZANILDI'ya istek reddedilir; KAZANILDI'dan
  hiçbir geçiş yoktur; reddedilen istekte teklif, iş ve olay kaydı değişmez.
- [ ] AC-4 — Kazanma tarihi: bugün ve gönderim tarihi kabul edilir; yarın ve gönderim tarihinden
  bir gün önce reddedilir.
- [ ] AC-5 — Tek seferlik: başlangıç döneminde sözleşme tutarına eşit tek BEKLİYOR satır.
- [ ] AC-6 — Eşit taksit: N=2 ve N=12 kabul, N=1 ve N=13 reddedilir; satırlar ardışık aylardadır;
  ₺1.250.000,50 / 3 → 416.666,83 · 416.666,83 · 416.666,84; ₺200,00 / 3 → 66,67 · 66,67 · 66,66;
  ₺0,05 / 5 → beş kez 0,01 kabul, ₺0,05 / 6 reddedilir ("Her taksit en az ₺0,01 olmalı.");
  her durumda satır toplamı sözleşme tutarına eşittir (sınır ve rastgele tutarlarla).
- [ ] AC-7 — Başlangıç dönemi: kazanma ayı ve 12 ay ilerisi kabul; bir ay öncesi ve 13 ay ilerisi
  reddedilir; yıl geçişi (Kasım'dan 3 taksit → 2026-11, 2026-12, 2027-01) doğru; geçen ay
  tarihli kazanmada başlangıç dönemi geçen ay olabilir.
- [ ] AC-8 — Hep-ya-hiç: iş, satır ya da olay kaydından biri yazılamazsa teklif durumu değişmez
  ve hiçbir iş ya da satır kalmaz; sihirbaz iptalinde hiçbir şey yazılmaz.
- [ ] AC-9 — İş numarası: kurumun ilk işi İŞ-001, sonraki İŞ-002; iki kurumun sayaçları
  bağımsızdır; eşzamanlı iki kazanma farklı ve ardışık numara alır; aynı teklif iki kez
  kazanılamaz (eşzamanlı ikinci istek çakışma alır, tek iş açılır).
- [ ] AC-10 — Olay kaydı "Kazanıldı" olayını ek bilgisiyle (kazanma tarihi, iş no, şablon, taksit
  sayısı) yazar; Geçmiş "Kazanıldı · İŞ-001" gösterir; olay kaydı güncellenemez ve silinemez.
- [ ] AC-11 — Panel ve liste: kazanılmış teklifte İş bölümü (no, AKTİF, sözleşme tutarı, kazanma
  tarihi, şablon, satırlar) ve geçiş düğmesi yok; liste rozeti "KAZANILDI → İŞ-NNN", Yaş "—"; KAZANILDI
  süzgeci yalnız kazanılmışları gösterir; açık hat kartları kazanılan teklifi saymaz.
- [ ] AC-12 — Sihirbaz durumları mockup'la aynı anlamda: adım 1 ve 2, önizleme anında güncellenir,
  doğrulama hataları alan yanında, kaydediliyor, hata (girdiler korunur), çakışma; klavyeyle
  baştan sona tamamlanır, odak tuzağı ve Esc çalışır.
- [ ] AC-13 — Yetki: Finans ve Görüntüleyici "Kazanıldı" düğmesini görmez, sunucu isteklerini
  reddeder; tüm roller İş bölümünü görür; başka kurumun teklifinde kazanma "bulunamadı" ile
  reddedilir ve hiçbir şey yazılmaz; oturumsuz istek reddedilir.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
