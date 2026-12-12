# Spec 0025 — Demo verisi: geçmiş aylarda zincirden akan gelir (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0025-plan.md`
- Self-critique: done
- Source: değişiklik isteği "Demo verisi zenginleştirme" (hilalnurtinas, 2026-12-13; sunum öncesi) — gözlem:
  temiz demo veritabanında karne Temmuz–Ekim gerçekleşen ₺0; B-25 (PR #31) ile aynı kökten tahsilat olayı
  işareti
- Design: none — arayüz değişmez; yalnız geliştirme tohumunun verisi
- Supersedes: —

## Intent
Demo kurumunun (Boreas, sahip Ayşe Demir) karnesi bugün yalnız son iki ayda gerçekleşme gösteriyor; Temmuz–Ekim
hedef var, gerçekleşen ₺0. Ürünün ana iddiası "hedef gerçekleşmesi elle girilmez, zincirden akar" demoda
görünmüyor. Geliştirme tohumu, geçmiş aylara teklif → kazanma → iş/gelir planı → tahsilat zinciriyle gerçekçi
bir yıl ikinci yarısı yazsın; karne, projeksiyon, Teklif Hattı ve gider/kâr görünümü dolu ve inandırıcı
görünsün.

Gözlem (önce, 2026-12-13, temiz demo veritabanı, `GET /api/scorecard`): Tem 300.000 / 0 · Ağu 300.000 / 0 ·
Eyl 350.000 / 0 · Eki 350.000 / 0 · Kas 400.000 / 416.667 · Ara 450.000 / 250.000 (hedef / gerçekleşen).

## Changed behavior
Aşağıda "demo kurumu" Boreas'tır; aylar tohumun hedef koyduğu bu yılın Temmuz–Aralık aylarıdır, tarihler
tohumun çalıştığı güne göre ve bugünden ileri değil.

- [ ] CB-1 — Karnede Temmuz–Ekim her ayın gerçekleşeni > ₺0 ve yalnız o ayın tahsilat kayıtlarından gelir.
  Hedefe oran: Temmuz %90–95 (altında), Ağustos %105–115 (üstünde), Eylül %85–95 (altında), Ekim %105–115
  (üstünde). Yeni tahsilatlar yalnız Temmuz–Ekim'e yazılır; Kasım (₺416.667) ve Aralık (₺250.000) gerçekleşeni
  aynen korunur (PB-2).
- [ ] CB-2 — CB-1'deki her tahsilat, kazanılmış bir teklifin açtığı işin gelir satırına yapılmıştır; tahsilat
  tarihi işin kazanma tarihinden önce değildir. İş ve Gelir Planı ekranında bu işler ve satırları (tahsil
  edildi / bekliyor) görünür.
- [ ] CB-3 — Karnenin projeksiyonunda önümüzdeki 3 ayın her birinde bekleyen gelir > ₺0 (kazanılmış işlerin
  henüz tahsil edilmemiş taksitleri).
- [ ] CB-4 — Teklif Hattı'nda en az 5 açık (gönderilmiş, sonuçlanmamış) teklif, toplamı ≥ ₺1.000.000; geçmiş
  aylarda en az 4 kazanılmış ve en az 2 kaybedilmiş teklif bulunur.
- [ ] CB-5 — Gider/kâr: Temmuz–Kasım aylarının en az 3'ünde gerçekleşen gelir o ayın giderinden büyüktür. Bunun
  için örnek aylık maaş gideri ₺310.000'den ₺190.000'e iner (hilalnurtinas, 2026-12-13).
- [ ] CB-6 — Tohumun yazdığı teklif oluşturma, gönderme, kazanma ve tahsilat olayları kendi gününe tarihlidir ve geçmiş ay
  işaretsizdir; karnede yalnız Kasım "Geçmiş ay değişti" gösterir (tohumun kasıtlı Kasım hedef düzeltmesi).

## Preserved behavior
- [ ] PB-1 — Tohum yeniden çalıştırıldığında hiçbir şey eklemez (mevcut "kurumda varsa yazma" korumaları).
- [ ] PB-2 — Diğer demo kurumlarının verisi ve Boreas'ın mevcut örnekleri değişmez: müşteriler, mevcut
  teklifler ve geçişleri, Öykü ERP işinin tahsilatları (Kasım ve Aralık), hedefler ve Kasım hedef düzeltmesi,
  B-25'teki gider olayları (maaş tutarı CB-5 kararı dışında).
- [ ] PB-3 — Bugünden ileri tarihli kayıt ya da olay yazılmaz; zaman damgaları yalnız UTC (Known trap 1).
- [ ] PB-4 — Ürün kodu değişmez: domain, karne sorgusu, API ve önyüz aynı; tohum yalnız geliştirme ortamında
  çalışır.

## Out of scope
- Ürün davranışı ya da arayüz değişikliği; yeni ekran, yeni metrik (B-1), mockup.
- Diğer demo kurumlarının verisini zenginleştirmek.
- Tohumu yapılandırılabilir yapmak (senaryo seçimi, tarih parametresi).
- Ocak–Haziran aylarına gelir yazmak (karne penceresi Temmuz–Aralık; giderler olduğu gibi kalır).
- 11–31 Aralık dışında çalıştırılan tohum: ölçütler demo günü (Aralık'ın ikinci yarısı) çalıştırma için yazıldı;
  daha erken çalıştırmada bugünden ileri tarihli kayıtlar atlanır (PB-3), oranlar tutmayabilir (hilalnurtinas,
  2026-12-13). Aralık'ın 1–10'unda mevcut Öykü ERP örneğinin gün sayılı tahsilatı Ekim'e kayar (plan A-2).
- Tohum testindeki satır sayısı iddiaları yeni veriye göre güncellenebilir (yeni beklenti; zayıflatma değil).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
