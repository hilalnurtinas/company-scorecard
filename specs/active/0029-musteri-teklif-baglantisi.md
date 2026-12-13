# Spec 0029 — Müşteri teklif bağlantısı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0029-plan.md`
- Self-critique: done
- Source: kullanıcı talebi "müşteri giriş paneli (tekliflerin onaylanacağı vs alan)" (hilalnurtinas, 2026-12-13);
  netleştirme kararları ve bölme: bu spec (A) bağlantı + salt okunur görünüm, onay/red ayrı spec (B) — hilalnurtinas,
  2026-12-13; `docs/domain.md` v1 kapsamına alındı; hassas alan 1, 4, 6
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0029/index.html (bu taslağın commit'i)

## Intent
Satış Sorumlusu gönderdiği teklifi bugün PDF ekiyle e-postada dolaştırıyor; müşteri hangi sürümün güncel olduğunu
bilemiyor. Bu spec ile satış sorumlusu gönderilmiş bir teklif için müşteriye özel, tahmin edilemez ve süreli bir
bağlantı oluşturur, kopyalayıp kendi kanalından iletir; müşteri hesap ya da parola olmadan bağlantıyı açar, teklifin o
sürümünü görür ve PDF'ini indirir. Başarı: müşteri her zaman doğru sürümü görür; teklif değişince eski bağlantı
bunu söyler. Bilinçli olarak yapılmayanlar: müşteri hesabı/girişi, onay ve red (spec B), e-posta gönderimi, yorum,
müşterinin birden çok teklifini bir arada görmesi.

## Requirements
1. **Kim, ne zaman:** Sahip ve Satış, durumu GÖNDERİLDİ olan bir teklifin panelindeki "Müşteri bağlantısı" bölümünden
   "Bağlantı oluştur" ile bağlantı oluşturur. Bağlantı teklifin o anki geçerli (son gönderilmiş) sürümüne bağlıdır.
   Diğer durumlarda (TASLAK, REVİZYONDA, KAZANILDI, KAYBEDİLDİ, VAZGEÇİLDİ) bölüm bağlantı oluşturmaz ve nedenini
   söyler. Finans ve Görüntüleyici bölümü salt okunur görür; sunucu bu rollerin oluşturma ve geri alma isteklerini
   reddeder (403).
2. **Bağlantı:** en az 256 bit rastgele değerdir; sunucuda yalnız özeti saklanır; bağlantı yalnız oluşturma yanıtında
   bir kez görünür ("Bağlantıyı kopyala"; "Bağlantı yalnız şimdi görünür; 30 gün geçerlidir.") ve loglanmaz. Bağlantı
   değeri adresin `#` sonrasında taşınır (sunucu erişim loglarına düşmez). Geçerlilik oluşturmadan itibaren 30 gündür.
3. **Teklif başına tek etkin bağlantı:** "Yeni bağlantı" eskisini hemen geçersiz kılar ve süreyi yeniden 30 gün
   başlatır; "Bağlantıyı geri al" etkin bağlantıyı hemen geçersiz kılar. Panel etkin bağlantı için oluşturma ve son
   geçerlilik tarihini, bağlı sürümü (ör. R1) ve oluşturanı gösterir; bağlantının kendisini bir daha göstermez.
4. **Müşteri sayfası** (oturumsuz, uygulama menüsü olmadan): kurum adı, "TEKLİF", teklif numarası ve sürüm, teklif
   tarihi, geçerlilik tarihi (varsa), müşteri unvanı, konu, tutar (sembollü, kuruşlu, "KDV hariç"), not (varsa) ve
   "PDF indir" (spec 0027'deki belgenin aynısı, bağlı sürüm). Sayfa iletişim bilgisi, sorumlu kullanıcı, teklif
   durumu, iç olay geçmişi ve kurumun başka hiçbir verisini göstermez.
5. **Geçersiz bağlantı:** bağlantı yoksa, süresi dolduysa ya da geri alındı/yenilendiyse sayfa tek bir ileti gösterir
   (hangisi olduğu söylenmez): "Bu bağlantı geçerli değil. Teklifi gönderen kişiden yeni bağlantı isteyin."
6. **Teklif değişti:** bağlı sürümden sonra teklif revizyona girdiyse ya da yeni bir sürüm gönderildiyse sayfa teklif
   içeriğini göstermez: "Bu teklif güncellendi. Güncel bağlantıyı teklifi gönderen kişiden isteyin." Teklif kapandıysa
   (KAZANILDI, KAYBEDİLDİ, VAZGEÇİLDİ): "Bu teklif artık açık değil." Bu iki durumda da kurum adı görünür, teklif
   numarası, tutar ve durum görünmez.
7. **Kiracı izolasyonu:** bağlantı yalnız kendi kurumunun, kendi teklifinin bağlı sürümünü açar; oturumsuz uç kurum
   kimliğini istemciden almaz. Oturumlu uçlar (oluşturma, yenileme, geri alma, durum) başka kurumun teklifi için
   "bulunamadı" döner.
8. **Kayıt:** bağlantı oluşturma, yenileme ve geri alma EventLog'a yazılır (teklif kimliği ve sürüm; bağlantı ve
   özeti yok). Müşterinin sayfayı açması kaydedilmez. Bağlantı, özeti, müşteri unvanı, konu, not ve tutar loglara ve
   hata iletilerine yazılmaz.
9. **Hız:** müşteri sayfası < 2 sn'de açılır; PDF spec 0027 Req 12 ile aynı (< 3 sn).

## User experience
- Flow (iç): Teklif Hattı → teklif (GÖNDERİLDİ) → panel → "Müşteri bağlantısı" → "Bağlantı oluştur" → bağlantı +
  "Bağlantıyı kopyala" (+ "Kopyalandı") → panel kapanıp açılınca: "Etkin · R1 · oluşturma 13.12.2026 · son geçerlilik
  12.01.2027 · Ayşe Demir" + "Yeni bağlantı" + "Bağlantıyı geri al" (onaylı küçük diyalog).
- Flow (müşteri): bağlantı → yükleniyor → teklif sayfası → "PDF indir".
- States (iç panel bölümü): bağlantı yok (GÖNDERİLDİ) · oluşturuluyor · bağlantı hazır (bir kez) · etkin · geri alma
  onayı · oluşturma/geri alma hatası ("Bağlantı oluşturulamadı. Tekrar deneyin.") · teklif gönderilmemiş/
  revizyonda/kapalı (neden metni, düğme yok) · Finans/Görüntüleyici (durum görünür, düğme yok).
- States (müşteri sayfası): yükleniyor · teklif · geçersiz bağlantı · teklif güncellendi · teklif kapalı · bağlantı
  hatası ("Teklif şu an açılamıyor. Biraz sonra tekrar deneyin.") · PDF hazırlanıyor/hata (spec 0027 ile aynı).
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0029/index.html
- Accessibility: düğmeler klavyeyle; "Kopyalandı" ve hata iletileri `aria-live`; müşteri sayfası tek başlık
  hiyerarşisi (h1 kurum adı değil, "Teklif TKF-…"), tutar metin olarak okunur.
- Mobile: müşteri sayfası telefonda okunur (390×844, yatay kaydırma yok); iç panel masaüstü.

## Constraints & out of scope
- Hassas alan 1 (kiracı izolasyonu: oturumsuz uçta bağlantı özetiyle kurumlar arası arama gerekir → yeni ADR, ADR-0006 /
  0008 deseni; her yeni uç için "başka kurumun verisine erişilemez" testi), 4 (roller sunucuda), 6 (KVKK: müşteri
  sayfası en az veri; açılış kaydı yok).
- `docs/domain.md` güncellenir: v1 kapsamı (müşteri teklif bağlantısı, spec 0029); müşteri bir kullanıcı ya da rol
  değildir (roller sabit dört değer kalır); EventLog listesine bağlantı olayları.
- Hız sınırı yok (spec 0024 ile aynı karar, B-14): bağlantı 256 bit, tahmin pratikte imkânsız.
- Split: proposed (A) bu spec, (B) müşteri onayı/reddi — hilalnurtinas, 2026-12-13; (B) bu spec ship edildikten sonra.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).
- Dışarıda: onay/red (B); müşteri hesabı, parola, müşteri rolü; e-posta gönderimi; müşterinin yorumu/revizyon talebi;
  müşteri açılışının izlenmesi; birden çok teklif tek sayfada; özel alan adı; hız sınırı.

## Öz-eleştiri kararları (hilalnurtinas, spec onayıyla, 2026-12-13)
- **Yalnız GÖNDERİLDİ teklifte oluşturma:** müşteriye taslak ya da yarım revizyon gitmesin; REVİZYONDA'da geçerli
  sürüm gönderilmiş olsa da müşteri yakında değişecek içeriği görmesin.
- **30 gün, teklif geçerliliğinden bağımsız:** geçerlilik tarihi isteğe bağlı ve geçmiş olabilir; sabit süre basit ve
  öngörülebilir. Süresi dolan bağlantı "Yeni bağlantı" ile yenilenir.
- **Bağlantı bir kez görünür:** sızan veritabanı yedeği bağlantı vermez (spec 0024 ile aynı); kaybolan bağlantı
  yenilenir.
- **Güncellendi/kapalı iletisinde teklif bilgisi yok:** eski bağlantıyı bulan biri tutar ya da sonuç öğrenmesin.
- **Müşteri açılışı izlenmez:** KVKK ve kapsam; satış "müşteri baktı mı" bilgisini B ya da sonraki iş getirebilir.
- Mockup Artifacts'a yayımlanmaz.

## Acceptance criteria
- [ ] AC-1 — Oluşturma: Sahip ve Satış GÖNDERİLDİ bir teklif için bağlantı oluşturur; yanıt bağlantıyı bir kez verir,
  veritabanında yalnız özeti vardır; bağlantı geçerli sürüme bağlıdır; EventLog'a olay düşer (bağlantısız).
- [ ] AC-2 — Durum kuralı: TASLAK, REVİZYONDA ve kapalı tekliflerde oluşturma reddedilir ve panel nedeni gösterir;
  Finans ve Görüntüleyici oluşturma ve geri almada 403 alır, bölümü salt okunur görür.
- [ ] AC-3 — Müşteri sayfası: geçerli bağlantı oturumsuz açılır, Req 4'teki alanları bağlı sürümün değerleriyle
  gösterir, iletişim/sorumlu/durum/olay göstermez; "PDF indir" bağlı sürümün belgesini indirir.
- [ ] AC-4 — Tek etkin bağlantı: "Yeni bağlantı" sonrası eski bağlantı geçersiz iletisi verir, yenisi açılır;
  "Bağlantıyı geri al" sonrası bağlantı geçersizdir; ikisi de EventLog'a yazılır.
- [ ] AC-5 — Süre: 30 günü geçen bağlantı (saat ileri alınarak) geçersiz iletisi verir; olmayan, süresi dolmuş, geri
  alınmış ve yenilenmiş bağlantı aynı iletiyi ve aynı yanıtı verir.
- [ ] AC-6 — Teklif değişti: bağlı sürümden sonra revizyon açılınca ve yeni sürüm gönderilince "güncellendi", teklif
  kapanınca "artık açık değil" görünür; ikisinde de numara, tutar, durum görünmez.
- [ ] AC-7 — İzolasyon: bağlantı yalnız kendi teklifini açar; başka kurumun teklifi için oturumlu uçlar "bulunamadı"
  döner; oturumsuz uç kurum kimliği kabul etmez.
- [ ] AC-8 — KVKK ve loglar: bağlantı, özeti, unvan, konu, not ve tutar uygulama loglarında ve hata yanıtlarında yoktur;
  müşteri açılışı hiçbir kayıt yazmaz.
- [ ] AC-9 — Arayüz durumları: panel bölümünün ve müşteri sayfasının User experience'taki her durumu mockup'la aynı
  anlamda görünür; "Kopyalandı" ve hatalar duyurulur; müşteri sayfası 390×844'te yatay kaydırmasız okunur.
- [ ] AC-10 — Hız: müşteri sayfası < 2 sn'de açılır.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 3 |
| Review findings: real / noise / deferred | 8 / 2 / 1 (review 1–4 + VERIFY 1–2; B-38 davet sayfası) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (henüz canlıda değil) |
