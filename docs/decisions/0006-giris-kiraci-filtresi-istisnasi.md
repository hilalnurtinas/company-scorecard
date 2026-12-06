# ADR 0006 — Girişte kiracı filtresinin tek ve dar istisnası

- Status: Accepted
- Date: 2026-12-06

## Context
Kiracıya ait her varlık EF Core global query filter ile süzülür ve kurum kimliği yalnız
oturumdan (JWT) gelir (`docs/architecture.md` yasak 6, hassas alan 1). Girişte ise kullanıcının
kurumu henüz bilinmez: kullanıcıyı e-postasıyla bulmak kurumlar arası bir aramadır ve
`IgnoreQueryFilters()` gerektirir. `docs/conventions.md` (Known traps) bunu yalnız ADR ile kabul eder.

## Decision
Filtre atlaması Persistence katmanında **tek bir metotta** yapılır:
`IUserCredentialLookup.FindByEmailAsync` (geliştirme verisi de aynı metodu kullanır). Metot yalnız
parola doğrulaması için gereken alanları döndürür (kullanıcı kimliği, kurum kimliği, parola
özeti, rol, ad). Başka hiçbir yerde `IgnoreQueryFilters()` veya ham SQL ile filtre atlanmaz; bir
mimari test bunu doğrular. Kiracı filtresi **fail-closed** çalışır: oturumda kurum kimliği yoksa
hiçbir satır dönmez; `Organization` da `Id == claim` filtresine tabidir. Review bu metodu her
turda işaretler.

## Consequences
- Kazanç: istisna tek, isimli ve testli; kiracı izolasyonu başka her yerde zorunlu.
- Maliyet: girişin dışında kurumlar arası kullanıcı araması gerekirse yeni ADR gerekir.

## Alternatives considered
- **User'ı filtresiz bırakmak:** her kullanıcı sorgusunda sızıntı riski — reddedildi.
- **Ayrı, filtresiz kimlik tablosu:** daha fazla tablo ve eşleme; bu aşamada gereksiz — ertelendi.

## Revisit triggers
- SSO / dış kimlik sağlayıcıları (v2) veya birden çok kuruma üye kullanıcılar.
