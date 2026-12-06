# Badge

Bir kaydın durumunu gösteren büyük harfli Türkçe rozet; renk durumu anlatır, metin her zaman yazılıdır. Kazanılan teklif iş kimliğini taşır: "KAZANILDI → İŞ-058"; gecikme gün sayısını: "GECİKTİ · 24 g".

Bu tabloda karşılığı olmayan bir alan (ör. gider kategorisi, tekrar bilgisi) rozetle gösterilmez; düz metin kullanılır.

## Durum ↔ ton eşlemesi (tek kaynak)

| Varlık | Durum | Sınıf |
|---|---|---|
| Teklif (BR-1) | TASLAK | `sk-badge` (nötr) |
| Teklif | GÖNDERİLDİ | `sk-badge-info` |
| Teklif | REVİZYONDA | `sk-badge-warning` |
| Teklif | KAZANILDI | `sk-badge-success` |
| Teklif | KAYBEDİLDİ | `sk-badge-danger` |
| Teklif | VAZGEÇİLDİ | `sk-badge` (nötr) |
| İş (BR-5) | AKTİF | `sk-badge-info` |
| İş | TAMAMLANDI | `sk-badge-success` |
| İş | İPTAL | `sk-badge` (nötr) |
| Gelir planı satırı (BR-7) | BEKLİYOR | `sk-badge-info` |
| Gelir planı satırı | TAHSİL EDİLDİ | `sk-badge-success` |
| Gelir planı satırı | GECİKTİ (hesaplanır) | `sk-badge-danger` |
