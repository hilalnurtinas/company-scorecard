# Mockup'lar

Arayüzlü spec'lerin onaylı mockup kaynakları (ADR-0004, `docs/process.md` "Mockup ve arayüz
kalitesi").

- Düzen: `docs/design/mockups/<NNNN>/index.html` — spec başına tek dosya; her ekran ve durum
  dosya içinde bir sekme.
- Adres: her sekme `#<ekran>-<durum>` ile doğrudan açılır (ör. `#karne-bos`, `#teklif-hatti-hata`);
  ekran ve durum adları küçük harf, ASCII, tire ile. Ekran görüntüsü betiği bu adresleri kullanır.
- Sabit sürüm: dosyanın spec taslağıyla birlikte commit'lendiği ve onaya sunulduğu commit. Spec'in "User experience" bölümü artifact
  bağlantısını ve bu yolu birlikte yazar.
- Onaydan sonra değişiklik bir spec değişikliğidir (R-08).
- Ortak görsel dil: `docs/design/design-system/project/README.md`.
- Bu klasörde ekran görüntüsü (kanıt) bulunmaz.
