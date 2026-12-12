# ADR 0008 — Davet kabulünde kiracı filtresinin ikinci dar istisnası

- Status: Accepted (hilalnurtinas, önceden onay, 2026-12-12)
- Date: 2026-12-12

## Context
Spec 0024 kullanıcı davetini oturumsuz bir bağlantıyla kabul ettirir: bağlantıyı açan kişinin kurumu henüz
bilinmez, davet bağlantının özetiyle kurumlar arası aranmalıdır. Davet ederken de e-postanın sistem genelinde
kullanılmadığı (ADR-0006: e-posta tektir) bekleyen davetler için denetlenmelidir. İkisi de `IgnoreQueryFilters()`
gerektirir; ADR-0006 bunu yalnız girişe tanır ve "başka kurumlar arası arama yeni ADR ister" der.

## Decision
İkinci istisna Persistence katmanında **tek bir dosyada, iki metotta** yapılır: `IInvitationLookup`
(`InvitationLookup.cs`):
- `FindByTokenHashAsync(hash)` — yalnız kabul ve davet sayfası için gereken alanları döndürür (davet kimliği, kurum
  kimliği ve adı, davet edilen ad, e-posta, rol, durum için zamanlar). Bağlantının kendisi değil SHA-256 özeti
  aranır.
- `IsEmailPendingAsync(email, now)` — yalnız `bool`; hangi kurumda olduğu dönmez ("Bu e-posta kullanılamıyor.").

Kullanıcı e-postası denetimi mevcut `IUserCredentialLookup.FindByEmailAsync` ile yapılır (yeni atlama yok).

Kabul **yazımı** filtre atlamaz: davet bulunduktan sonra, geliştirme tohumundaki gibi davetin kurumuna bağlı ayrı
bir `ScorecardDbContext` açılır; kullanıcı, davetin kabulü ve olaylar o kurumun filtresi altında yazılır.

Mimari test izinli dosyaları, çağrı sayılarını ve metot adlarını sabitler: `UserCredentialLookup` 1 çağrı,
`InvitationLookup` 3 çağrı (davet ve kurum adı birleşimi, bekleyen e-posta). Review bu dosyayı her turda işaretler.

## Consequences
- Kazanç: anonim kabul ve sistem geneli e-posta tekliği mümkün; istisna isimli, dar ve testli; yazma her zaman
  kiracı filtresi altında.
- Maliyet: ikinci istisna dosyası; dönen alanlar büyürse (ör. davet sayfasına yeni bilgi) bu ADR güncellenir.
- Risk: bağlantı tahmin edilemez olmalı — 256 bit rastgele, yalnız özeti saklanır, hız sınırı uygulanır.

## Alternatives considered
- **Bağlantıya kurum kimliğini gömmek** (ör. `<kurum>.<token>`): oturumsuz istekte kurumu yine istemciden almak
  olur; yasak 6 (kurum kimliği yalnız token'dan) ile çelişir — reddedildi.
- **Filtresiz ayrı davet tablosu:** ADR-0006'da ertelenen "ayrı kimlik tablosu" ile aynı maliyet — ertelendi.
- **E-posta tekliğini yalnız veritabanı indeksine bırakmak:** bekleyen davetler tabloda tekil değil (süresi dolanlar
  engellememeli); uygulama denetimi gerekir.

## Revisit triggers
- SSO / dış kimlik sağlayıcıları, birden çok kuruma üye kullanıcılar, e-postayla davet (bağlantı e-postayla gider).
