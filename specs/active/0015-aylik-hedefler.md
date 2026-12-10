# Spec 0015 — Aylık hedefler

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0015-plan.md`
- Self-critique: done

## Intent
Şirket sahibi her ay için **tahsil edilen gelir** hedefini koymak ve hedefin yıl içinde nasıl
değiştiğini görmek istiyor. Hedefler aylık girilir; çeyrek ve yıl hedefi ay hedeflerinin
toplamıdır. Çeyrek için isteğe bağlı elle bir hedef girilebilir, ay toplamından farkı uyarıyla
görünür (BR-10). Her hedef değişikliği kim, ne zaman, eski ve yeni değerle tarihçeye eklenir;
böylece "hedefi küçültüp tutturma" görünür olur (BR-11). Hedef ekranında her dönemin yanında bu
yılın ve geçen yılın gerçekleşmesi görünür; gerçekleşme tahsilattan hesaplanır, elle girilmez.

Başarı ölçütleri:
- Sahip bir yılın hedeflerini tek ekranda koyar ve düzenler; toplamlar kendiliğinden güncellenir.
- Bir hedefin her değişikliği — özellikle geçmiş bir ayınki — tarihçede görünür ve silinemez.
- "Hedefin neresindeyiz" sorusu, hedef ile gerçekleşme yan yana okunarak Excel'siz cevaplanır.

Bilinçli olarak yapılmayanlar: karne ekranı ve hedef→gerçekleşme kartı (sonraki spec), gelir dışı
hedef metrikleri (B-1), hedeflerin Excel'den içe aktarılması, toplu dağıtım ("yıllık hedefi 12
aya böl"), hedef değişikliğinde gerekçe.

## Requirements
1. **Hedefler ekranı** açılır: yan menüdeki "Hedefler" artık "yakında" değildir ve tüm rollere
   açıktır. Ekranın üstünde **yıl seçici** vardır: geçen yıl, bu yıl (varsayılan) ve gelecek yıl
   (kurumun saat dilimine göre). Başka bir yıl seçilemez; istenirse sunucu reddeder.
2. **Hedef tablosu**, seçili yılın 12 ayını ve her üç ayın ardından o çeyreğin satırını, en altta
   yıl satırını gösterir. Sütunlar: **Hedef**, **Gerçekleşme <bu yıl>**, **Gerçekleşme <geçen
   yıl>** (seçili yıl ve bir önceki yıl). Tutarlar kuruşsuz tam tutardır (`₺450.000`, BR-15);
   hedefi olmayan dönem "—" gösterir. Dönem "Kasım 2026", "4. Çeyrek", "2026 yılı" biçimindedir.
3. **Roll-up** (BR-10, değişmez 4): çeyrek hedefi, elle çeyrek hedefi yoksa o çeyreğin ay
   hedeflerinin toplamıdır; yıl hedefi her zaman 12 ay hedefinin toplamıdır (elle çeyrek
   hedefleri yılı etkilemez). Hedefi olmayan ay toplama girmez; hiçbir ayında hedef olmayan
   çeyreğin ya da yılın hedefi "—"dir. Toplamlar hesaplanır, saklanmaz.
4. **Elle çeyrek hedefi** (isteğe bağlı): girildiyse çeyrek satırının hedefi bu değerdir ve
   altında "Elle · ay toplamı ₺1.200.000 (₺100.000 düşük)" yazar; ay toplamı daha yüksekse
   "yüksek", eşitse fark yazılmaz; çeyreğin hiçbir ayında hedef yoksa "Elle · ay hedefi yok" yazar.
   Elle hedef kaldırılınca çeyrek hedefi yeniden ay toplamıdır.
5. **Gerçekleşme** (BR-9, nakit esası): bir ayın gerçekleşmesi, tahsilat tarihi o ayda olan
   geçerli (geri alınmamış; spec 0013) tahsilatların toplamıdır. Seçili yılın sütununda bu aydan
   sonraki aylar "—" gösterir (gelecek yıl seçiliyse tümü); diğer aylar tutarı (yoksa ₺0)
   gösterir. Bir önceki yılın sütunu her ay için tutarı (yoksa ₺0) gösterir. Çeyrek ve yıl satırları gösterilen ayların toplamıdır.
   Gerçekleşme elle girilmez; bu ekran onu yazamaz.
6. **Hedef paneli:** bir ay ya da çeyrek satırı seçilince yan panel açılır: dönem, bu yılın ve
   geçen yılın gerçekleşmesi, mevcut hedef (çeyrekte ayrıca "Ay hedefleri toplamı" ve fark
   uyarısı: "Ay hedefleri toplamı ₺1.200.000; elle girilen çeyrek hedefinden ₺100.000 düşük.")
   ve dönemin **Tarihçe**si. Yıl satırı seçilemez.
7. **Hedef koyma, değiştirme, kaldırma** (yalnız Sahip): panelde hedef alanı, "Kaydet" ve —
   hedef varsa — "Hedefi kaldır" (çeyrekte "Elle hedefi kaldır"). Hedef **pozitif, kuruşsuz** bir
   TL tutarıdır, en çok ₺999.999.999.999; tr-TR yazılır, bin ayracı isteğe bağlıdır (`450.000`
   ya da `450000`). Kuruş, 0, negatif, sayı olmayan değer ve üst sınırı aşan değer alan
   yanındaki mesajla reddedilir ("Hedef 0'dan büyük, kuruşsuz bir tutar olmalı.", "Hedef en
   fazla ₺999.999.999.999 olabilir."); boş alanla "Kaydet" de aynı ilk mesajı verir (kaldırmak
   için "Hedefi kaldır" kullanılır). Aynı değerle "Kaydet" değişiklik sayılmaz, tarihçeye
   yazılmaz. "Hedefi kaldır" onay istemez: kaldırma tarihçeye yazılır, hedef yeniden konabilir.
8. **Tarihçe** (BR-11, salt ekleme — değişmez 3): her hedef koyma, değiştirme ve kaldırma; ay ve
   elle çeyrek hedefi için ayrı ayrı, oluş sırasıyla yazılır: dönem, eski değer, yeni değer, kim,
   ne zaman. Panelde "Hedef konuldu · ₺450.000", "₺450.000 → ₺400.000", "Hedef kaldırıldı ·
   ₺400.000 idi" (çeyrekte "Elle çeyrek hedefi …") olarak okunur. Tarihçe güncellenemez ve
   silinemez; gerekçe ya da serbest metin tutmaz.
9. **Geçmiş ay düzeltmesi** (BR-12): dönemi bu aydan önce olan bir ayın — çeyrekte son ayı bu
   aydan önce olan çeyreğin — hedefi değişirse değişiklik **geçmiş ay düzeltmesi** olarak
   işaretlenir: panel kaydetmeden önce uyarır ("Geçmiş bir ayın hedefini değiştiriyorsunuz.
   Değişiklik geçmiş ay düzeltmesi olarak kaydedilir ve tarihçede görünür."), tarihçe satırı
   "Geçmiş ay düzeltmesi" etiketini taşır. "Bu ay" kurumun saat dilimine göredir.
10. **Olay kaydı:** her hedef değişikliği ayrıca olay kaydına "Hedef değişti" olarak yazılır
    (dönem, eski ve yeni değer, ay/çeyrek, geçmiş ay işareti); karnedeki "geçmiş ay değişti"
    işareti karne spec'inindir.
11. **Hep-ya-hiç ve eşzamanlılık:** hedef, tarihçe satırı ve olay tek işlemde yazılır; biri
    yazılamazsa hiçbiri yazılmaz. Aynı dönemin hedefine eşzamanlı iki değişiklikten yalnız biri
    uygulanır; diğerine "Bu hedef siz düzenlerken değişti. Hedef kaydedilmedi." ve "Hedefi
    yeniden aç" gösterilir, hiçbir şey yazılmaz.
12. **Yetki ve izolasyon:** Finans, Satış ve Görüntüleyici ekranı, panelleri ve tarihçeyi görür;
    hedef alanı ve düğmeler gösterilmez ("Hedefleri yalnız şirket sahibi değiştirebilir."), sunucu
    bu rollerin değişiklik isteğini reddeder. Kullanıcı yalnız kendi kurumunun hedeflerini görür
    ve değiştirir; gerçekleşme yalnız kendi kurumunun tahsilatlarıdır. Oturumsuz istek reddedilir.

## User experience
- Flow: yan menü "Hedefler" → yıl seçici (varsayılan bu yıl) → hedef tablosu → ay ya da çeyrek
  satırı seç (Tab + Enter) → yan panel → hedefi yaz → "Kaydet" (ya da "Hedefi kaldır") → panelde
  "Hedef kaydedildi.", tablo ve toplamlar yenilenir, tarihçeye satır eklenir.
- States:
  - Ekran: yükleniyor (iskelet) · hata ("Hedefler yüklenemedi.", "Yeniden dene") · seçili yılda hiç
    hedef yok (tablo "—" ile, üstünde "2026 için henüz hedef yok. Bir ay seçip hedef
    koyabilirsiniz.") · dolu (elle çeyrek hedefi ve fark notu dahil).
  - Panel: ay hedefi (Sahip) · geçmiş ay (uyarı + "Geçmiş ay düzeltmesi" etiketli tarihçe) · elle
    çeyrek hedefi (fark uyarısı) · doğrulama hatası · kaydediliyor ("Kaydediliyor…", alan ve
    düğmeler kapalı) · hata ("Hedef kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin.";
    girilen değer korunur) · çakışma (Req 11) · başarı ("Hedef kaydedildi.") · salt okunur rol ·
    tarihçesi boş dönem ("Bu dönemin hedefi hiç değişmedi.").
- Design reference: Mockup: yayımlanmadı (insan kararı) · kaynak:
  docs/design/mockups/0015/index.html @28144ed (ilk onay @d32e23a; R-08 aşağıda). Sekmeler:
  `#hedefler-dolu`, `#hedefler-yukleniyor`, `#hedefler-hata`, `#hedefler-bos`, `#hedef-ay`,
  `#hedef-ay-gecmis-ay`, `#hedef-ceyrek`, `#hedef-dogrulama-hatasi`, `#hedef-kaydediliyor`,
  `#hedef-hatasi`, `#hedef-cakisma`, `#hedef-basari`, `#hedef-ay-bos`, `#hedef-salt-okunur-rol`.
- Accessibility: tablo başlıklı (`caption`, `th scope`); ay ve çeyrek satırları klavyeyle seçilir;
  panel açılınca odak panel başlığına, Sahip için hedef alanına gider; Esc paneli kapatır, odak
  seçili satıra döner; hata `aria-invalid` + `aria-describedby`; "Hedef kaydedildi." ve fark notu
  `aria-live="polite"`; geçmiş ay uyarısı metin taşır (renk tek başına anlam taşımaz); kontrast
  ≥ 4.5:1. Giriş ekranı masaüstüdür (v1).

## Constraints & out of scope
- Sensitive area: Para hesapları, Salt ekleme kayıtları, Yetki ve roller, Kiracı izolasyonu,
  Hesaplanan değerler (`docs/domain.md`, hassas alan 1, 2, 3, 4, 7).
- Para: `decimal`/`numeric(18,2)`, `float` yasak; hedef kuruşsuz saklanır ve gösterilir.
- Roll-up'lar ve gerçekleşme hesaplanır; saklanmaz, ayrı tabloda tutulmaz (değişmez 4). Önyüz
  toplama yapmaz (yasak 7): toplamlar ve farklar sunucudan gelir.
- Tarihçe ve olay kaydı salt eklemedir (değişmez 3); serbest metin tutmaz (0007 Req 7, KVKK).
- Gerçekleşme yalnız tahsilattan oluşur (değişmez 1): bu spec gerçekleşmeyi yazan bir yol açmaz;
  `NoEndpointWritesActual` taramasından geçer (hedef istekleri gelir planı ucunda değildir — 0014
  listesi değişmez).
- Performans: bir yılın tablosu (hedefler, iki yılın gerçekleşmesi) 5.000 tahsil edilmiş satırlı
  kurumda 2 sn'nin altında gelir.
- Bu spec `docs/domain.md`'yi günceller: BR-10'a "yıl hedefi her zaman ay toplamı; elle çeyrek
  yılı etkilemez; boş ay toplama girmez"; BR-11'e "tarihçe ay ve elle çeyrek için; gerekçe yok";
  BR-12'ye hedef değişikliğinde geçmiş ay tanımı; hedefi yalnız Sahip koyar.
- Mockup Artifacts'a yayımlanmaz; onaylı sürüm repodaki kaynağın commit'idir, ship galerisi yerel
  dosyadır (`docs/process.md` adım 2'den sapma; 0007'den beri insan kararı).
- Size: 12 gereksinim, 10 kabul kriteri; tek kullanıcı yeteneği (hedef koymak ve izlemek). Ekran,
  roll-up ve tarihçe birlikte doğrulanmalıdır; bölme önerilmez.
- Spec değişikliği (R-08, 2026-12-10, BUILD sırasında; hilalnurtinas kararı): AC-3 Req 4'e uyduruldu (eşitse
  fark yazılmaz, "Elle" notu kalır); mockup @28144ed: `#hedef-ay-bos` (Ocak 2026) geçmiş ay uyarısını gösterir
  (Req 9), `#hedef-ceyrek` panelinde "Elle çeyrek hedefi" satırı (Req 6).
- Kapsam dışı: karne ve hedef→gerçekleşme kartı; gelir dışı metrikler (B-1); Excel içe aktarım;
  toplu dağıtım; gerekçe; ay kilidi (BR-12); yıl seçicide üç yıl dışı; elle yıl hedefi; mobil giriş
  düzeni; bildirim.

## Acceptance criteria
- [ ] AC-1 — Ay hedefi: Sahip boş aya ₺450.000 koyar, değiştirir ve kaldırır; her işlem tabloda
  ve toplamlarda hemen görünür; aynı değerle kaydetmek tarihçeye satır eklemez.
- [ ] AC-2 — Roll-up: çeyrek hedefi ay hedeflerinin toplamı, yıl hedefi 12 ay hedefinin toplamıdır;
  hedefi olmayan ay toplama girmez; hiç hedefi olmayan çeyrek ve yıl "—"; elle çeyrek hedefi yılı
  değiştirmez; toplamlar saklanmaz.
- [ ] AC-3 — Elle çeyrek hedefi: girilince çeyrek satırı onu ve "Elle · ay toplamı … (… düşük/yüksek)"
  notunu gösterir, eşitse not farksız ("Elle · ay toplamı ₺X"); panelde fark uyarısı; kaldırılınca çeyrek ay toplamına döner.
- [ ] AC-4 — Değer sınırları: ₺1 ve ₺999.999.999.999 kabul (`450.000` ve `450000` aynı); 0, negatif,
  kuruşlu (`450.000,50`), sayı olmayan, boş ve üst sınır + 1 alan yanındaki mesajla reddedilir;
  reddedilen istekte hedef, tarihçe ve olay kaydı değişmez.
- [ ] AC-5 — Tarihçe ve geçmiş ay: her koyma/değiştirme/kaldırma eski ve yeni değer, kim, ne
  zamanla tarihçeye ve olay kaydına eklenir; tarihçe değiştirilemez ve silinemez; Kasım hedefi
  Aralık'ta değişince "Geçmiş ay düzeltmesi" işaretlenir, Aralık hedefi işaretlenmez; 4. çeyreğin
  elle hedefi Aralık'ta işaretlenmez, 3. çeyreğinki işaretlenir; ay sınırı İstanbul saatine göredir
  (1 Aralık 00:30 İstanbul = Aralık).
- [ ] AC-6 — Gerçekleşme: Kasım tarihli tahsilat Kasım'a, geri alınmış tahsilat hiçbir aya
  yazılmaz; bu yılın gelecek ayları "—", geçmiş aylar ₺0 dahil tutar; geçen yılın sütunu aynı
  ayların tutarı; çeyrek ve yıl toplamları ayların toplamı; bu ekranda gerçekleşme yazılamaz.
- [ ] AC-7 — Yıl seçici: geçen yıl, bu yıl, gelecek yıl seçilir, varsayılan bu yıl; başka bir yılın
  hedefi istenirse ya da değiştirilmek istenirse reddedilir; yılbaşı İstanbul saatine göredir.
- [ ] AC-8 — Hep-ya-hiç ve eşzamanlılık: tarihçe ya da olay yazılamazsa hedef değişmez; aynı
  dönemin (ilk kez konan hedef dahil) eşzamanlı iki değişikliğinden yalnız biri uygulanır, diğeri
  çakışma mesajını alır; tek tarihçe satırı ve tek olay yazılır.
- [ ] AC-9 — Ekran ve panel mockup'la aynı anlamda: ekranın dört durumu, panelin on durumu;
  satırlar klavyeyle seçilir, odak ve Esc kuralları çalışır.
- [ ] AC-10 — Yetki ve izolasyon: Finans, Satış ve Görüntüleyici ekranı ve tarihçeyi görür, alan ve
  düğmeleri görmez, değişiklik istekleri reddedilir; başka kurumun hedefi ve gerçekleşmesi görünmez
  ve değiştirilemez; oturumsuz istek reddedilir; "Hedefler" menüsü tüm rollerde etkindir.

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
