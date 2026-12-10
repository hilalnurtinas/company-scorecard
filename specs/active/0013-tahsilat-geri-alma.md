# Spec 0013 — Tahsilatı geri alma

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0013-plan.md`
- Self-critique: done

## Intent
Finans sorumlusu ve şirket sahibi, yanlış girilmiş bir tahsilatı (yanlış satır, tutar ya da
tarih) geri almak istiyor. Geri alınan satır yeniden tahsil bekler; dönemi geçmişse yine GECİKTİ
hesaplanır. Tahsilatın yazıldığı ayın gerçekleşmesi kendiliğinden düşer. Geri alma olay kaydına
gerekçesiyle **eklenir**; tahsilat kaydı silinmez. Tahsilat geçmiş bir aya aitse geri alma geçmiş
ay düzeltmesi olarak işaretlenir (BR-12). Düzeltme "geri al + yeniden tahsil et" ile yapılır.

Başarı ölçütleri:
- Yanlış tahsilat birkaç tıkla, gerekçesi ve izi kalarak düzeltilir.
- İşin satır toplamı her an sözleşme tutarıdır; gerçekleşme yalnız geçerli tahsilatlardan oluşur.
- Kim, ne zaman, neden geri aldı sorusu satırın Geçmiş'inden cevaplanır.

Bilinçli olarak yapılmayanlar: tahsilatı yerinde düzenleme (tutar, tarih, not), bölünmüş
satırları yeniden birleştirme, toplu geri alma, karnedeki "geçmiş ay değişti" işareti.

## Requirements
1. **Geri alma düğmesi:** Sahip veya Finans, İş ve Gelir Planı ekranında TAHSİL EDİLDİ bir satırın
   panelinde **"Tahsilatı geri al"** düğmesini görür. BEKLİYOR ve GECİKTİ satırda bu düğme yoktur.
   Teklif panelindeki İş bölümü salt okunur kalır; orada düğme yoktur (spec 0012 Req 14).
2. **Geri alma diyaloğu** (tek adım) açıkça yazar:
   - Satır özeti: iş no, müşteri, dönem, tahsil edilen tutar, tahsilat tarihi.
   - "Gerçekleşmeden ₺95.000,00 düşülecek (Aralık 2026)." — ay, **tahsilat tarihinin ayıdır**
     (BR-9).
   - Satırın döneceği durum: dönemi bu ay ya da ileride ise "Satır yeniden tahsil bekler.";
     geçmişse "Satır yeniden tahsil bekler; dönemi geçtiği için GECİKTİ · N g görünür."
   - Satır kısmi tahsilatla bölünmüşse ayrıca: "Satır ₺250.000,00 tutarıyla yeniden tahsil
     bekler; aynı dönemdeki ₺166.666,83'lük satır ayrı kalır."
   - Tahsilat tarihi bu aydan önceki bir aydaysa ayrıca: "Tahsilat geçmiş bir aya (Kasım 2026)
     ait; o ayın gerçekleşmesi değişir."
   - Her durumda: "Tahsilat kaydı silinmez; geri alma Geçmiş'e eklenir."
   - **Gerekçe** (zorunlu): en çok 500 karakter; yalnız boşluktan oluşan gerekçe boş sayılır.
   Kullanıcı **"Tahsilatı geri al"** ya da **"Vazgeç"** seçer.
3. **Geri almanın etkisi:** satır yeniden tahsil edilmemiş olur — BEKLİYOR (dönemi bu ay ya da
   ileride) ya da GECİKTİ · N g (dönemi geçmiş; BR-7, hesaplanır). Satırın tahsilat bilgileri
   (tarih, tahsil edilen tutar, not, kaydeden, kayıt zamanı) satırdan kalkar. Satırın tutarı ve
   dönemi değişmez; işin satır toplamı değişmez (BR-6, değişmez 2).
4. **Bölünmüş satırlar birleşmez:** kısmi tahsilatla bölünmüş bir satırın tahsilatı geri
   alınınca satır, tahsil edilmiş olduğu tutarla yeniden tahsil bekler; kısmi tahsilattan doğan
   kalan satır olduğu gibi kalır (BEKLİYOR, GECİKTİ ya da TAHSİL EDİLDİ). Kısmi tahsilattan doğan
   bir satırın tahsilatı da aynı kuralla, yalnız o satır için geri alınır.
5. **Yeniden tahsil:** geri alınan satır yeniden "Tahsil edildi" ile, spec 0012'nin kurallarıyla
   (tam ya da kısmi, tutar ve tarih sınırları) tahsil edilebilir; bir satırın tahsilatı birden
   çok kez geri alınıp yeniden tahsil edilebilir.
6. **Gerçekleşme** (BR-9): geri alınan tahsilat, tahsilat tarihinin ayının gerçekleşmesinden
   düşer; özet kartlar (Bu ay tahsil edilen, Geciken tahsilat, Bekleyen) yenilenir. Gerçekleşme
   yine yalnız geçerli (geri alınmamış) tahsilatlardan hesaplanır; elle yazılmaz.
7. **Olay kaydı** (salt ekleme): her geri almada **"Tahsilat geri alındı"** olayı yazılır:
   işlemi yapan, işlem zamanı ve ek bilgi (iş no, dönem, geri alınan tutar, tahsilat tarihi).
   **Gerekçe ve geri alınan tahsilatın notu olay kaydına girmez** (açıklama metinleri olay
   kaydına yazılmaz — spec 0007 Req 7, KVKK): satıra bağlı, salt ekleme bir **geri alma
   kaydında** saklanır ve olay bu kayda bağlanır; kurum silmede bu kayıt temizlenebilir. Gerekçe
   ve not uygulama loglarına ve hata yanıtlarına yazılmaz. Önceki "Tahsil edildi" ve "Satır
   bölündü" olayları değişmez ve silinmez. Tahsilat tarihi bu aydan önceki bir aydaysa olay **geçmiş ay
   düzeltmesi** olarak işaretlenir (BR-12); işaret satırın dönemine değil tahsilat tarihinin
   ayına bakar.
8. **Satır paneli Geçmiş'i** olayları oluş sırasıyla gösterir; geri alınan satırda "Tahsil
   edildi" olayı yerinde kalır, altında "Tahsilat geri alındı · ₺95.000,00 (02.12.2026)",
   gerekçe, işlemi yapan ve zamanı görünür.
9. **Hep-ya-hiç:** satırın geri alınması ve olay kaydı tek işlemde yazılır; biri yazılamazsa
   hiçbiri yazılmaz. Diyalog iptal edilir ya da kapatılırsa hiçbir şey yazılmaz.
10. **Eşzamanlılık:** aynı satırda eşzamanlı iki işlemden (iki geri alma ya da geri alma ile
    satırı değiştiren başka bir işlem) yalnız biri uygulanır; diğerine "Bu satır siz işlem
    yaparken değişti. Tahsilat geri alınmadı." ve "Satırı yeniden aç" gösterilir, hiçbir şey
    yazılmaz (0007 deseni). Tahsil edilmemiş satırda geri alma reddedilir.
11. **Tahsilat onay metni değişir** (spec 0012 Req 7): onay adımındaki "Tahsilat kaydedildikten
    sonra geri alınamaz." yerine "Yanlış girilirse tahsilat satır panelinden gerekçeyle geri
    alınabilir." yazar; 0012'nin diğer onay metinleri aynen kalır.
12. **Yetki ve izolasyon:** Satış ve Görüntüleyici düğmeyi görmez; sunucu bu rollerin geri alma
    isteğini reddeder. Kullanıcı yalnız kendi kurumunun satırını geri alabilir; başka kurumun
    satır kimliği verilirse satır yok sayılır (varlığı sızdırılmaz). Oturumsuz ya da süresi
    dolmuş oturumla istek yapılamaz.

## User experience
- Flow: İş ve Gelir Planı → (süzgeç TAHSİL EDİLDİ ya da Tümü) satır seç → yan panel →
  "Tahsilatı geri al" → **Tahsilatı geri al** diyaloğu (Req 2 metinleri + gerekçe) → "Tahsilatı
  geri al" → diyalog kapanır, panelde "Tahsilat geri alındı." durum mesajı; panel satırı
  BEKLİYOR ya da GECİKTİ ve "Tahsil edildi" düğmesiyle, Geçmiş'te geri alma olayıyla gösterir;
  liste ve özet kartlar yenilenir. "Vazgeç", Esc ya da kapatma hiçbir şey yazmaz.
- States:
  - Satır paneli: TAHSİL EDİLDİ + "Tahsilatı geri al" (Sahip, Finans) · TAHSİL EDİLDİ salt okunur
    rol (Satış, Görüntüleyici; düğme yok) · geri alındıktan sonra (BEKLİYOR/GECİKTİ, "Tahsil
    edildi" düğmesi, Geçmiş'te iki olay).
  - Diyalog: bu ayın tahsilatı · geçmiş ay tahsilatı ve bölünmüş satır · doğrulama hatası (alan
    yanında: "Geri alma gerekçesini yazın.", "Gerekçe en fazla 500 karakter olabilir.") · geri
    alınıyor ("Geri alınıyor…", düğmeler ve gerekçe kapalı) · hata ("Tahsilat geri alınamadı.
    Bağlantınızı kontrol edip tekrar deneyin."; gerekçe korunur) · çakışma (Req 10).
  - Başarı: "Tahsilat geri alındı." (`aria-live="polite"`).
  - Tahsilat diyaloğu adım 2: 0012 onay metni güncellenmiş hâli (Req 11).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak:
  docs/design/mockups/0013/index.html @134749e (ilk onay @af0c5cf; R-08 aşağıda). Sekmeler:
  `#satir-tahsil-edildi`, `#satir-salt-okunur-rol`, `#geri-alma-bu-ay`,
  `#geri-alma-gecmis-ay-bolunmus`, `#geri-alma-dogrulama-hatasi`, `#geri-alma-kaydediliyor`,
  `#geri-alma-hatasi`, `#geri-alma-cakisma`, `#geri-alma-basari`, `#tahsilat-onay-guncel`.
- Accessibility: diyalog odak tuzaklı (`role="dialog"`, `aria-modal`, Esc kapatır, odak
  "Tahsilatı geri al" panel düğmesine döner; başarıda panel başlığına); açılışta odak gerekçe
  alanına gider; gerekçe hatası `aria-invalid` ve `aria-describedby` ile okunur; durum mesajı
  `aria-live="polite"`; rozetler metin taşır; kontrast ≥ 4.5:1; baştan sona klavyeyle
  tamamlanır. Giriş ekranı masaüstüdür (v1).

## Constraints & out of scope
- Sensitive area: Para hesapları, Salt ekleme kayıtları, Yetki ve roller, Kiracı izolasyonu,
  Hesaplanan değerler (`docs/domain.md`, hassas alan 1, 2, 3, 4, 7).
- Para: `decimal`/`numeric(18,2)`, `float` yasak; geri almada hesap yoktur — satırın tutarı
  değişmez.
- GECİKTİ, gecikme günü, gerçekleşme ve özet kartlar hesaplanır, saklanmaz (değişmez 4). "Bugün"
  ve "bu ay" kurumun saat dilimine göredir (v1: Europe/Istanbul).
- Olay kaydı salt eklemedir (değişmez 3): geri alma yeni olaydır; önceki olaylar güncellenmez,
  silinmez. Açıklama metinleri (gerekçe, not) olay kaydına girmez (spec 0007 Req 7); geri alma
  kaydı da salt eklemedir, yalnız kurum silme yolu (B-19) onu temizleyebilir.
- Spec değişikliği (R-08, 2026-12-10, onaydan sonra, plan öncesi): Req 7 ve AC-5 — gerekçe ve not
  olay kaydı yerine geri alma kaydında (PLAN'da bulunan 0007 kuralıyla çelişki; hilalnurtinas
  kararı: seçenek A).
- Spec değişikliği (R-08, 2026-12-10, BUILD sırasında): mockup @134749e — gerekçe ipucu "En çok 500
  karakter · Geçmiş'te görünür" (gerekçe olay kaydına girmez, Req 7) ve bölünmüş satır sekmesinde
  Req 2'nin durum maddesi de görünür (mockup spec'e uyduruldu; hilalnurtinas kararı).
- Bu spec `docs/domain.md`'yi günceller: BR-7'ye "TAHSİL EDİLDİ → BEKLİYOR yalnız gerekçeli geri
  almayla; bölünmüş satırlar birleşmez"; BR-12'ye geri almanın geçmiş ay işaretinin tahsilat
  tarihinin ayına baktığı; sözlükte Olay kaydı satırına "tahsilat geri alma".
- Supersedes: spec 0012 Req 7'nin "Tahsilat kaydedildikten sonra geri alınamaz." metni (Req 11)
  ve mockup 0012'deki aynı satır; 0012'nin geri kalanı aynen geçerli.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Size: 12 gereksinim, 10 kabul kriteri; tek kullanıcı yeteneği (tahsilatı geri almak). Bölme
  önerilmez: düğme, diyalog, geri alma ve olay kaydı aynı işlemde doğrulanmalıdır.
- Kapsam dışı: tahsilatı yerinde düzenleme; bölünmüş satırları birleştirme; toplu geri alma;
  karnedeki "geçmiş ay değişti" işareti ve karne kartları; geri almanın süre sınırı ya da ay
  kilidi (BR-12: v1'de ay kilitlenmez); iş durum geçişleri (BR-5); bildirim/e-posta; mobil giriş
  düzeni.

## Acceptance criteria
- [ ] AC-1 — Geri alma (bu ay): Sahip ve Finans, bu ay tarihli tahsilatı gerekçeyle geri alır;
  dönemi bu ay ya da ileride olan satır BEKLİYOR, dönemi geçmiş satır "GECİKTİ · N g" olur;
  satırın tahsilat bilgileri kalkar; satır tutarı ve işin satır toplamı değişmez.
- [ ] AC-2 — Bölünmüş satır: ₺416.666,83'lük satırda ₺250.000,00 kısmi tahsilatın geri alınması
  satırı ₺250.000,00 ile yeniden tahsil bekler hâle getirir; ₺166.666,83'lük kalan satır
  (BEKLİYOR ya da TAHSİL EDİLDİ) değişmez; kalan satırın tahsilatı da tek başına geri alınabilir;
  her durumda işin satır toplamı sözleşme tutarına eşittir (rastgele tahsil/geri al dizileriyle).
- [ ] AC-3 — Yeniden tahsil: geri alınan satır tam ve kısmi olarak yeniden tahsil edilir; aynı
  satırda geri al → tahsil et → geri al zinciri çalışır.
- [ ] AC-4 — Gerçekleşme: Aralık tarihli ₺95.000,00 tahsilatın geri alınması Aralık
  gerçekleşmesini ₺95.000,00 düşürür; Kasım tarihli tahsilatın geri alınması Kasım'ı düşürür,
  Aralık'ı değiştirmez; özet kartlar geri almadan sonra yenilenir.
- [ ] AC-5 — Olay kaydı ve geçmiş ay: her geri almada "Tahsilat geri alındı" olayı ek bilgileriyle
  yazılır; gerekçe ve geri alınan tahsilatın notu olayda değil olaya bağlı geri alma kaydında
  saklanır, değiştirilemez ve Geçmiş'te gerekçe görünür; önceki olaylar değişmez; tahsilat tarihi
  geçmiş aydaysa olay geçmiş ay düzeltmesi olarak işaretlenir, tahsilat tarihi bu aydaysa (satırın
  dönemi geçmiş olsa da) işaretlenmez; Geçmiş "Tahsil edildi"nin altında geri almayı gösterir.
- [ ] AC-6 — Gerekçe sınırları: boş ve yalnız boşluk gerekçe "Geri alma gerekçesini yazın." ile,
  501 karakter "Gerekçe en fazla 500 karakter olabilir." ile reddedilir, 500 karakter kabul;
  reddedilen istekte satır ve olay kaydı değişmez.
- [ ] AC-7 — Hep-ya-hiç ve geçersiz durum: olay yazılamazsa satır değişmez; diyalog iptalinde,
  Esc'te ya da kapatmada hiçbir şey yazılmaz; BEKLİYOR ya da GECİKTİ satırda geri alma
  reddedilir ve hiçbir şey yazılmaz.
- [ ] AC-8 — Eşzamanlılık: aynı satırda eşzamanlı iki geri almadan yalnız biri uygulanır, diğeri
  çakışma mesajını alır; yalnız bir "Tahsilat geri alındı" olayı yazılır.
- [ ] AC-9 — Ekran ve diyalog mockup'la aynı anlamda: panelin üç durumu, diyaloğun altı durumu
  (bu ay, geçmiş ay + bölünmüş, doğrulama hatası, geri alınıyor, hata — gerekçe korunur,
  çakışma), başarı mesajı ve güncellenen 0012 onay metni (Req 11); klavyeyle baştan sona
  tamamlanır, odak tuzağı ve Esc çalışır, odak kurallara göre döner.
- [ ] AC-10 — Yetki ve izolasyon: Satış ve Görüntüleyici düğmeyi görmez ve istekleri reddedilir;
  başka kurumun satırı bulunamaz olarak yanıtlanır ve değişmez; oturumsuz istek reddedilir;
  teklif panelinin İş bölümünde geri alma düğmesi yoktur.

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
