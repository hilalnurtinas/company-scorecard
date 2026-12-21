# Domain

> Bootstrap 2026-12-06. Kaynak: `sirket-karnesi-domain-brief.pdf` (Alan Tanım Dokümanı v1.0) ve
> bootstrap görüşmesi. Bir terim burada yoksa, ajan kendi anlamını uydurur — önce buraya ekleyin.

## Ürün ve hedef
**Şirket Karnesi**, 5–100 kişilik KOBİ'ler için çok kiracılı bir SaaS yönetim karnesidir: şirketin
verdiği teklifler, kazandığı işler, planladığı ve tahsil ettiği gelir, giderleri ve dönemsel
hedefleri **tek zincirde**.

**Kurucu ilke:** hedef gerçekleşmesi elle girilmez; zincirden akar. Kullanıcıya çift veri girişi
yaptıran her tasarım kararı ürünü Excel kopyasına çevirir ve **reddedilir**.

**Bu ürün değildir:** CRM (iletişim geçmişi, aktivite/görev takibi, pazarlama) · muhasebe programı
(fatura, KDV, resmi defter). Konum: ikisinin arasındaki yönetim karnesi.

**v1 kapsamı:** 5 ekran (Karne, Teklif Hattı, İş ve Gelir Planı, Giderler, Hedefler); zincirin
tamamı; Excel içe aktarım (müşteri, açık teklif, gider — **zorunlu**); 4 rol; haftalık karne
e-posta özeti; karne ekranı telefonda okunur (responsive), giriş ekranları masaüstü; teklif PDF'i
(spec 0027; 2026-12-13'te kapsam dışından alındı); müşteri teklif bağlantısı (spec 0029; hesapsız, süreli
bağlantıyla salt okunur teklif sayfası — müşteri kullanıcı ya da rol değildir); iş paneli (spec 0037; İş ve Gelir
Planı'nda satırdan açılan, işin özeti, gelir planı ve iş olaylarıyla — ayrı bir ekran değildir).
**v1 kapsam dışı:** muhasebe entegrasyonu, çoklu para birimi, aktivite/görev
takibi, API, SSO, bildirimler, senaryo/projeksiyon simülasyonu.

**v1 başarı ölçütü (pilot, 4 hafta canlı):** tekliflerin ≥%80'i sistemde · aylık kapanış ≤30 dk ·
GM karneyi haftada ≥2 kez açıyor · "hedefin neresindeyiz" Excel'siz cevaplanıyor.
**Performans hedefi:** kurum başına ≤10 kullanıcı, ≤2.000 teklif/yıl; karne < 2 sn.

**Personalar:** Şirket Sahibi/GM (karneyi okur, hedef koyar) · Satış Sorumlusu (teklif hattı) ·
Finans/Operasyon (gelir planı, tahsilat, gider) · Görüntüleyici (salt okunur).

## Ubiquitous language
Kodda İngilizce karşılık, arayüzde ve belgelerde Türkçe terim kullanılır.

| Term (TR) | Code (EN) | Meaning | Notes / not to be confused with |
|---|---|---|---|
| Kurum | `Organization` | Kiracı; tüm verinin sahibi. Saat dilimi (`TimeZoneId`, varsayılan Europe/Istanbul, arayüzü yok; spec 0038) haftalık özetin haftasını ve gönderim penceresini belirler | Müşteri değildir; karne ay sınırı v1'de İstanbul saatiyle kalır |
| Kullanıcı / Rol | `User` / `Role` | sahip · satış · finans · görüntüleyici | Roller sabit dört değer; müşteri teklif bağlantısı (spec 0029) kullanıcı değildir |
| Oturum zinciri | `RefreshSession` | Bir girişten doğan, döndürülen yenileme token'larının zinciri: 12 sa hareketsizlik, en çok 7 gün; çıkış, çalınma belirtisi, rol değişikliği ya da erişim kapatma zinciri iptal eder (spec 0039, ADR-0014) | Olay kaydına yazılmaz; IP ve tarayıcı bilgisi tutulmaz |
| Müşteri | `Customer` | Hafif kart: unvan, iletişim, etiketler | CRM derinliği bilinçli olarak yok |
| Teklif | `Quote` | `TKF-YYYY-NNN`; sürümlü teklif | Revizyon ayrı teklif değildir |
| Revizyon | `QuoteRevision` | Teklifin sürümü (R0, R1, …) | Salt ekleme; son sürüm = geçerli |
| Müşteri kararı | `CustomerDecision` | Müşterinin, teklif bağlantısından bir sürüme verdiği onay ya da red (ad soyad, isteğe bağlı red gerekçesi, zaman; spec 0030) | Teklif durumu değildir, durumu değiştirmez; sürüm başına tek, salt ekleme |
| Kayıp nedeni | `LossReason` | fiyat · rakip · zamanlama · diğer | Kazanma oranının girdisi |
| Teklif Hattı | `Pipeline` | Açık tekliflerin toplamı ve yaşı | |
| İş (sözleşme) | `Job` | `İŞ-NNN`; kazanılan teklifin ya da doğrudan sözleşmenin karşılığı. Teklifsiz (doğrudan sözleşme) işin kaynak teklifi yoktur; konusu ve sözleşme tarihi vardır (spec 0036) | Teklif değildir |
| Dağıtım şablonu | `AllocationTemplate` | tek seferlik · N eşit taksit (2–12) · aylık tekrarlı (bitişli 2–24 ay; spec 0032) · süresiz aylık tekrarlı (kayan 12 aylık plan; spec 0033) · elle (1–24 satır, toplam tam eşit; spec 0032) | Süresiz iş bir son ay seçilerek sonlandırılır (spec 0034): sonraki tahsil edilmemiş satırlar silinir, plan uzamaz |
| Gelir Planı Satırı | `RevenueLine` | İşin bir döneme düşen planlı tutarı | |
| Tahsilat | `Collection` | Satırın TAHSİL EDİLDİ işaretlenmesi (tarih + not) | Fatura değildir |
| Geciken tahsilat | `Overdue` | BEKLİYOR + dönemi geçmiş satır | **Saklanan bir durum değildir** |
| Gider | `Expense` | Tarih, kategori, tutar (kuruşlu), isteğe bağlı açıklama; ayı tarihten gelir; tekrarlı bir kuraldan gelebilir (spec 0019) | Kategoriler kurum tanımlı (`ExpenseCategory`; dört varsayılan); salt ekleme değildir, izi olay kaydındadır |
| Tekrar kuralı | `ExpenseRecurrence` | Aylık tekrar: kategori, tutar, açıklama, ayın günü, başlangıç ve isteğe bağlı bitiş ayı | Sonraki aylar için **öneri** üretir; öneri saklanmaz |
| Dönem | `Period` | Takvim ayı, `YYYY-AA` | Gün değil, ay |
| Hedef | `Target` | Dönem (ay) × metrik; v1 metriği: tahsil edilen gelir | |
| Gerçekleşme | `Actual` | Dönemde tahsil edilen tutar (nakit esası) | Elle girilmez |
| Karne | `Scorecard` | Hesaplanan görünüm: hedef vs gerçekleşme, açık hat, gelir−gider, geciken tahsilat, projeksiyon | **Varlık değildir, tablo yoktur** |
| Haftalık özet | `WeeklySummary` | Her pazartesi 08:00'de (kurum saati) özeti açık kullanıcılara giden karne e-postası: dört kahraman sayı, geçen hafta, en eski 5 geciken (spec 0038) | Karneyle aynı hesap; içerik saklanmaz |
| Özet tercihi | `WeeklySummaryPreference` | Kullanıcının özeti alıp almadığı; varsayılan Sahip açık, diğer roller kapalı; Ayarlar'dan ya da e-postadaki bağlantıdan (yalnız kapatma) | Olay kaydına yazılmaz |
| Kazanma oranı | `WinRate` | Kazanılan / sonuçlanan teklifler | |
| Olay kaydı | `EventLog` | Teklif oluşturma, durum geçişi, revizyon açma ve gönderme, kazanma (iş numarası, şablon, satır sayısıyla — aylık tekrarlıda ay sayısı; spec 0032), tahsilat ve satır bölme (spec 0012), tahsilatı geri alma (spec 0013; gerekçe olayda değil geri alma kaydında), hedef değişikliği, gider ekleme/değiştirme/silme ve tekrar kuralı ekleme/değiştirme/bitirme (spec 0019; açıklama olayda yok), Excel'den müşteri ve açık teklif aktarımı (spec 0021, 0022; yalnız sayı, dosya adı ve hücre içeriği yok — aktarılan her teklifin kendi oluşturma ve gönderim olayları ayrıca yazılır), Excel'den gider aktarımı (spec 0023; yalnız sayı — aktarılan her giderin kendi "gider eklendi" olayı, geçmiş ay işaretiyle, ayrıca yazılır), kullanıcı yönetimi (spec 0024: davet, bağlantı yenileme ve geri alma, kabul, rol değişikliği eski → yeni, erişimi kapatma/açma; e-posta, ad ve bağlantı yok), müşteri teklif bağlantısı oluşturma, yenileme ve geri alma (spec 0029; teklif ve sürüm, bağlantı yok; müşteri açılışı yazılmaz), müşteri kararı (spec 0030; teklif, sürüm, onay/red — ad soyad ve gerekçe yok, kullanıcısız), iş tamamlama ve iptal (spec 0031; iş no, eski → yeni durum, iptalde düşen satır sayısı ve tutarı — gerekçe yok), geçmiş ay düzeltmesi; süresiz planın aylık uzatması olay yazmaz (spec 0033); süresiz işin sonlandırılması (spec 0034; iş no, son ay, silinen satır sayısı ve tutarı); teklifsiz iş açılışı (spec 0036; iş no, şablon, satır sayısı — konu, tutar ve müşteri yok; "geçmiş ay değişti" işareti üretmez) | Salt ekleme |

## Business rules
- **BR-1** Teklif durumları: TASLAK → GÖNDERİLDİ ⇄ REVİZYONDA → KAZANILDI | KAYBEDİLDİ | VAZGEÇİLDİ.
  Bunun dışında geçiş yoktur. KAZANILDI / KAYBEDİLDİ / VAZGEÇİLDİ son durumlardır.
  TASLAK → VAZGEÇİLDİ de geçerlidir (gönderilmemiş, yanlış açılmış teklif; spec 0007). TASLAK →
  KAYBEDİLDİ geçersizdir. KAZANILDI'ya yalnız GÖNDERİLDİ ve REVİZYONDA'dan geçilir (spec 0011);
  TASLAK → KAZANILDI geçersizdir.
- **BR-2** KAYBEDİLDİ'ye geçiş kayıp nedeni (fiyat · rakip · zamanlama · diğer) olmadan yapılamaz.
- **BR-3** Revizyon salt eklemedir: R0, R1, … sırayla artar; eski sürüm silinmez ve değiştirilmez.
  Geçerli tutar son sürümün tutarıdır.
  Geçerli sürüm son **gönderilmiş** sürümdür; REVİZYONDA iken taslak sürüm gönderilene kadar geçerli
  tutarı değiştirmez (spec 0008).
- **BR-4** Teklif KAZANILDI olduğunda iş açılır (sihirbaz dağıtım şablonunu sorar); sözleşme tutarı
  teklifin **geçerli (son gönderilmiş) sürümünün** tutarıdır ve değiştirilemez; **aylık tekrarlı**
  şablonda geçerli tutar aylık bedeldir ve sözleşme tutarı = geçerli tutar × ay sayısıdır (spec 0032); REVİZYONDA'dan
  kazanılırsa gönderilmemiş taslak sürüm "gönderilmedi" kalır (spec 0011). Kazanma, iş ve gelir
  planı satırları tek işlemde yazılır. Teklifsiz (doğrudan sözleşme) iş de açılabilir (spec 0036): Sahip, Satış
  ve Finans açar; müşteri, konu (1–200 karakter), sözleşme tarihi (bugünden ileri ve 24 aydan eski olamaz) ve tutar
  girilir; tutar teklifin geçerli tutarının yerini tutar (aylık tekrarlıda aylık bedel); **sözleşme tarihi kazanma
  tarihinin rolünü** her kuralda üstlenir (başlangıç dönemi ve elle dönemler sözleşme ayına göre, tahsilat alt sınırı).
  İş, satırlar ve olay tek işlemde yazılır; teklifsiz iş kazanma oranına ve Teklif Hattı'na girmez.
- **BR-5** İş durumları: AKTİF → TAMAMLANDI | İPTAL; ikisi de son durumdur, geri alınmaz (spec 0031). Geçişi
  Sahip ve Finans yapar; teklif panelindeki İş bölümünden ya da İş ve Gelir Planı'ndaki iş panelinden — teklifsiz iş
  de aynı kurallarla tamamlanır, iptal edilir ve sonlandırılır (spec 0037).
  TAMAMLANDI'ya yalnız tüm satırları TAHSİL EDİLDİ olan iş elle geçer; iş kendiliğinden
  tamamlanmaz. İPTAL gerekçe ister (en çok 500 karakter; işin kaydında bir kez saklanır, olay kaydına girmez).
  Kapanış tarihi işlem günüdür. Kapalı işin satırlarında tahsilat ve tahsilatı geri alma yapılmaz; teklif
  KAZANILDI kalır.
  Süresiz aylık tekrarlı iş (spec 0033) TAMAMLANDI yapılamaz; Sahip ve Finans onu bir **son ay** seçerek
  **sonlandırır** (spec 0034): son ay en erken başlangıç dönemi ile tahsilat geçmişi olan (tahsil edilmiş ya da
  tahsilatı geri alınmış) son satırın döneminin büyüğü, en geç bu ay + 11; sonraki tahsil edilmemiş satırlar
  silinir ve sözleşme tutarı aynı işlemde düşer (BR-6); iş AKTİF kalır, artık uzamaz ve kalan satırlar tahsil
  edilince 0031 kuralıyla tamamlanabilir. Sonlandırma geri alınmaz, gerekçe istemez, gerçekleşmeyi değiştirmez.
- **BR-6** Bir işin gelir planı satırlarının toplamı her zaman sözleşme tutarına eşittir. Eşit
  taksitte bölünemeyen kuruş farkı **son taksite** eklenir. Süresiz aylık tekrarlı işte sözleşme tutarı
  o ana kadar planlanan satırların toplamıdır ve plan uzadıkça aynı işlemde artar (spec 0033).
- **BR-7** Satır durumları: BEKLİYOR → TAHSİL EDİLDİ. GECİKTİ ayrı durum değildir:
  BEKLİYOR ve dönemi kurumun saat dilimine göre geçmiş satır GECİKTİ **hesaplanır**, saklanmaz.
  Gecikme gün sayısı dönemin son gününden bugüne geçen gündür ("GECİKTİ · 9 g": 2026-11 dönemli
  satır 9 Aralık'ta); dönemi bu ay olan satır gecikmiş değildir (spec 0012).
  TAHSİL EDİLDİ → BEKLİYOR yalnız gerekçeli **tahsilatı geri alma** ile olur (Sahip, Finans; spec
  0013): tutar ve dönem değişmez, tahsilat bilgileri satırdan kalkar; bölünmüş satırlar yeniden
  birleşmez.
  İptal edilmiş işin tahsil edilmemiş satırı İPTAL görünür (hesaplanır, saklanmaz; GECİKTİ hesaplanmaz);
  satırın tutarı, dönemi ve saklanan durumu değişmez (spec 0031).
- **BR-8** **Kısmi tahsilat satırı böler:** tahsil edilen kısım TAHSİL EDİLDİ olur, kalan kısım
  aynı dönemde BEKLİYOR yeni bir satıra geçer; toplam değişmez (BR-6); bölme EventLog'a yazılır.
  Tahsil edilen tutar 0,01 ile satır tutarı arasındadır (eşitse tam tahsilat, bölme yok); tahsilat
  tarihi işin kazanma tarihi (teklifsiz işte sözleşme tarihi; spec 0036) ile bugün arasındadır. Tahsilatı Sahip ve Finans girer (spec 0012).
- **BR-9** Gerçekleşme **nakit esasıdır**: bir dönemin gerçekleşmesi o dönemde tahsil edilen
  tutardır — satırın dönemine değil, **tahsilat tarihinin ayına** yazılır (geç ve erken ödeme;
  spec 0012). Elle gerçekleşme girişi yoktur. Geçmiş bir aya tarihlenen tahsilat EventLog'da geçmiş
  ay düzeltmesi olarak işaretlenir (BR-12).
- **BR-10** Hedefler aylıktır. Çeyrek ve yıl hedefi ay hedeflerinin toplamıdır (roll-up). Elle
  çeyrek hedefi girilebilir; ay toplamından farkı uyarıyla gösterilir. Yıl hedefi her zaman 12 ay
  hedefinin toplamıdır; elle çeyrek hedefi yılı etkilemez; hedefi olmayan ay toplama girmez. Hedef
  pozitif, kuruşsuz bir tutardır; hedefi yalnız Sahip koyar (spec 0015).
- **BR-11** Her hedef değişikliği sürüm tarihçesine yazılır (kim, ne zaman, eski değer) — "hedefi
  küçültüp tutturma" görünür olur. Hedef ekranında geçen yılın gerçekleşmesi yanında gösterilir.
  Tarihçe ay hedefi ve elle çeyrek hedefi için ayrı tutulur (konuldu · değişti · kaldırıldı); gerekçe
  ya da serbest metin tutmaz (spec 0015).
- **BR-12** Ay kapanışı v1'de **kilitlenmez**. Geçmiş döneme yapılan her düzeltme EventLog'a
  yazılır ve karnede o dönem için "geçmiş ay değişti" işareti görünür. Tahsilat ve tahsilatı geri
  almada "geçmiş ay" satırın dönemine değil **tahsilat tarihinin ayına** bakar (spec 0012, 0013).
  Hedef değişikliğinde geçmiş ay: ay hedefinde dönem, elle çeyrek hedefinde çeyreğin son ayı bu aydan
  önce (spec 0015). Giderde geçmiş ay: giderin eski ya da yeni tarihinin ayı bu aydan önce (ekleme,
  değiştirme, silme, geçmiş ayın önerisini onaylama; spec 0019).
- **BR-13** Tekrarlı gider gelecek aylara projeksiyon üretir; ay içinde tekrarlı giderler otomatik
  önerilir, tek tıkla onaylanır. Öneri: bu ay ya da geçmiş bir ay için, o ayda kuraldan gideri olmayan ve
  atlanmamış her aktif kural; gün kuralın günü (ay kısaysa ayın son günü); gelecek ayda öneri yoktur;
  onaylanana kadar toplama girmez. "Bu ay atla" o ayı bir daha önermez; kuraldan gelen gider silinirse
  o ayın önerisi geri gelir. Kural değişikliği yalnız onaylanmamış önerilere uygulanır; kural silinmez,
  bitirilir (spec 0019).
- **BR-14** Projeksiyon ufku en fazla **12 ay** ileridir ve sözleşme bitişini geçmez; süresiz aylık
  sözleşmelerde 12 ay. Karne ekranı ileri 3 ayı gösterir. AKTİF süresiz işin planı kurumun saat dilimine
  göre bu ayın 11 ay sonrasına kadar her ayı kapsar; ay değişince eksik aylar tam bedelli BEKLİYOR
  satırlarla kendiliğinden eklenir (uzatma: sistem eylemi, kullanıcıya atfedilmez, olay kaydı ve "geçmiş
  ay değişti" işareti üretmez; kapalı ya da sonlandırılmış işte yapılmaz — spec 0033, 0034).
- **BR-15** Tutarlar tek para birimindedir (kurum ayarı) ve **KDV hariç** yönetim rakamlarıdır;
  varsayılan gösterim kuruşsuz, bin ayraçlıdır. Resmi kayıtla mutabakat muhasebe programındadır.
  Kuruşlu tutarların kuruşsuz gösterildiği toplamlarda (gerçekleşme ayı, çeyreği, yılı) toplam,
  kuruşlu tutarların toplamının yuvarlamasıdır (`AwayFromZero`); gösterilen ay tutarlarının toplamıyla
  ±₺1 fark olabilir (spec 0015).
- **BR-16** Kimlikler: teklif `TKF-YYYY-NNN`, iş `İŞ-NNN`; kurum başına sayaçla üretilir, kurum
  içinde benzersizdir.
- **BR-17** Karne açılış ekranıdır. Dört kahraman sayı: hedef→gerçekleşme (ilerleme çubuklu), açık
  teklif hattı, bu ay gelir−gider, geciken tahsilat; altında 6 aylık hedef/gerçekleşme grafiği ve
  ileri 3 ay projeksiyonu. Hedef kartı **bu ayın** ay hedefi içindir (elle çeyrek hedefi etkilemez);
  oran aşağı yuvarlanır. Gelir nakit esasıdır (bu ayın gerçekleşmesi); gelir − gider kartında gider,
  tarihi bu ayda olan girilmiş giderlerin toplamıdır (öneriler girmez; gider yoksa ₺0), net negatif
  olabilir. Karne bu ayın gider dağılımını Giderler ekranının kategori özetiyle aynı hesapla gösterir.
  Projeksiyon ay hedefi, planlı gelir (dönemi o ay olan BEKLİYOR satırlar) ve planlı giderdir: o aya
  girilmiş giderler + o ay etkin, o ay için gideri olmayan ve atlanmamış tekrar kurallarının tutarı
  (BR-13); net = planlı gelir − planlı gider. Grafikteki "geçmiş ay değişti" işareti geçmiş ay
  düzeltmesi işaretli tahsilat, tahsilatı geri alma, ay hedefi değişikliği ve gider ekleme, değiştirme,
  silme olaylarından gelir (ay: tahsilat tarihinin ayı, hedefin dönemi ya da giderin ayı —
  değiştirmede eski ve yeni ay, yalnız olayın oluştuğu aydan öncekiler; spec 0016, 0020). İptal edilmiş işin
  tahsil edilmemiş satırları geciken tahsilata, bekleyen toplamına ve projeksiyonun planlı gelirine girmez;
  iptal gerçekleşmeyi değiştirmediği için "geçmiş ay değişti" işareti üretmez (spec 0031).

## Key domain invariants
1. Gerçekleşme yalnız tahsilattan oluşur; hiçbir ekran veya uç nokta onu elle yazamaz (BR-9).
2. Bir işin satır toplamı = sözleşme tutarı, her an (BR-6, BR-8); süresiz işte plan uzarken de (spec 0033).
3. Revizyon, EventLog ve hedef tarihçesi salt eklemedir: güncelleme ve silme yoktur.
   Tahsilat geri alma kaydı (gerekçe, geri alınan not; spec 0013), hedef tarihçesi (spec 0015) ve müşteri
   kararı (spec 0030) de aynı kuralla salt eklemedir. Bu kayıtların hepsi üç katmanda korunur: domain'de değiştirme metodu yok,
   kayıt anında koruyucu, veritabanında UPDATE, DELETE ve TRUNCATE'i reddeden tetikleyici
   (spec 0007, 0018). Tek istisna kurum silme yoludur (KVKK; ADR-0007, spec 0018):
   `purge_organization` yalnız silinen kurumun satırlarına, yalnız kendi işlemi süresince DELETE
   izni açar; UPDATE ve TRUNCATE orada da reddedilir. Her kurum silme kurumun dışında kalan
   silme kaydına (kurum kimliği, zaman, istek anahtarı; kişisel veri yok) yazılır; silme kaydı da
   aynı kuralla salt eklemedir. Bu kapı bir niyet işaretidir, güvenlik sınırı değildir (ADR-0007).
   Yeni bir salt ekleme kaydı aynı kapıyı almalıdır.
   Revizyonda salt ekleme **gönderilmiş** sürümler içindir: TASLAK teklifin sürümü (R0) gönderilene
   kadar düzenlenebilir, GÖNDERİLDİ anında donar (spec 0006; 0005 netleştirme kararı).
4. Karne, GECİKTİ ve roll-up'lar hesaplanır; saklanmaz, ayrı tabloda tutulmaz (önbellek ADR ister).
5. Hiçbir kurum, başka bir kurumun verisini göremez veya değiştiremez.

## Sensitive areas
1. **Kiracı izolasyonu** — kurumlar arası sızıntı ürünü bitirir. Kiracı filtresi merkezi uygulanır
   (EF Core global query filter); `OrganizationId` yalnız oturumdan (JWT) gelir; her uç nokta için
   "başka kurumun verisine erişilemez" testi zorunludur. Bkz. `docs/security.md`.
2. **Para hesapları** — `decimal`/`numeric(18,2)`, `float` yasak; dağıtım farkı son taksite (BR-6);
   yuvarlama `AwayFromZero` (`docs/conventions.md`).
3. **Salt ekleme kayıtları** — QuoteRevision, EventLog, tahsilat geri alma kaydı (spec 0013), hedef
   tarihçesi, kurum silme kaydı (spec 0018) ve müşteri kararı (spec 0030); tek silme istisnası ADR-0007'deki kurum silme yolu
   (invariant 3).
4. **Yetki ve roller** — görüntüleyici hiçbir şey değiştiremez; rol kontrolü sunucuda. Süresiz planın
   uzatılması bir sistem eylemidir ve okuyan kullanıcının rolünden bağımsızdır (spec 0033, ADR-0011).
5. **Excel içe aktarım** — güvenilmeyen girdi; boyut/satır sınırı, doğrulama, formül enjeksiyonu
   önlemi; doğrulamadan geçmeyen veri yazılmaz, aktarım hep-ya-hiç.
6. **Kişisel veri (KVKK)** — kullanıcı e-postaları, müşteri iletişim bilgileri; loglara yazılmaz,
   haftalık özet yalnız kurumun etkin ve özeti açık kullanıcısına, tek alıcılı (spec 0038); gönderim kaydı adres ve
   içerik tutmaz. Bkz. `docs/security.md`.
7. **Hesaplanan değerler** — karne toplamları, GECİKTİ, roll-up (invariant 4).

## Deferred decisions
Bootstrap'ta ertelenen alan soruları `specs/backlog.md`'dedir (B-1…B-3): gelir dışı hedef
metrikleri, fiyatlandırma, KDV dahil (brüt) gösterim. Tahakkuk (hak ediş) esası v1'de yoktur;
pilot talebi gelirse yeniden açılır.
