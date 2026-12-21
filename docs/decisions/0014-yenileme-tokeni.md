# ADR 0014 — Yenileme token'ı: cookie, döndürme, tolerans ve zincir iptali

- Status: Accepted (hilalnurtinas, plan 0039 onayıyla, 2026-12-21)
- Date: 2026-12-21

## Context
Oturum bugün yalnız bellekte tutulan 15 dakikalık bir erişim token'ıdır: sayfa yenilenince ya da 15 dakika dolunca
kullanıcı girişe düşer (B-43, spec 0039). `docs/security.md` döndürülen bir yenileme token'ını `HttpOnly; Secure;
SameSite=Strict` cookie'de ve giriş/yenileme uçlarında hız sınırını öngörür; ikisi de uygulanmamıştı. Kısıtlar:
token'lar localStorage'a yazılmaz; rol değişikliği ve erişim kapatma (spec 0024, oturum sürümü `sv`) anında etkili
olmalı; aynı tarayıcının birden çok sekmesi oturumu paylaşır; yenileme isteğinde oturum (JWT) yoktur, kurum kayıttan
bulunmalıdır (yasak 6, kiracı filtresi).

## Decision
1. **Cookie:** yenileme token'ı (32 bayt rastgele, base64url) yalnız `HttpOnly; Secure; SameSite=Strict;
   Path=/api/auth` cookie'dedir; sunucu yalnız SHA-256 özetini saklar. Diğer uçlar yalnız `Authorization` başlığıyla
   kimlik doğrular, cookie'ye bakmaz.
2. **Zincir ve döndürme:** giriş bir zincir başlatır; her yenileme yeni token verir ve öncekini "döndürülmüş" olarak
   (özet + zaman) kayıtta tutar. Ömür: 12 saat hareketsizlik, girişten en çok 7 gün (mutlak sınır zincirle taşınır).
3. **Tolerans ve çalınma tespiti:** bir önceki token döndürülmesinden sonraki **30 saniye** içinde gelirse yeni token
   üretilmez, istek zincirin güncel durumundan bir erişim token'ıyla yanıtlanır ve cookie değişmez (eşzamanlı sekmeler).
   30 saniyeden sonra ya da daha eski bir token gelirse **zincirin tamamı iptal edilir** ve olay yalnız kimliklerle
   uyarı olarak loglanır. İstemci sekmeler arası kilitle (`navigator.locks`) yenilemeyi sıraya koyar; tolerans kilidin
   olmadığı tarayıcılar ve yarışlar için emniyettir.
4. **Yetki:** yenileme kullanıcının güncel erişimini ve `sv`'sini denetler; rol değişikliği ve erişim kapatma aynı
   işlemde kullanıcının bütün açık zincirlerini iptal eder.
5. **CSRF ve hız:** `refresh` ve `logout` yalnız POST'tur ve `Origin` = `Auth__AllowedOrigin` ister (Development
   dışında zorunlu yapılandırma). `login`, `refresh`, `logout` yerleşik ASP.NET hız sınırlayıcıyla IP başına sınırlanır.
6. **Kiracı:** kayıt token özetiyle **tek dosyada, tek çağrıyla** (`RefreshSessionLookup`) `IgnoreQueryFilters` ile
   bulunur (beşinci dar istisna; ADR-0006, 0008, 0010, 0012 deseni); dönen alanlar yalnız zincir kaydıdır; sonraki
   bütün okuma ve yazmalar kaydın kurumunun filtresi altındadır. Mimari test sayıyı sabitler.

## Consequences
- Bir iş günü tek giriş yeter; yenileme ve derin bağlantılar çalışır; erişim token'ı kısa kaldığı için `sv` denetimi
  ve rol/erişim değişikliği en geç bir yenilemede etkilidir.
- Çalınmış bir token, sahibi ondan sonra yenilediğinde (ya da tersi) fark edilir ve zincir kapanır; 30 saniyelik
  pencere içinde fark edilmez — kabul edilen takas.
- Sunucu, zincir başına bir satır tutar; süresi dolmuş satırlar okunurken geçersiz sayılır (temizleme ayrı iş).
- Yerel geliştirme `http://localhost` üzerinde çalışır (tarayıcılar orada `Secure` cookie'yi kabul eder); başka bir
  HTTP adresinde çalışmaz.

## Alternatives considered
- **Yenileme token'ını localStorage'da tutmak:** XSS ile çalınır; `docs/security.md` yasaklar. Reddedildi.
- **Toleranssız katı döndürme:** iki sekmenin eşzamanlı yenilemesi kullanıcıyı oturumdan atar. Reddedildi.
- **Uzun ömürlü erişim token'ı (yenileme yok):** rol değişikliği ve erişim kapatma uzun süre etkisiz kalır; çıkış
  sunucuda iptal edilemez. Reddedildi.
- **Sunucu tarafı oturum cookie'si (JWT yerine):** mevcut kimlik doğrulama ve `sv` deseninin tamamen değişmesi
  gerekir. Reddedildi.

## Revisit triggers
- Çok cihazlı oturum yönetimi ("tüm cihazlardan çık", oturum listesi) ihtiyacı.
- Google/Microsoft girişi ya da SSO'nun gelmesi (aynı zinciri kullanmalı).
- Tolerans penceresinde gerçek bir kötüye kullanım ya da yanlış iptal gözlemi.
