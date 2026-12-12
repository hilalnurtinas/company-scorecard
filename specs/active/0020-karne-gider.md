# Spec 0020 — Karnede gider tarafı (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0020-plan.md`
- Self-critique: done
- Source: spec 0019 bölme kararı (Giderler ekranı ve karnedeki gider tarafı ayrıldı; hilalnurtinas,
  önceden onay, 2026-12-12); BR-13, BR-17 ("gider tarafı Giderler gelene kadar —")
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0020/index.html (bu taslağın
  commit'i). Sekmeler: `#karne-dolu` (gider gelirden fazla), `#karne-gider-yok`, `#karne-bos`.
- Supersedes: 0016/AC-4 (gelir − gider kartı "—"), 0016/AC-6 (geçmiş ay işaretinin olay kümesi),
  0016/AC-7 (projeksiyon yalnız planlı gelir)

## Intent
Giderler artık sistemde (spec 0019). Karne, açılış ekranı olarak "bu ay ne kazandık, ne harcadık"
sorusunu da cevaplasın: gelir − gider kartı gerçek değeri gösterir, karnede bu ayın gider dağılımı
görünür, ileri 3 ay projeksiyonu tekrarlı giderleri de hesaba katar (BR-13). Geçmiş aya yapılan gider
düzeltmesi de grafikteki "geçmiş ay değişti" işaretine girer (BR-12).

## Changed behavior
- [ ] CB-1 — **Gelir − gider kartı:** değer bu ayın geliri (bu ayın gerçekleşmesi, nakit esası) eksi bu
  ayın giderleri (tarihi bu ayda olan, onaylanmış giderlerin toplamı; öneriler girmez). Altında
  "Gelir ₺135 B · Gider ₺478 B". Sonuç negatifse değer tehlike rengindedir ve eksi işaretiyle yazılır
  (`−₺343 B`); sıfırsa `₺0`. Bu ay gider yoksa gider `₺0` sayılır ve değer gelire eşittir; kartın altında
  "Bu ay gider girilmedi." yazar. Tutarlar kahraman kart kısaltmasıyla (0016 Req 6).
- [ ] CB-2 — **Gider dağılımı:** karnede "Gider dağılımı · <Ay>" kutusu bu ayın giderlerini kategoriye göre
  gösterir: kategori, tam tutar (kuruşsuz), pay (aşağı yuvarlanır); tutara göre büyükten küçüğe — Giderler
  ekranının kategori özetiyle aynı değerler (0019 Req 3). Bu ay gider yoksa "Bu ay gider yok." ve
  "Giderlere git" bağlantısı (Giderler ekranı, bu ay).
- [ ] CB-3 — **Projeksiyon:** ileri 3 ay tablosuna **Planlı gider** ve **Net** sütunları eklenir. Planlı
  gider, o aya tarihli girilmiş giderler ile o ay için gideri olmayan ve atlanmamış her etkin tekrar
  kuralının tutarının toplamıdır; Net = planlı gelir − planlı gider (negatifse eksi işaretli). Hedef ve
  Fark sütunları planlı gelire göre değişmeden kalır. Tablonun altındaki not: "Planlı gelir: dönemi o ay
  olan, henüz tahsil edilmemiş gelir planı satırları. Planlı gider: o aya girilmiş giderler ve tekrarlı
  giderler."
- [ ] CB-4 — **Geçmiş ay işareti:** geçmiş ay düzeltmesi olarak işaretlenmiş gider olayları (ekleme,
  değiştirme, silme, geçmiş ayın önerisini onaylama; 0019 Req 9) da grafikteki ayın işaretine girer. Ay,
  giderin ayıdır; değiştirmede eski ve yeni ay (hangisi grafikte ve geçmişteyse). Grafiğin altındaki not:
  "<Ay>: geçmiş ay düzeltmesi yapıldı (tahsilat, hedef ya da gider). Ayrıntı olay kaydında."
- [ ] CB-6 — **Düzen:** grafik, projeksiyon ve gider dağılımı kutuları masaüstünde tam genişlikte alt alta
  dizilir (projeksiyon altı sütunla yan kutuya sığmaz; mockup 0020).
- [ ] CB-5 — `docs/domain.md` BR-17 güncellenir: gelir − gider gerçek değerdir, projeksiyon tekrarlı giderleri
  içerir, gider düzeltmesi geçmiş ay işaretine girer.

## Preserved behavior
- [ ] PB-1 — Hedef → gerçekleşme, açık teklif hattı ve geciken tahsilat kartları, son 6 ay grafiğinin hedef ve
  gerçekleşme değerleri ve projeksiyonun Hedef, Planlı gelir ve Fark sütunları bugünkü gibidir (0016
  AC-1, AC-2, AC-3, AC-5, AC-7'nin gelir kısmı).
- [ ] PB-2 — Karne salt okunurdur, hiçbir kayıt yazmaz; dört rol aynı değerleri görür; başka kurumun
  giderleri hiçbir karne değerine girmez; oturumsuz istek reddedilir; 0016'daki hacme 500 gider ve 50
  tekrar kuralı eklenince yanıt < 2 sn (0016 AC-11).
- [ ] PB-3 — Boş, yükleniyor ve hata durumları ile mobil 390×844 düzeni (kartlar 2×2, kutular alt alta,
  yatay kaydırma yok) bugünkü gibidir (0016 AC-8, AC-10). Boş karne ölçütü değişmez (teklif, iş ve hedef
  yok).
- [ ] PB-4 — Giderler ekranı (spec 0019) davranışı değişmez.

## Öz-eleştiri kararları (hilalnurtinas, önceden onay, 2026-12-12)
- Eksi işareti tipografik eksi (`−`, U+2212) — mockup 0020; tutar biçimi 0016 Req 6 kısaltmasıyla.
- Planlı giderde tekrar kuralı yalnız o ayda etkinse (başlangıç ≤ ay ≤ bitiş), o ay için kuraldan gideri
  yoksa ve o ay atlanmamışsa sayılır; giderin tutarı kuralın güncel tutarıdır (0019 Req 8).
- Gider dağılımı Giderler ekranındaki kategori özetiyle aynı hesaptır (tek kaynak: domain `ExpenseSummary`).
- Geçmiş ay işaretinde değiştirilen giderin eski ve yeni ayı ayrı ayrı değerlendirilir.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).

## Out of scope
- Gider grafiği (son 6 ay gider çubukları), bütçe ve gider hedefi.
- Tahakkuk esası; KDV.
- Haftalık e-posta özetinde gider.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
