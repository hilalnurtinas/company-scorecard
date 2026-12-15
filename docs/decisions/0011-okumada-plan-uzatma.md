# ADR 0011 — Süresiz planın okumadan önce uzatılması

- Status: Accepted
- Date: 2026-12-15

## Context
Spec 0033 süresiz aylık tekrarlı işi getirir: AKTİF süresiz işin planı kurumun saat dilimine göre bu ayın
11 ay sonrasına kadar her ayı kapsamalı ve ay değişince eksik aylar kendiliğinden eklenmelidir (BR-14). Plan,
gösterildiği her yerde — İş bölümü, İş ve Gelir Planı, karne — uzamış görünmelidir (spec Req 4); uzatma
okuyan kullanıcının rolünden bağımsız bir sistem eylemidir (Görüntüleyici dahil). Kısıtlar: Scorecard
modülü yazmaz (yasak 4), modüller arası yazma yalnız sahibi modülün komutuyladır (yasak 5), satır toplamı
her an sözleşme tutarına eşittir (BR-6, invariant 2). Projede zamanlanmış iş altyapısı yoktur.

## Decision
Jobs modülüne ait bir Mediator pipeline davranışı, oturumlu (`ISecuredRequest`) her istekte yetkilendirmeden
sonra ve handler'dan önce Jobs'un `ExtendOpenEndedPlans` komutunu oturumun kurumu için gönderir. Komut, kısmi
indeksli ucuz bir varlık sorgusuyla uzatılacak iş yoksa hiçbir şey yazmadan döner; varsa işi kilitleyerek
eksik ayları ve sözleşme tutarı artışını kendi transaction'ında yazar ve commit eder.

## Consequences
- Plan, okunmadan önce uzar: ay başında "uzamamış plan" penceresi yoktur; karne, İş bölümü ve tahsilat aynı
  satırları görür. Okuma handler'ları, Scorecard dahil, değişmez ve yazmaz.
- Her oturumlu istek bir varlık sorgusu kadar ek iş yapar (kısmi indeks; kurum başına ≤10 kullanıcı,
  ≤2.000 teklif/yıl hedefinde ihmal edilebilir). Bir GET isteği dolaylı olarak yazma tetikleyebilir; bu
  yazma kullanıcıya atfedilmez ve olay kaydına girmez (spec 0033 Req 4, 7).
- Uzatma asıl istekten bağımsız commit edilir: istek düşse de uzatma geçerlidir; uzatma düşerse istek sürer,
  sonraki istek yeniden dener (hata loglanır).
- Eşzamanlı istekler iş satırı kilidinde sıraya girer; bir dönem iki kez eklenmez.

## Alternatives considered
- **Zamanlanmış iş (ay başında toplu uzatma):** altyapı yok; iş çalışana kadar ay başında uzamamış plan
  penceresi kalır ve Req 4'ü karşılamaz; çalışmazsa sessizce eksik kalır.
- **Karnede sanal satırlar (saklanmayan gelecek aylar):** karne, İş bölümü ve tahsilat farklı satır kümeleri
  görür; tahsilat sanal satıra yapılamaz; BR-6 iki yerde iki anlama gelir.
- **Uzatmayı her okuma handler'ının çağırması:** Scorecard handler'ı yazma komutu gönderir — yasak 4; ayrıca
  yeni bir okuma yolu eklendiğinde unutulabilir.

## Revisit triggers
- Ölçülmüş bir yanıt süresi sorunu (karne < 2 sn hedefi) ya da kurum başına iş sayısının hedefin çok üstüne
  çıkması.
- Projeye zamanlanmış iş altyapısı gelmesi.
- Süresiz dışında da "zamanla kendiliğinden değişen" bir kayıt ihtiyacı (desenin genellenmesi).
