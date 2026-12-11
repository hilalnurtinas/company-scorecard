# ADR 0007 — Kurum silme yolu: salt ekleme tetikleyicilerinde tek ve dar silme kapısı

- Status: Accepted
- Date: 2026-12-11
- Revised: 2026-12-11 — silme kaydının içeriği ve fonksiyon imzası uygulamayla eşitlendi ("işlemi yapan" yerine istek anahtarı; spec 0018 öz-eleştiri G1, review round 1 L-3); karar değişmedi

## Context
Bir kurum silindiğinde (KVKK silme talebi ya da SaaS sözleşmesinin bitmesi) o kurumun bütün
verisi gitmelidir. Ürün muhasebe programı değildir (alan dokümanı §1): resmi kayıt müşterinin
kendi programındadır, alan dokümanı v1.0 bu veriler için bir saklama yükümlülüğü tanımlamaz. Bu
yüzden sağlayıcı olarak sözleşme sonunda veriyi tutmak için bir gerekçemiz yok, silmek için bir
yükümlülüğümüz var.

Bütün kiracı tabloları `organization_id ... ON DELETE CASCADE` ile kuruma bağlıdır. Salt ekleme
kayıtları ise (`docs/domain.md` invariant 3, hassas alan 3) veritabanında tetikleyicilerle de
korunur (spec 0007 plan R1, "katman c": uygulama dışından gelen yazmaya karşı da). FK CASCADE
silmesi satır tetikleyicisini çalıştırır, bu yüzden iki farklı durum oluştu (B-19, spec 0007
review round 1):

- `event_log` ve `quote_revisions`: tetikleyici her DELETE'i reddeder → **kurum silme bugün
  tamamen tıkalı**.
- `collection_reversals` (spec 0013) ve `target_changes` (spec 0015): kurum silme tıkanmasın diye
  DELETE veritabanında **her zaman açık** bırakıldı; bu iki tabloda veritabanı katmanı yalnız
  UPDATE ve TRUNCATE'i reddeder.

Ek kısıtlar:
- Uygulama veritabanına tek rolle (`scorecard`) bağlanır; RLS yok, kiracı filtresi EF Core'da
  (ADR-0006).
- `quote_revisions.note`, `collection_reversals.note` ve `reason` serbest metindir; kişisel veri
  içerebilir. Bu yüzden "satırı anonimleştir" salt ekleme satırına UPDATE demektir.
- Çok kiracılı tek veritabanı: bir kurumun silinmesi diğer kurumların yazmasını durdurmamalıdır.

## Decision
Kurum silme veritabanında **tek bir yoldan** yapılır: `purge_organization(org_id, istek_anahtarı)` fonksiyonu
aynı transaction içinde `SET LOCAL scorecard.purge_org = '<org_id>'` ayarlar ve kurumu siler
(FK CASCADE). Dört salt ekleme tablosunun (`event_log`, `quote_revisions`,
`collection_reversals`, `target_changes`) tetikleyicileri DELETE'e **yalnız** bu ayar silinen
satırın `organization_id`'sine eşitken izin verir; UPDATE ve TRUNCATE her durumda reddedilmeye
devam eder. Her kurum silme, silinen kurumun dışında kalan bir **silme kaydına** (kurum kimliği,
zaman, istek anahtarı — talep ya da bilet numarası; kişisel veri yok) yazılır, çünkü kurumun kendi olay kaydı onunla birlikte
silinir.

Bu ADR yalnız veritabanı mekanizmasını belirler. "Kurumu sil" özelliği (kimin başlattığı, onay,
bekleme süresi, öncesinde dışa aktarma) ayrı bir spec'tir; uygulaması bu ADR'yi gerçekleyen
migration ve testlerle birlikte o spec'in (ya da ayrı bir mini-spec'in) işidir.

## Consequences
Kazançlar:
- Kurum silme mümkün olur: KVKK silme talebine ve sözleşme sonu silmeye veritabanında bir yol
  vardır.
- Salt ekleme garantisi dört tabloda da veritabanı katmanında geri gelir: 0013 ve 0015'te
  zorunluluktan açık bırakılan DELETE kapanır; `DELETE FROM event_log` gibi elle ya da hatalı bir
  silme bugünkü gibi reddedilir.
- Kapı dardır: tek fonksiyon, tek transaction (`SET LOCAL` transaction bitince düşer), tek kurumun
  satırları. Başka bir kurumun satırı aynı transaction'da da silinemez.
- Silme izlenebilir: ne zaman, hangi istekle (talep ya da bilet numarası; kimin istediği bu numaradan
  izlenir) ve hangi kurumun silindiği kurumun kendisi gittikten sonra da bilinir.

Maliyetler:
- **Güvenlik sınırı değil, niyet işaretidir.** Uygulama tek rolle bağlandığı için veritabanına bu
  rolle erişen biri `SET LOCAL scorecard.purge_org` ayarını kendisi de yapabilir. Kapı kazara ve
  uygulama dışı silmeyi durdurur, kötü niyetli bir veritabanı kullanıcısını durdurmaz. Bunu
  gerçek bir sınıra çevirmek ayrı veritabanı rolü ister (Revisit triggers).
- İki tablonun bugünkü davranışı değişir: `collection_reversals` ve `target_changes`'ta DELETE
  artık reddedilir. 0013 ve 0015'in "DELETE reddedilmez" migration testleri bu kararı uygulayan
  spec'te yeniden yazılır; `docs/domain.md` invariant 3'ün "DELETE kurum silme (FK CASCADE) için
  açıktır" cümlesi aynı spec'te güncellenir. Shipped spec'ler değişmez; o spec onlara
  `Supersedes` ile bağlanır.
- Bir migration dört tetikleyici fonksiyonunu ve fonksiyonu değiştirir; yeni salt ekleme
  tabloları aynı kapıyı almak zorundadır (unutulursa ya kurum silme tıkanır ya da DELETE açık
  kalır).
- Silme tek transaction'dır: büyük bir kurumda uzun sürebilir ve o kurumun satırlarını kilitler
  (diğer kurumlar etkilenmez).
- Silme kaydı yeni bir platform düzeyi tablo demektir: kiracıya ait değildir, kiracı filtresinin
  dışındadır; ADR-0006'daki gibi bu istisna da tek ve isimli tutulmalıdır.

## Alternatives considered
- **B — Dört tabloda da DELETE'i açmak, korumayı uygulamaya bırakmak** (0013 ve 0015'te yapılanın
  genişletilmesi). En basit yoldu ve kurum silme hemen çalışırdı. Kaybetti: hassas alan 3'teki üç
  katmanlı korumanın veritabanı katmanı dört tabloda da kalkardı; uygulama dışından gelen yanlış
  bir DELETE sessizce geçerdi. Bugünkü tutarsızlığı düzeltmek yerine genelleştirirdi.
- **C — Fiziksel silme yerine anonimleştirme** (kişisel veri silinir ya da maskelenir, kurum mezar
  taşı olarak kalır). Tetikleyicilere hiç dokunmazdı. Kaybetti: serbest metin alanlarındaki
  kişisel veri anonimleştirilemez, çünkü bu salt ekleme satırına UPDATE demektir; sözleşmesi biten
  müşterinin iş verisini tutmaya devam ederdik (veri işleyen olarak sözleşme sonu silme
  yükümlülüğüyle çelişir); her sorgu "silinmiş kurumu dışla" koşulu taşırdı.
- **D — Bakım rolüyle tetikleyicileri geçici kapatmak** (`ALTER TABLE … DISABLE TRIGGER`).
  Tetikleyici mantığına dokunmazdı. Kaybetti: `DISABLE TRIGGER` tabloyu ACCESS EXCLUSIVE kilitler,
  silme süresince bütün kurumlar bu tablolara yazamaz; `session_replication_role = replica` ise
  FK cascade'i de durdurur; süper kullanıcı ya da tablo sahibi yetkisi ve uygulama dışı bir
  bakım adımı gerektirir.
- **A'nın yalnız `event_log` ve `quote_revisions`'a uygulanması.** Daha küçük bir değişiklikti ve
  0013/0015'in testlerine dokunmazdı. Kaybetti: `collection_reversals` ve `target_changes`'ta
  DELETE açık kalır, salt ekleme kayıtları arasındaki tutarsızlık sürerdi (hassas alan 3 dört
  tabloyu birlikte sayar).

## Revisit triggers
- Uygulamaya ayrı, kısıtlı bir veritabanı rolü (ya da RLS) gelirse: `purge_organization` ayrı bir
  rolün sahipliğine (`SECURITY DEFINER`) alınır ve uygulama rolünün `scorecard.purge_org`
  ayarlayamaması sağlanır; kapı niyet işaretinden güvenlik sınırına döner.
- Hukuk ya da muhasebe kaynaklı bir saklama yükümlülüğü çıkarsa (ör. tahsilat kayıtlarının
  belli süre tutulması): C ya da "dışa aktar, sonra sil" yeniden değerlendirilir.
- Kurum başına veri hacmi tek transaction'la silmeyi pratik olmaktan çıkarırsa: toplu silme ya da
  kiracıya göre bölümleme.
- Yeni bir salt ekleme tablosu eklenirse: aynı kapıyı alır; sayı artarsa kapının her salt ekleme
  tablosunda olduğunu bir mimari ya da migration testiyle sabitlemek.
