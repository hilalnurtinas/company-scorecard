# Spec 0033 — Süresiz aylık tekrarlı dağıtım şablonu

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0033-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu ve şirket sahibi, bitiş tarihi olmayan aylık sözleşmeleri (bakım, abonelik, kira)
planlamak istiyor. Spec 0032 yalnız bitişli aylık tekrarı (2–24 ay) getirdi; süresiz işler uydurma bir
ay sayısıyla açılıyor ya da Excel'e kaçıyor. Bu spec "Aylık tekrarlı" şablonuna **Süresiz** seçeneğini
ekler: iş açılınca 12 aylık plan yazılır ve plan ay geçtikçe kendiliğinden uzar, böylece bulunulan
aydan itibaren her zaman 12 ay planlıdır (BR-14). Süresiz işin sözleşme tutarı o ana kadar planlanan
tutardır ve plan uzadıkça artar; satır toplamı her an sözleşme tutarına eşittir (BR-6).

Başarı ölçütleri: karnenin ileri 3 aylık projeksiyonu süresiz işlerde hiç boş kalmaz; gerçekleşme yine
yalnız tahsilattan gelir; uzatma hiçbir dönemi iki kez eklemez.

Bilinçli olarak yapılmayanlar: süresiz işi **sonlandırma** (son ay seçip sonraki satırları plandan
çıkarma — hemen sonraki spec), aylık bedel değişikliği (zam), açılmış işin şablonunu değiştirme.

## Requirements
1. **Süre seçimi.** Kazanma sihirbazının 2. adımında "Aylık tekrarlı" seçilince bir **Süre** alt
   seçimi görünür: Bitişli · Süresiz; varsayılan Bitişli. Bitişli, spec 0032'deki aylık tekrarlıdır
   (değişmez). Süresiz seçilince ay sayısı alanı görünmez; bilgi kutusu "Aylık bedel ₺45.000,00 —
   teklifin geçerli tutarı (R1). Süresiz: her ay plana bir ay eklenir; sözleşme tutarı planlanan
   tutardır." der. Aylık bedelin anlamı, başlangıç dönemi kuralları ve REVİZYONDA davranışı 0032
   Req 2–3'teki gibidir.
2. **Önizleme.** Süresizde önizleme iş açıldığında yazılacak satırları gösterir (Req 3); altında
   "Toplam · ilk 12 ay (planlanan)" ve "12 ay × ₺45.000,00 = ₺540.000,00 · sonra her ay +₺45.000,00".
3. **İlk plan.** Kazanmada başlangıç döneminden başlayarak ardışık aylara, her biri tam aylık bedel
   olan BEKLİYOR satırlar yazılır; son satırın dönemi şunların **büyüğüdür**: başlangıç dönemi + 11
   ay, kurumun saat dilimine göre bu ay + 11 ay. (Başlangıç bu ay ya da ilerisiyse 12 satır; geçen ay
   başlayan işte 13 satır.) Sözleşme tutarı yazılan satırların toplamıdır.
4. **Kayan ufuk.** AKTİF süresiz işin planı, kurumun saat dilimine göre bulunulan ayın 11 ay sonrasına
   kadar her ayı kapsar. Ay değişince plan, eksik kalan her ay için ardışık birer BEKLİYOR satırla
   (tam aylık bedel) uzar; birkaç ay hiç açılmadıysa eksik aylar birlikte eklenir. Uzatma kullanıcı
   eylemi beklemez: işin, satırlarının ya da bunlardan hesaplanan bir toplamın (İş bölümü, İş ve Gelir
   Planı, karne) gösterildiği her yerde plan bu kurala uymuş görünür. Uzatma bir **sistem eylemidir**:
   kimseye atfedilmez ve okuyan kullanıcının rolünden bağımsız olur (Görüntüleyici'nin okuması da planı
   uzamış gösterir); Görüntüleyici'nin kendi değiştirme yetkisi yine yoktur (hassas alan 4).
5. **Uzatma kuralları.** Uzatma yalnız işin son satırının döneminden sonraki ayları ekler; bir dönem
   iki kez eklenmez (eşzamanlı okumalar dahil). Satır ekleme ve sözleşme tutarının artışı tek işlemde
   olur: satır toplamı her an sözleşme tutarına eşittir (BR-6, invariant 2). Kısmi tahsilatla bölünmüş
   satırlar (BR-8) uzatmayı etkilemez. TAMAMLANDI ya da İPTAL işin planı uzamaz. Uzatma gerçekleşmeyi
   değiştirmez; karnede "geçmiş ay değişti" işareti üretmez (BR-12).
6. **İptal.** Süresiz iş 0031'deki gibi İPTAL edilebilir (Sahip, Finans; gerekçeli); tahsil edilmemiş
   satırlar İPTAL görünür ve plan o andan sonra uzamaz. TAMAMLANDI kuralı (tüm satırlar TAHSİL
   EDİLDİ) diğer işler için değişmez; süresiz iş bu spec'te **tamamlanamaz** — satırların hepsi peşin
   tahsil edilmiş olsa bile tamamlama reddedilir ("Süresiz iş tamamlanamaz.") ve İş bölümünde "İşi
   tamamla" düğmesi gösterilmez (bitiş yolu sonlandırma spec'inde; R-08, hilalnurtinas, 2026-12-15).
7. **Olay kaydı.** "Kazanıldı" olayı şablonu süresiz aylık tekrarlı olarak ve ilk plandaki satır
   sayısıyla taşır; Geçmiş "Kazanıldı · İŞ-NNN" gösterir (değişmez). Aylık uzatma için olay yazılmaz.
8. **Görünüm.** İş bölümünde "Dağıtım": "Aylık tekrarlı · süresiz × ₺45.000,00"; sözleşme tutarı
   satırının etiketi "Sözleşme tutarı (planlanan)", altında "Süresiz; plan her ay bir ay uzar.".
   Bitişli ve diğer şablonların görünümü değişmez.
9. **Sonraki adımlar.** Uzatılan satırlar sıradan gelir planı satırlarıdır: tahsilat (kısmi bölme
   dahil), tahsilatı geri alma, GECİKTİ, karne gerçekleşmesi ve projeksiyonu 0032'deki satırlar gibi
   çalışır. Karnenin ileri 3 aylık projeksiyonunun planlı geliri AKTİF süresiz işin bedelini her ay içerir.
10. **Sunucu doğrulaması ve kayıt.** Süresiz kazanma 0032 Req 9–10'daki gibi doğrulanır ve hep-ya-hiç
    yazılır; ay sayısı süresizde dikkate alınmaz. Yetki ve kiracı kuralları 0032 Req 13'teki gibidir;
    uzatma yalnız işin kendi kurumunun verisine dokunur.

## User experience
- Flow: Teklif paneli → "Kazanıldı" → sihirbaz adım 1 (0032'deki gibi) → adım 2: "Aylık tekrarlı"
  → Süre: Süresiz → bilgi kutusu, başlangıç dönemi, 12 satırlık önizleme → "Kazan ve iş aç" →
  panel KAZANILDI, İş bölümünde süresiz etiketi ve planlanan sözleşme tutarı. Sonraki aylarda paneli,
  İş ve Gelir Planı'nı ya da karneyi açan kullanıcı uzamış planı görür.
- States:
  - Adım 2 · aylık tekrarlı, Süre: Bitişli (varsayılan; 0032 ekranı + Süre alt seçimi).
  - Adım 2 · aylık tekrarlı, Süre: Süresiz (ay sayısı yok, bilgi kutusu, önizleme ve ek not).
  - Teklif paneli · süresiz iş, açıldığı ay (12 BEKLİYOR satır, ₺540.000,00).
  - Teklif paneli · süresiz iş, plan uzamış (iki ay sonra: 14 satır, ilk ikisi tahsil edilmiş,
    ₺630.000,00).
  - Teklif paneli · süresiz iş İPTAL (satırlar İPTAL, plan uzamaz).
  - Doğrulama hatası, kaydediliyor, hata, çakışma: 0032 ve 0011'deki gibi.
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0033/index.html @902a6b2
  (sekmeler: `#kazan-aylik-tekrarli-bitisli`, `#kazan-aylik-tekrarli-suresiz`, `#teklif-kazanildi-suresiz`,
  `#teklif-kazanildi-suresiz-uzamis`, `#teklif-kazanildi-suresiz-iptal`); değişmeyen durumlar için
  docs/design/mockups/0032/index.html ve 0011.
- Accessibility: Süre alt seçimi `fieldset`/`legend` ("Süre") radyo grubu, klavyeyle seçilir; Süresiz
  seçilince ay sayısı alanı odak sırasından da çıkar; bilgi kutusu ve önizleme toplamı 0032'deki gibi
  okunur (`aria-live` toplam); kontrast ≥ 4.5:1.

## Constraints & out of scope
- Sensitive area: Para hesapları, Hesaplanan değerler, Yetki ve roller, Kiracı izolasyonu, Salt ekleme
  kayıtları (`docs/domain.md`, hassas alan 1, 2, 3, 4, 7).
- Para: `decimal`/`numeric(18,2)`, `AwayFromZero`; her satır tam aylık bedel, yuvarlama yok.
- Bu spec `docs/domain.md`'yi günceller: "Dağıtım şablonu" (süresiz aylık tekrarlı), BR-6 ve invariant 2
  (süresiz işte sözleşme tutarı = planlanan satırların toplamı, plan uzadıkça artar), BR-14 (süresiz işte
  kayan 12 aylık plan), EventLog (uzatma olay yazmaz), hassas alan 4 (uzatma sistem eylemidir, okuyan
  kullanıcının rolünden bağımsızdır).
- Ara dönem: sonlandırma spec'i gelene kadar süresiz iş yalnız İPTAL ile kapanır; İPTAL tahsil
  edilmemiş geçmiş ayları da İPTAL gösterir (0031 davranışı). Bu bilinçli bir geçiş sınırıdır.
- Kapsam dışı: sonlandırma (hemen sonraki spec), bedel değişikliği (zam), süresiz işi bitişliye ya da
  tersine çevirme, teklifsiz iş, teklif tarafında "aylık/süresiz" işareti, uzatma için olay kaydı.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı, 0033 netleştirme 6).
- Split: sonlandırma ayrı spec (netleştirme 1, hilalnurtinas, 2026-12-15).

## Acceptance criteria
- [ ] AC-1 — Sihirbaz: "Aylık tekrarlı"da Süre alt seçimi (Bitişli varsayılan) görünür; Bitişli 0032'nin
  AC-2/AC-3 örnekleriyle aynı sonucu verir; Süresiz seçilince ay sayısı alanı görünmez ve odak sırasında
  yoktur, bilgi kutusu, 12 satırlık önizleme ve "· sonra her ay +₺45.000,00" notu gösterilir.
- [ ] AC-2 — İlk plan: ₺45.000,00 bedelli süresiz kazanma, başlangıç 2026-12, bugün 2026-12 → 2026-12 …
  2027-11 arası 12 BEKLİYOR satır, her biri ₺45.000,00, sözleşme ₺540.000,00; başlangıç 12 ay ileri →
  12 satır başlangıçtan; geçen ay tarihli kazanma ve geçen ay başlangıç → 13 satır (geçen ay … bu ay +11).
- [ ] AC-3 — Kayan ufuk: kurum takviminde 2027-02'ye gelindiğinde iş okunduğunda plan 2028-01'e kadar
  14 satırdır ve sözleşme ₺630.000,00'dır; ay sınırında (kurum saat dilimiyle son gün 23:59 / ilk gün
  00:00) doğru aya göre uzar; aynı ayda tekrar okumak satır eklemez; Görüntüleyici'nin okuması da planı
  uzatır; uzatma "geçmiş ay değişti" işareti üretmez.
- [ ] AC-4 — Uzatma güvenliği: eşzamanlı okumalar bir dönemi iki kez eklemez; uzatmada satır ve sözleşme
  tutarından biri yazılamazsa ikisi de değişmez; her durumda satır toplamı = sözleşme tutarı; kısmi
  tahsilatla bölünmüş dönem yeniden eklenmez.
- [ ] AC-5 — Kapalı iş: İPTAL edilmiş süresiz işin planı sonraki aylarda uzamaz ve tahsil edilmemiş
  satırları İPTAL görünür; AKTİF süresiz iş TAMAMLANDI yapılamaz —
  tüm satırları tahsil edilmiş olsa bile sunucu reddeder ve "İşi tamamla" düğmesi görünmez (R-08).
- [ ] AC-6 — Sonraki adımlar: uzatılan satırda tahsilat (kısmi bölme dahil), tahsilatı geri alma ve
  GECİKTİ 0032 satırları gibi çalışır; karnenin ileri 3 aylık projeksiyonunun planlı geliri her ay
  süresiz işin bedelini içerir (iş 12 ay önce açılmış olsa da).
- [ ] AC-7 — Olay kaydı: "Kazanıldı" olayı süresiz şablonu ve ilk satır sayısını taşır; uzatma olay
  yazmaz; olay kaydı güncellenemez ve silinemez.
- [ ] AC-8 — Görünüm: İş bölümünde "Aylık tekrarlı · süresiz × ₺45.000,00", "Sözleşme tutarı
  (planlanan)" ve "Süresiz; plan her ay bir ay uzar."; ekran durumları mockup 0033 sekmeleriyle aynı
  anlamdadır; Süre grubu klavyeyle kullanılır.
- [ ] AC-9 — Hep-ya-hiç, yetki ve kiracı: süresiz kazanma 0032 AC-8 gibi hep-ya-hiç ve eşzamanlılık
  güvenlidir; Finans ve Görüntüleyici kazanamaz; başka kurumun teklifi "bulunamadı"; bir kurumun
  okuması başka kurumun işini uzatmaz.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 2 (taslak + öz-eleştiri kararları; BUILD'de R-08: süresiz iş tamamlanamaz — Req 6, AC-5) |
| Fix rounds | 2 (review 1 → fix-1, VERIFY 1 → fix-2; review 2 ve 3 temiz) |
| Review findings: real / noise / deferred | 5 / 2 / 0 (real: review 1 L-1…L-3 Low, VERIFY 1 F-1 Medium, F-2 Info; noise: VERIFY 1 F-3, F-4 Info) |
| Regressions introduced | 0 |
| Bugs escaped to production | — (ship anında bilinmiyor) |
