# ADR 0005 — NArchitecture.Core 2.0 paketleri doğrudan; MediatR ve AutoMapper yok

- Status: Accepted
- Date: 2026-12-06

## Context
ADR-0001, nArchitecture'ın `net8.0` hedefli 1.x paketleri yüzünden "uyumsuz Core parçası kaynak
olarak alınır" ve "MediatR 12 / AutoMapper 13 son ücretsiz sürümlerinde sabitlenir" kararlarını
almıştı; yeniden değerlendirme tetikleyicisi "nArchitecture .NET 10 destekli bir sürüm yayımlarsa"
idi. 23 Ekim 2026'da `NArchitecture.Core.*` 2.0.0 yayımlandı: `net10.0` hedefli, EF Core 10.0.x'e
bağlı ve MediatR yerine kendi `NArchitecture.Core.Mediator` paketini kullanıyor (spec 0004 planı).

## Decision
`NArchitecture.Core.*` 2.0.x paketleri NuGet'ten doğrudan kullanılır (merkezi sürüm yönetimi);
istek/işleyici hattı `NArchitecture.Core.Mediator`'dır. MediatR ve AutoMapper projeye **eklenmez**;
DTO eşlemesi elle (açık `ToDto`/projeksiyon) yapılır. ADR-0001'in diğer kararları (katmanlar,
Npgsql, çok kiracılılık, PBKDF2) aynen geçerlidir. ADR-0001 madde 1 (kaynak olarak alma) ve madde 5
(MediatR/AutoMapper sabitleme) bu ADR ile **geçersizdir**.

## Consequences
- Kazanç: ticari lisans riski kalkar; Core parçalarının bakımı upstream'de kalır.
- Kazanç: .NET 10 ile birinci elden uyum; kaynak kopyası yok.
- Maliyet: upstream 2.0 API'si 1.x örneklerinden farklı olabilir; örnek kod (starter project)
  doğrudan kopyalanamaz.
- Maliyet: elle eşleme biraz daha kod yazdırır (ama açık ve test edilebilir).

## Alternatives considered
- **1.x paketler + kaynak kopyası (ADR-0001):** artık gereksiz bakım yükü — reddedildi.
- **2.0 + MediatR 12 + AutoMapper 13:** iki mediator yan yana, lisans riski sürer — reddedildi.

## Revisit triggers
- NArchitecture.Core'un bakımının durması veya lisans değişikliği.
- 2.x'te bu projenin ihtiyacını karşılamayan bir kırıcı değişiklik.
