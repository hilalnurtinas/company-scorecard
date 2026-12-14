# ADR 0010 — Müşteri teklif bağlantısında kiracı filtresinin üçüncü dar istisnası

- Status: Accepted (hilalnurtinas, plan 0029 onayıyla, 2026-12-13)
- Date: 2026-12-13

## Context
Spec 0029 müşteriye hesapsız, süreli bir teklif bağlantısı verir. Müşteri sayfası oturumsuz açılır: isteği yapan bir
kullanıcı, dolayısıyla JWT'den gelen bir kurum yoktur (yasak 6: kurum kimliği yalnız oturumdan). Bağlantının hangi
kuruma ve teklife ait olduğu ancak bağlantının özetiyle kurumlar arası arayarak bulunabilir; bu `IgnoreQueryFilters()`
gerektirir. ADR-0006 (giriş) ve ADR-0008 (davet kabulü) bunu yalnız kendi dosyalarına tanır ve yeni bir kurumlar arası
aramanın yeni ADR istediğini söyler.

## Decision
Üçüncü istisna Persistence katmanında **tek bir dosyada, tek bir çağrıyla** yapılır: `IQuoteShareLinkLookup`
(`QuoteShareLinkLookup.cs`), `FindByTokenHashAsync(hash)`. Yalnız şu alanları döndürür: bağlantı kimliği, kurum
kimliği, teklif kimliği, bağlı sürüm numarası, son geçerlilik ve geri alınma zamanı. Bağlantının kendisi değil
SHA-256 özeti aranır.

Teklif içeriği, kurum adı ve PDF için okuma filtre atlamaz: bağlantı bulunduktan sonra, davet kabulündeki gibi
(`InvitationAcceptance`) bağlantının kurumuna bağlı ayrı bir `ScorecardDbContext` açılır ve okuma o kurumun kiracı
filtresi altında yapılır (`SharedQuoteReader`). Oturumsuz uçlar hiçbir şey yazmaz.

Mimari test izinli dosyaları ve çağrı sayılarını sabitler: `UserCredentialLookup` 1, `InvitationLookup` 3,
`QuoteShareLinkLookup` 1. Review bu dosyayı her turda işaretler.

## Consequences
- Kazanç: müşteri hesabı ve beşinci rol olmadan dışarıya salt okunur teklif sayfası; istisna isimli, dar ve testli;
  içerik okuması her zaman kiracı filtresi altında.
- Maliyet: üçüncü istisna dosyası; dönen alanlar büyürse (ör. spec B'de onay durumu) bu ADR güncellenir.
- Risk: bağlantı tahmin edilemez olmalı — 256 bit rastgele, yalnız özeti saklanır; hız sınırı yok (B-14, spec 0024
  ile aynı karar). Bağlantı adresin `#` kısmında taşınır ve istek gövdesinde gönderilir; erişim loglarına düşmez.

## Alternatives considered
- **Bağlantıya kurum kimliğini gömmek** (`<kurum>.<token>`): kurumu yine istemciden almak olur; yasak 6 ile çelişir.
- **Filtresiz ayrı paylaşım tablosu:** ADR-0006'da ertelenen ayrı kimlik tablosu ile aynı maliyet.
- **Müşteri hesabı (beşinci rol):** parola, kullanıcı yönetimi ve kurum ilişkisi gerektirir; spec 0029 kararıyla v2.

## Update — spec 0030 (müşteri onayı/reddi; hilalnurtinas, plan 0030 onayıyla, 2026-12-13)
Revisit trigger'ın öngördüğü oturumsuz yazma geldi. Karar değişmez, genişler:
- Kurum yine yalnız `IQuoteShareLinkLookup.FindByTokenHashAsync` ile bulunur; döndürdüğü alanlar **değişmez**. Yeni bir
  `IgnoreQueryFilters` ya da ham SQL yoktur; mimari testin izinli dosyaları ve sayıları aynı kalır.
- Müşteri kararı `SharedQuoteDecisionWriter`'da, `InvitationAcceptance` deseniyle bağlantının kurumuna bağlı ayrı bir
  `ScorecardDbContext` ile, kiracı filtresi altında yazılır. Kurum, teklif ve sürüm kimliği istemciden alınmaz.
- "Oturumsuz uçlar hiçbir şey yazmaz" cümlesinin tek istisnası bu karar yazımıdır (karar kaydı + EventLog olayı).
- Yarış: karar tablosundaki `BEFORE INSERT` tetikleyicisi teklif satırını `FOR SHARE` ile kilitler ve teklifin
  GÖNDERİLDİ olduğunu, kararın sürümünün geçerli sürüm olduğunu doğrular; durum geçişiyle önce tamamlanan geçerlidir.
  Tekil `(quote_id, revision_no)` indeksi sürüm başına ikinci kararı reddeder.
- EventLog'da müşteri kararı olayı kullanıcısızdır (`user_id` yalnız bu olay türlerinde boş; denetim kısıtı).

## Revisit triggers
- Spec B (onay/red) oturumsuz bir yazma getirdiğinde: yazma yine kurumun bağlamıyla, bu ADR güncellenerek.
- Müşteri hesabı ya da çoklu teklif görünümü istendiğinde.
