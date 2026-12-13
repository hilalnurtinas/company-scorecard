# Spec 0028 — Pasif düğme görünümü (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0028-plan.md`
- Self-critique: done
- Source: specs/backlog.md B-36 (spec 0027 VERIFY round 1 F-4; change request triage: CHANGE, (c) paylaşılan bileşen — hilalnurtinas, 2026-12-13)
- Design: Mockup: yayımlanmadı (insan kararı) · kaynak: docs/design/mockups/0028/index.html (bu taslağın commit'i)
- Supersedes: —

## Intent
Pasif (tıklanamayan) düğmeler bugün etkin olanlarla birebir aynı görünüyor; kullanıcı örneğin kaydedilmemiş
değişiklik varken "Gönder" ya da "PDF indir"e basıp bir şey olmadığını ancak denedikten sonra anlıyor. Bu
değişiklikle tasarım sisteminin düğmesi (`.sk-btn`, birincil dahil) pasifken soluk görünür; böylece hangi
eylemin şu an kullanılamadığı bir bakışta okunur. Hangi düğmenin ne zaman pasif olduğu değişmez.

## Changed behavior
- [ ] CB-1 — Pasif (`disabled`) bir `.sk-btn` düğmesi, aynı düğmenin etkin halinden açıkça soluk görünür: görünürlüğü
  %55'e iner (`opacity: 0.55`), gölgesi yoktur; açık ve koyu temada aynı kural geçerlidir.
- [ ] CB-2 — Pasif birincil düğme (`.sk-btn-primary`, ör. "Kaydediliyor…") da aynı biçimde soluklaşır.
- [ ] CB-3 — Pasif düğmenin üzerine gelindiğinde ya da basıldığında görünümü değişmez (hover/active etkisi yok) ve
  imleç el (pointer) değil, varsayılan oktur.
- [ ] CB-4 — Kural tasarım sisteminin kaynağındadır (`docs/design/design-system/project/components/bundle.css`) ve
  uygulamadaki kopya oradan üretilir (`pnpm --dir web run gen:styles`); uygulama tarafında ekran başına ayrı kural
  yazılmaz.

## Preserved behavior
- [ ] PB-1 — Etkin düğmeler (normal, birincil, hover, active, odak halkası) bugünküyle aynı görünür.
- [ ] PB-2 — Hangi düğmenin ne zaman pasif olduğu değişmez: kaydedilmemiş değişiklikte durum eylemleri ve "PDF indir"
  pasif (spec 0006/0008/0027), kayıt sürerken "Kaydet" pasif; pasif düğmenin ipucuna bağlantısı (`aria-describedby`)
  ve erişilebilir adı aynı kalır.
- [ ] PB-3 — "PDF hazırlanıyor…" durumundaki PDF düğmesi (`aria-disabled`, `disabled` değil) bugünkü görünümünü
  (%60, bekleme imleci) korur ve odağı tutar (spec 0027 AC-9).
- [ ] PB-4 — `scripts/check` yeşil; `check:styles` uygulamadaki kopyanın kaynakla aynı olduğunu doğrular.

## Out of scope
- Yeni bir renk ya da token; düğme boyutu, yazı ve köşe değişmez.
- Pasif bağlantılar (`.sk-nav` `aria-disabled`), alanlar (input), çipler ve sekmeler.
- Hangi düğmenin pasif olduğuna dair kurallar (PB-2) ve B-35 (kaydedilmemiş ipucunun yeri, ayrı iş).
- Görsel regresyon aracı; kanıt önce/sonra ekran görüntüsüdür.

## Öz-eleştiri kararları (hilalnurtinas, spec onayıyla, 2026-12-13)
- **Soluklaştırma oranı %55:** okunur kalır (pasif öğeler WCAG kontrast şartından muaftır, 1.4.3), etkinden
  belirgin ayrılır; mevcut "PDF hazırlanıyor…" %60 ile yakın ama ayırt edilebilir.
- **İmleç varsayılan ok (`not-allowed` değil):** Giriş ve tahsilat ekranlarında bugün pasif düğme için zaten
  `cursor: default` var (`app.css` `.lg`, `.ct`); tek ve tutarlı kural.
- **Kayıt sürerken birincil düğme de soluk:** "Kaydediliyor…" metni işlemi zaten söylüyor; soluk görünüm
  tekrar basılamayacağını gösterir.
- **Kaynakta değişiklik:** kopya elle değiştirilmez (`bundle.css` başlığı), tasarım sistemi tek kaynak.
- Mockup Artifacts'a yayımlanmaz (0007'den beri insan kararı).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
