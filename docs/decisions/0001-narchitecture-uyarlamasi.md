# ADR 0001 — Backend iskeleti: nArchitecture uyarlaması

- Status: Accepted
- Date: 2026-12-06

## Context
Proje sahibi backend iskeleti olarak nArchitecture'ı (Kodlama.io; Clean Architecture, CQRS,
JWT, Google/Microsoft girişi, rol yönetimi, kod üreteci) istedi. Bootstrap'taki inceleme:
- Hedef çatı `net8.0`; `main` dalındaki son commit Nisan 2024, son sürüm v1.2.0. .NET 8'in desteği
  Kasım 2026'da bitti; proje .NET 10 LTS kararı aldı.
- Varsayılan veritabanı SQL Server; proje PostgreSQL 17 kullanıyor.
- Çok kiracılılık yok; ürünün en kritik hassas alanı kiracı izolasyonu (`docs/domain.md`).
- Parola hash'i HMAC-SHA512 + tuz: hızlı bir algoritma, parola saklamaya uygun değil.
- MediatR 12 ve AutoMapper 13 kullanıyor; bu kütüphanelerin yeni sürümleri 2025'te ticari lisansa geçti.

## Decision
nArchitecture'ın katman yapısını ve desenlerini (Domain · Application · Persistence ·
Infrastructure · WebAPI, CQRS/MediatR, `*BusinessRules`, `ISecuredRequest`, kimlik altyapısı)
alıyoruz ve şu sapmalarla uyarlıyoruz:
1. Çatı **.NET 10**; `NArchitecture.Core.*` paketleri ilk iskelet işinde .NET 10 ile denenir,
   çalışmayan paketin ilgili kısmı projeye **kaynak kod olarak alınır** (yama yapılmaz).
2. Veritabanı sağlayıcısı **Npgsql** (EF Core 10); SQL Server paketi yok.
3. **Çok kiracılılık** eklenir: kiracıya ait her varlıkta `OrganizationId`, EF Core global query
   filter, kiracı bağlamı yalnız JWT'den.
4. Parola hash'i **ASP.NET Core Identity `PasswordHasher` (PBKDF2)**.
5. MediatR **12.x**, AutoMapper **13.x** son ücretsiz sürümlerinde sabitlenir (`docs/security.md`).

## Consequences
- Kazanç: hazır katman sınırları, CQRS ve kimlik altyapısı; ekibin tanıdığı bir yapı; kod üreteci.
- Kazanç: destekli çalışma ortamı, hedef veritabanı ve kiracı izolasyonu baştan mimaride.
- Maliyet: upstream ile birebir uyum kaybolur; upstream güncellemeleri elle taşınır.
- Maliyet: kaynak olarak alınan Core parçalarının bakımı bize geçer.
- Maliyet: MediatR/AutoMapper güvenlik düzeltmesi almayan sürümlerde kalır; zafiyet çıkarsa yeni ADR.

## Alternatives considered
- **nArchitecture'ı olduğu gibi (.NET 8, SQL Server):** en hızlı başlangıç, ama desteği bitmiş
  çalışma ortamı, yanlış veritabanı ve kiracı izolasyonu yok — reddedildi.
- **Aynı katmanları sıfırdan kurmak:** proje sahibinin nArchitecture isteğine ters; hazır
  kimlik altyapısı kaybolur — reddedildi.

## Revisit triggers
- nArchitecture .NET 10 + PostgreSQL destekli bir sürüm yayımlarsa.
- Kaynak olarak alınan Core kodu bakım yükü yaratırsa.
- MediatR 12 / AutoMapper 13'te bilinen bir zafiyet çıkarsa.
