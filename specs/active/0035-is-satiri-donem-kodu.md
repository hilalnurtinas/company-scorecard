# Spec 0035 — İş satırlarında dönem kodu (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0035-plan.md`
- Self-critique: done
- Source: VERIFY 0032 V-3 · VERIFY 0033 F-4 (iş satırında dönem kodu, onaylı mockup'larla fark)
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0035/index.html @576178d (sekmeler: `#is-aktif`, `#is-sonlandirilmis`); önceki onaylı mockup'lar 0011, 0032, 0033 aynı gösterimi taşır
- Supersedes: —

## Intent
Teklif panelinin İş bölümündeki gelir planı tablosunda dönem yalnız ay adıyla ("Ekim 2026") görünüyor; onaylı
mockup'lar (0011, 0032, 0033) ay adının yanında dönem kodunu (`2026-10`) da gösteriyordu. Finans ve satış, planı
muhasebe ve Excel'deki dönem kodlarıyla eşleştirirken kodu görmek istiyor. Bu değişiklik yalnız İş bölümündeki
satırların dönem hücresine kodu ekler.

## Changed behavior
- [ ] CB-1 — İş bölümündeki gelir planı tablosunun her satırında dönem hücresi ay adını ve yanında, ikincil
  (soluk, küçük) metinle dönem kodunu gösterir: "Ekim 2026" + "2026-10". Kod, satırın sunucudan gelen dönem
  değeridir; önyüz dönem hesaplamaz. Gösterim, kazanma sihirbazı önizlemesindekiyle aynıdır (ay adı + ikincil
  metinle kod, aynı biçem).
- [ ] CB-2 — Kod, ekran okuyucuda ay adıyla birlikte okunur ("Ekim 2026 2026-10") ve tablo başlığı ("Dönem")
  değişmez; dar panelde kod ay adının altına kayabilir, satır yüksekliği dışında yerleşim değişmez.
- [ ] CB-3 — Tüm iş türlerinde (tek seferlik, eşit taksit, aylık tekrarlı bitişli/süresiz, elle) ve tüm iş
  durumlarında (AKTİF, sonlandırılmış, TAMAMLANDI, İPTAL) ve tüm rollerde aynı gösterim; kısmi tahsilatla bölünmüş
  aynı dönemli satırların ikisi de kodu gösterir.

## Preserved behavior
- [ ] PB-1 — Satırların sırası, tutarları, durum rozetleri (BEKLİYOR, GECİKTİ · N g, TAHSİL EDİLDİ, İPTAL) ve
  "Toplam" satırı bugünkü gibidir.
- [ ] PB-2 — İş bölümünün diğer alanları (sözleşme tutarı, kazanma tarihi, dağıtım, sonlandırma, iptal/gerekçe)
  ve iş geçiş düğmeleri değişmez.
- [ ] PB-3 — İş ve Gelir Planı ekranı, karne ve sihirbaz önizlemesi değişmez (bu değişiklik yalnız İş bölümü
  tablosundadır).

## Out of scope
- İş ve Gelir Planı ekranı ve satır paneli, sihirbaz önizlemesi, karne, Excel/PDF çıktıları.
- Dönem kodunun biçimi ya da sıralama değişikliği.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
