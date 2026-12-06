# ADR 0002 — Kalıcı triyaj politikası (otomatik triyaj)

- Status: Accepted
- Date: 2026-12-06

## Context
ANEW'de review ve verify bulgularının triyajı her turda insana sorulan bir kapıdır
(`workflows/README.md`: "[GATE: human] — never automated") ve `AGENTS.md` değişmez kural 6
"nothing is applied without approval" der. Proje sahibi, bu bekleyişin teslimi yavaşlattığını
ve bulguların büyük çoğunluğunda ajanın önerisinin zaten seçilecek seçenek olduğunu belirtti
(spec 0001, clarify 2026-12-06). Değişmez kurallar bloğu "never delete or weaken" olarak
işaretlidir; metnine dokunmadan süreci hızlandırmak gerekiyor.

## Decision
Proje sahibi triyaj kararını **önceden ve kalıcı olarak** verir: bulgular `docs/process.md`'deki
politikaya göre ajan tarafından triyaj edilir — Critical/High/Medium her alanda ajanın önerisiyle
düzeltilir, Low/Info iki turdan sonra backlog'a ertelenir; toplam üç fix turundan sonra (ANEW
R-06, bulgudan bağımsız) hâlâ açık bir Medium+ bulgu varsa akış durur ve insana sorulur. Kapsam:
feature akışı ve CHANGE lane; bug-fix, refactor ve incident akışlarında triyaj insanda kalır. Bu, kural 6'daki "approval"ın önceden verilmiş biçimidir;
kuralın metni değişmez, insanın kararı bu ADR'de ve onay kayıtlarında yazılıdır. Politika
`docs/process.md`'deki `Triage policy:` satırıyla açılır (`auto`) ve kapanır (`human`).

## Consequences
- Kazanç: triyaj kapısında bekleme yok; review → düzeltme → verify kesintisiz akar.
- Kazanç: her karar plan dosyasında gerekçesiyle görünür; backlog kayıtları `auto` etiketli.
- Maliyet: hassas alanlardaki (kiracı izolasyonu, para, yetki, KVKK) Medium+ bulgular da insan
  görmeden düzeltilir; insanın ilk bakışı ship kapısındaki özettir. Proje sahibi bu riski
  bilerek kabul etti (clarify, 2026-12-06: "Medium ve High için senin önerin yeterli").
- Maliyet: yalnız Claude Code adaptörü uygular; diğer araçlarla insan triyajı sürer.
- Maliyet: `scripts/status` "TRIAGE — human" yazmaya devam eder (çekirdek metin).

## Alternatives considered
- **Değişmez kural 6'nın metnini değiştirmek:** ANEW'in "never weaken" işaretine aykırı ve
  `/upgrade` her seferinde çakışma üretir — reddedildi.
- **Hassas alanlardaki High bulguları insana bırakmak:** Analyst'in önerisiydi; proje sahibi
  hızı tercih ederek reddetti.
- **Low bulguları da beklemeden ertelemek (deneme turu yok):** proje sahibi en az iki tur
  denenmesini istedi — reddedildi.

## Revisit triggers
- Otomatik triyajla düzeltilen bir bulgunun ship sonrası hataya yol açması (bug escaped).
- Hassas alanda otomatik bir kararın ship özetinde proje sahibince geri çevrilmesi.
- Ekibin büyümesi veya strict moda geçiş.
