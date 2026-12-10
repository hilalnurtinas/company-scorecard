# Spec 0014 — Gelir planı yazma ucu listesine tahsilatı geri alma (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0014-plan.md`
- Self-critique: done
- Source: spec 0013 BUILD, G1 R-07 durması (2026-12-10) — `NoEndpointWritesActual` tam listesi
  (`docs/testing.md`, "Lists that grow": hassas alandaki tam listeye öğe eklemek kendi mini-spec'idir)
- Design: none — no user interface
- Supersedes: 0012/AC-6

## Intent
Spec 0012, gerçekleşmenin elle yazılamayacağını (değişmez 1, BR-9) bir mimari testle sabitledi:
gelir planı ucunun tek yazma isteği tahsilattı. Spec 0013 ikinci bir yazma isteği getiriyor:
tahsilatı geri alma. Bu değişiklik, izin verilen yazma istekleri listesine geri almayı
**bilinçli olarak** ekler ve geri almanın gerçekleşmeyi yazmadığını — yalnız geçerli
tahsilatlardan türeyen gerçekleşmeden düşürdüğünü — aynı testte açıkça kaydeder. 0013 ile
aynı dalda ve aynı PR'da ship edilir: liste, uç olmadan değişemez.

## Changed behavior
- [ ] CB-1 — Gelir planı ucunun yazma istekleri tam olarak iki tanedir: tahsilat ve tahsilatı geri
  alma (`["Collect", "ReverseCollection"]`, bu sırayla); üçüncü bir yazma ucu eklenirse test
  kırmızıdır.
- [ ] CB-2 — Testin özeti ve yorumu geri almayı anlatır: geri alma gerçekleşmeyi yazmaz; satırın
  tahsilat bilgisini kaldırır, gerçekleşme yalnız geçerli tahsilatlardan hesaplanır (0013 Req 6).

## Preserved behavior
- [ ] PB-1 — Hiçbir istek tipinde (komut, sorgu, API istek gövdesi, controller parametresi)
  gerçekleşme alanı yoktur; aynı testin tarama denetimi değişmeden kalır ve geri alma isteği
  (`ReverseCollectionCommand`, `ReverseCollectionRequest`) de bu taramaya girer.
- [ ] PB-2 — Satırı **tahsil eden** tek yol tahsilat komutudur (ve geliştirme tohumu): kaynak
  taraması listesi (`allowed`) değişmez.
- [ ] PB-3 — 0012 AC-6'nın davranışı aynen geçerlidir: tahsilat gerçekleşmeye tahsilat tarihinin
  ayında yazılır; elle gerçekleşme yazan bir yol yoktur.

## Out of scope
Geri almanın kendisi (spec 0013); listenin başka uçlara açılması; testin tarama mantığının
değiştirilmesi.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
