# Spec 0018 — Kurum silme kapısı: salt ekleme tetikleyicileri ve silme fonksiyonu (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0018-plan.md`
- Self-critique: done
- Source: `specs/backlog.md` B-19 (spec 0007, review round 1) — karar: ADR-0007
  (`docs/decisions/0007-kurum-silme-yolu.md`)
- Design: none — no user interface
- Supersedes: none — 0013 ve 0015'te `collection_reversals` ve `target_changes` için veritabanında
  açık bırakılan DELETE bir plan kararıydı (0013 ve 0015 plan R3), kabul kriteri değildi; bu
  kriterler ("tarihçe değiştirilemez ve silinemez", 0015 AC-5) daralmaz, güçlenir.

## Intent
Bir kurumun verisi bugün silinemiyor: teklif sürümleri ve olay kaydını koruyan veritabanı kuralları
kurum silinirken de silmeyi reddediyor. Öte yandan tahsilat geri alma kayıtları ve hedef tarihçesi,
bu tıkanma yüzünden veritabanında her silmeye açık bırakıldı. Bu değişiklik ADR-0007'yi uygular:
kurum silme tek ve dar bir veritabanı yolundan mümkün olur, bu yolun dışında dört salt ekleme
kaydının hiçbiri silinemez, her silme kurumun dışında izlenebilir kalır. Kullanıcıya görünen bir
"kurumu sil" özelliği bu değişikliğin parçası değildir.

## Changed behavior
- [x] CB-1 — Silme yolu bir kurumu bütün verisiyle siler: kurum, kullanıcıları, müşterileri,
  teklifleri ve sürümleri, işleri, gelir planı satırları, tahsilatlar ve geri almaları, hedefler ve
  tarihçesi, olay kaydı. Silmeden sonra o kuruma ait hiçbir satır kalmaz; başka bir kurumun hiçbir
  satırı değişmez (satır sayıları önce ve sonra aynı).
- [x] CB-2 — Silme yolunun dışında dört salt ekleme kaydının (olay kaydı, teklif sürümü, tahsilat
  geri alma kaydı, hedef tarihçesi) her birinde satır silme veritabanında reddedilir; salt ekleme
  kaydı olan bir kurumu doğrudan silmek de (silme yolu kullanılmadan) bu kayıtlar yüzünden
  reddedilir ve hiçbir şey silinmez (salt ekleme kaydı olmayan kurum bugünkü gibi doğrudan
  silinebilir; öz-eleştiri G2). Tahsilat geri alma kaydı ve hedef tarihçesi için bu yenidir.
- [x] CB-3 — Silme yolu yalnız silinen kurumun salt ekleme satırlarına izin verir: A kurumu
  silinirken aynı işlem içinde B kurumunun salt ekleme satırını silme girişimi reddedilir ve
  işlemin tamamı geri alınır (A da silinmez).
- [x] CB-4 — İzin yalnız silme işlemi süresince geçerlidir: işlem bittikten sonra (tamamlansa da
  geri alınsa da) aynı veritabanı oturumunda salt ekleme satırı silme yeniden reddedilir.
- [x] CB-5 — Her kurum silme, kurumun dışında kalan bir silme kaydı bırakır: silinen kurumun
  kimliği, silme zamanı (UTC) ve zorunlu bir istek anahtarı (talep ya da bilet numarası; boş ya da
  yalnız boşluk reddedilir ve hiçbir şey silinmez). Kayıt silmeden sonra okunabilir, kişisel veri
  (e-posta, kişi adı, müşteri iletişim bilgisi) içermez; silme geri alınırsa kayıt da oluşmaz
  (öz-eleştiri G1).
- [x] CB-6 — Silme kaydı da salt eklemedir: UPDATE, DELETE ve TRUNCATE her durumda, silme yolunun
  içinde de reddedilir (öz-eleştiri G4).
- [x] CB-7 — Olmayan ya da daha önce silinmiş bir kurum için silme yolu açık bir hatayla düşer,
  hiçbir satır silinmez ve silme kaydı oluşmaz (öz-eleştiri G3).
- [x] CB-8 — `docs/domain.md` invariant 3 ve hassas alan 3 dört salt ekleme kaydını aynı kuralla
  anlatır: veritabanında UPDATE, DELETE ve TRUNCATE reddedilir; tek istisna ADR-0007'deki kurum
  silme yoludur; silme kaydı aynı kuralla salt eklemedir.

## Preserved behavior
- [x] PB-1 — Dört salt ekleme kaydında UPDATE ve TRUNCATE, silme yolunun içinde de dışında da
  reddedilmeye devam eder; taslak teklif sürümü gönderilene kadar düzenlenebilir (spec 0006), gönderilmiş
  sürüm düzenlenemez (spec 0008).
- [x] PB-2 — Uygulamanın bütün yazma akışları (teklif, revizyon, durum geçişi, kazanma, tahsilat,
  geri alma, hedef) bugünkü gibi çalışır; doğrulama komutunun tam profili yeşildir, hiçbir test
  silinmez, atlanmaz, zayıflatılmaz (0013 ve 0015'in "DELETE reddedilmez" beklentileri bu spec'in
  CB-2'siyle yer değiştirir, gerekçesiyle).
- [x] PB-3 — Kiracı izolasyonu değişmez: silme kaydı hiçbir uç noktada ve hiçbir kurumun kiracı
  bağlamında görünmez; yeni bir uç nokta eklenmez.
- [x] PB-4 — Migration'ların geri alma (Down) korumaları bugünkü gibi çalışır: salt ekleme kaydı
  varken veri kaybettirecek bir geri alma açık mesajla düşer; bu değişikliğin geri alması da silme
  kaydı varken aynı biçimde düşer (öz-eleştiri G5).

## Out of scope
- Kullanıcıya görünen "kurumu sil" özelliği: kimin başlattığı, onay, bekleme süresi, öncesinde
  dışa aktarma, kullanıcıya bildirim — ayrı spec.
- Ayrı, kısıtlı bir veritabanı rolü ya da RLS (ADR-0007 Revisit triggers): kapı bu spec'te niyet
  işaretidir, güvenlik sınırı değildir.
- Kişisel verinin anonimleştirilmesi (ADR-0007, seçenek C).
- Yedeklerden silme ve yedek saklama süresi.
- Büyük kurumda silme süresi kabul kriteri değildir (tek transaction; ADR-0007 Revisit triggers);
  plan örnek bir hacimle ölçer ve risk olarak not eder (öz-eleştiri G6).
- Split: önerilmedi; 12 kriter tek yetenek (silme kapısı) — kapısız silme kaydı ya da kayıtsız kapı yarım ara durum olurdu; kept as one — hilalnurtinas, 2026-12-11.
- Sensitive area: Salt ekleme kayıtları, Kişisel veri (KVKK), Kiracı izolasyonu (`docs/domain.md`,
  hassas alan 3, 6 ve 1).

## Definition of Done
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [x] Spec moved to `specs/done/` (immutable there)
