# Spec 0009 — Revizyon geçiş izinleri (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0009-plan.md`
- Self-critique: done
- Source: spec 0008 BUILD, G1 builder R-07 — 0007'nin üç test beklentisi 0008 Req 5 ve 7 ile çelişiyor; `docs/testing.md` "Lists that grow" gereği ayrı mini-spec (hilalnurtinas, 2026-12-08)
- Design: —
- Supersedes: 0007/AC-4 (yalnız "tanımsız hedef REVİZYONDA" kısmı ve GÖNDERİLDİ → REVİZYONDA'nın reddi); 0007/AC-9'u sabitleyen `QuoteStatuses.Open = [GÖNDERİLDİ]` test beklentisi (AC-9'un metni zaten "Açık = GÖNDERİLDİ + REVİZYONDA" der)

## Intent
Teklif durum makinesi REVİZYONDA durumunu tanır: izinli geçiş listesi 0008 Req 5'teki dört geçişle
genişler ve REVİZYONDA açık teklif sayılır. Bu, hassas alandaki (salt ekleme/geçiş kuralları) bir
izin listesine öğe eklediği için 0008'den ayrı, kendi kararıyla kayda geçer. Revizyonun içeriği
(sürüm kopyası, numara, gönderim, olay kaydı, ekranlar) 0008'dedir; bu mini-spec yalnız izin
listesini ve açık kümeyi değiştirir.

## Changed behavior
- [ ] CB-1 — Domain'deki izinli geçiş listesi tam olarak sekiz çifttir: 0007'nin dördü (TASLAK →
  GÖNDERİLDİ, TASLAK → VAZGEÇİLDİ, GÖNDERİLDİ → KAYBEDİLDİ, GÖNDERİLDİ → VAZGEÇİLDİ) ve GÖNDERİLDİ →
  REVİZYONDA, REVİZYONDA → GÖNDERİLDİ, REVİZYONDA → KAYBEDİLDİ, REVİZYONDA → VAZGEÇİLDİ. Durum × durum
  her çift denetlenir; listede olmayan her çift (REVİZYONDA → REVİZYONDA, TASLAK → REVİZYONDA, son
  durumlardan herhangi biri) geçersizdir.
- [ ] CB-2 — Açık durum kümesi tam olarak {GÖNDERİLDİ, REVİZYONDA}'dır; TASLAK, KAYBEDİLDİ ve
  VAZGEÇİLDİ açık değildir; son durumlardan (KAYBEDİLDİ, VAZGEÇİLDİ) giden geçiş yoktur.
- [ ] CB-3 — 0007'nin geçersiz geçiş teorisinden `("sent", "revised")` satırı çıkar; bu geçişin
  davranışını 0008 AC-1'in testi (`OpenRevision_Sent_RevisedWithCopy`) kanıtlar. Satırın çıkışı
  0008 G1'in commit'inde, bu mini-spec'e gönderme yapılarak olur (aşağıda "Sıra"). Geçersizler
  teorisine `("revised", "revised")` eklenir.

## Preserved behavior
- [ ] PB-1 — 0007'nin dört geçişi ve kuralları (tarih sınırları, kayıp nedeni, açıklama, olay
  kaydı) değişmeden çalışır; 0007'nin geçiş testleri bu üç beklenti dışında aynen yeşildir.
- [ ] PB-2 — 0007 AC-4'ün geri kalanı aynen reddedilir ve teklif ile olay kaydı değişmez: TASLAK →
  KAYBEDİLDİ, TASLAK → REVİZYONDA, GÖNDERİLDİ → GÖNDERİLDİ, KAYBEDİLDİ ya da VAZGEÇİLDİ'den herhangi
  bir geçiş, KAZANILDI.
- [ ] PB-3 — Liste durum süzgeci 0007'deki seçeneklerle çalışır; `status=revised` süzgeç değeri
  yine 400'dür (0008 plan R5: yeni seçenek yok, REVİZYONDA "Açık" ve "Tümü"de görünür).

## Out of scope
- Revizyonun kendisi: sürüm kopyası, numaralandırma, gönderim, olay metinleri, ekranlar (0008).
- KAZANILDI ve ondan geçişler (BR-4).
- Durum süzgecine REVİZYONDA seçeneği eklemek.

## Sıra (bu mini-spec ile 0008)
- Bu mini-spec 0008'in onaylı zinciri içinde, 0008 G1'den önce yapılır; dalı
  `feature/0009-revizyon-gecis-izinleri` (0008 dalının ucundan) ve 0008 dalına birleştirilir.
- CB-1 ve CB-2 domain'dedir ve tek başına kanıtlanır. CB-3'teki API satırının taşınması, geçişi
  uygulayan kod 0008 G1'de geldiği için orada yapılır; 0008 plan A-1 bu mini-spec'e gönderme yapar.
- Main'e 0008'den önce tek başına gitmez (yarım durum: domain REVİZYONDA'yı tanır ama API henüz
  açmaz); 0008 ile aynı PR'da ship edilir.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
