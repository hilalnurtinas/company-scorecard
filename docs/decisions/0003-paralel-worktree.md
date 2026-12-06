# ADR 0003 — Paralel yürütme: paralel gruplar ve repo dışı worktree'ler

- Status: Accepted
- Date: 2026-12-06

## Context
Proje sahibi, birbirinden bağımsız işlerin sırayla beklemesini istemiyor (spec 0002). ANEW
segmentleri tek builder ve tek çalışma ağacı varsayar. Paralel builder'lar aynı ağaçta
birbirinin dosyasını ezer; repo içinde ikinci bir kopya ise ANEW'in kanıt politikasına aykırıdır
(`docs/testing.md`, Evidence policy 4). Makine tarafında .NET derlemeleri ve Testcontainers
eşzamanlı çalıştırmada kaynak tüketir.

## Decision
Plan, dosya kümeleri ayrık adımları **paralel grup** olarak yazar; plan onayı gruplamayı da
onaylar. Her grup, repo klasörünün **dışında** (`../company-scorecard-wt/<spec>-<grup>`) zincirin
`git worktree add` ile açtığı bir worktree'de, ayrı bir builder alt ajanı tarafından yürütülür;
gruplar özellik dalına plan sırasıyla birleştirilir, review birleşik dal üzerinde bir kez yapılır.
Aynı anda en fazla 3 alt ajan (builder + reviewer + QA) çalışır. Kurallar `docs/process.md`,
"Paralel yürütme" bölümündedir.

## Consequences
- Kazanç: bağımsız adımlar ve bağımsız spec'ler aynı anda ilerler.
- Kazanç: worktree'ler repo dışında; repo içinde kopya yok (`docs/testing.md`, Evidence policy 4).
- Maliyet: ayrıklık kuralı mekanik değil — zincir uygular, reviewer kontrol eder.
- Maliyet: worktree kaldırma izni reddedilirse temizlik insana kalır.
- Maliyet: Claude Code'un yerleşik `isolation: worktree` özelliği kullanılmaz (worktree'yi repo
  içinde açar).

## Alternatives considered
- **Claude Code `isolation: worktree`:** basit, ama worktree repo içinde (`.claude/worktrees/`)
  açılır — kanıt politikasıyla çelişir; reddedildi.
- **Aynı ağaçta paralel builder'lar:** dosya ezme ve yarım commit riski; reddedildi.
- **Sınırsız eşzamanlılık:** .NET derlemesi + Testcontainers makineyi aç bırakır; reddedildi.

## Revisit triggers
- Ayrık sanılan gruplarda birleştirme çakışmalarının tekrarlanması (mekanik kontrol gerekir).
- Makine kapasitesinin değişmesi (sınır 3'ün ayarı).
- Remote/CI eklenmesi (paralelliğin CI'a taşınması).
