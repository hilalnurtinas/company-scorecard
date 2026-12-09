# Süreç özelleştirmeleri

> Projeye ait; ANEW'in dosyalarının üstüne uygulanır ve çakışmada bu dosya kazanır. Bu,
> çekirdeğin (`workflows/`, `prompts/`, `scripts/`) yanında ANEW'den gelen şu belgelerdeki
> triyaj ifadelerini de kapsar: `docs/commands.md` ("triage … never automated", "triage … is the
> human's"), `docs/roles/` (reviewer, README), `specs/backlog.md` başlığı ("Nothing lands here
> without that decision" — `auto` kayıtlar bu politikanın kararıdır). Bu dosyalar değiştirilmez
> (`/upgrade` güvenliği). Uygulayan: Claude Code adaptörü. Başka bir AI aracıyla çalışılırsa
> ANEW varsayılanları geçerlidir.
>
> **Kapsam:** feature akışı (`/new-feature` ve onun çağırdığı segmentler) ve CHANGE lane
> (`/change`, `workflows/change-request.md`). **Bug-fix** (`/fix-bug`, `workflows/bug-fix.md`),
> refactor ve incident akışlarında triyaj **insanda kalır**.

## Otomatik triyaj — ADR-0002 (spec 0001)

Karar kaydı: [ADR-0002](decisions/0002-kalici-triyaj-politikasi.md)
(`docs/decisions/0002-kalici-triyaj-politikasi.md`).

Triage policy: auto

`auto` → aşağıdaki kurallar. `human` → ANEW varsayılanı: her review/verify turundan sonra triyaj
insana sorulur. Satırı değiştirmek politikayı açar/kapar; başka ayar yoktur.

**Kim, ne zaman.** Triyajı `/new-feature` ya da `/change` zinciri (ana oturum) yapar — reviewer
alt ajanının raporu geldikten sonra, insan beklemeden. Reviewer salt okunur kalır; üretici yine
kendi işini doğrulamaz (değişmez kural 3).

**Şiddet.** Bulgunun şiddetini yalnız reviewer belirler (Critical / High / Medium / Low / Info,
`prompts/review.md`). Ajan şiddeti **düşüremez**; yükseltebilir, yükseltirse gerekçesini Note
sütununa yazar. Yönlendirmede (karar, tur hakkı, yeniden review) **yükseltilmiş şiddet**
geçerlidir; Finding sütununda `[Medium; reviewer: Low]` biçiminde ikisi birlikte yazılır
(`scripts/status` ilk şiddeti okur, reviewer'ınki görünür kalır). Yükseltme ölçütü: hassas alan
kuralını (`docs/domain.md`, Sensitive areas) veya bir değişmez alan kuralını ihlal eden bulgu en
az **Medium**; bir kabul kriterini bozan bulgu en az **High**.

**Kararlar.**
| Şiddet | Karar | Ne olur |
|---|---|---|
| Critical, High, Medium (her alanda, hassas alanlar dahil) | `real` | Reviewer'ın önerisi ya da ajanın gerekçeli daha uygun önerisi uygulanır; fix turu beklemeden başlar (`prompts/build.md §fixes`). |
| Low, Info | `real` → en fazla 2 tur | Düzeltmeler aynı turun High/Medium düzeltmelerine eklenir. Bir Low/Info bulgunun hakkı, düzeltilmeye çalışıldığı 2 turdur. |
| Low, Info — 2 denemeden sonra bağımsız tur hâlâ raporluyor | `defer` | `specs/backlog.md`'ye kayıt (biçim aşağıda); akış durmaz. |
| Gerçek olmayan bulgu — Low, Info | `noise` | Gerekçe Note sütununa yazılır; gerekçesiz red yoktur. |
| Gerçek olmayan bulgu — Critical, High, Medium | `noise` önerisi → reviewer onayı | Ajan gerekçesini yazar ve kararı **reviewer alt ajanına** (salt okunur, bağımsız) onaylatır; insan beklenmez. Reviewer onaylarsa `noise` (Note: `reviewer onayladı`); reddederse bulgu `real` olur. Üretici Medium+ bir bulguyu tek başına kapatamaz. Onay beklerken satır `investigate` olarak yazılır (Note: `noise önerisi — reviewer onayı bekliyor`); onay sonucu, `investigate` gibi, yeni tur tablosunda gönderme ile yazılır, eski satır değişmez. O bulgunun düzeltmesi sonuca kadar bekler; diğer bulgular yürür. |

**Low/Info turlarının sayımı.** Bir Low/Info bulgunun hâlâ açık olup olmadığına üretici değil,
**bir sonraki bağımsız tur** karar verir: re-review (tur Medium+ içeriyorsa) ya da VERIFY (tur
yalnız Low/Info içeriyorsa — VERIFY bu bulguları da kontrol eder ve açık olanı yeniden bulgu
olarak yazar). Bağımsız tur bulguyu yeniden raporlarsa bir hak harcanmış olur; yalnız Low/Info
içeren 2. fix turu da (hassas alan dışında) VERIFY'a gider; hassas alanda re-review'a gider. 2.
denemeden sonra bağımsız tur bulguyu hâlâ raporluyorsa erteleme, **o turun** triyaj tablosuna
yazılır:
`| F-n [Low] <özet> | defer | = review round 1 F-k; B-<n>; 2 turda çözülmedi |`.

**`investigate`.** Bulgunun gerçek olup olmadığı yeniden üretmeden anlaşılamıyorsa (her şiddet)
karar `investigate` olur → QA yeniden üretir (R-05). Zincir QA alt ajanını (bağımsız, üretici
değil) **kendisi başlatır** ve yalnız sonucunu bekler; insana sorulmaz. QA sonucu (`real` ya da
`noise` — Medium+ noise için reviewer onayıyla) yeni bir tur tablosuna, önceki satıra göndermeyle
yazılır; eski `investigate` satırı değiştirilmez (karar görünür kalır, `scripts/status` yeni turu
okur). Sonra akış kurallara göre devam eder.

**Triyajdaki tek insan beklemesi (R-06).** Triyajda insana yalnız şu durumda sorulur: 3 fix
turundan sonra hâlâ `real` bir bulgu açıksa 4. tur başlamaz, akış durur ve insana **tek** karar
sorusu gelir (ANEW R-06, `prompts/recovery/`). Sınır ANEW'deki gibi **toplam** tur sayısıdır,
bulgudan bağımsızdır: her turda yeni bir Medium+ bulgu çıksa da otomatik bir `fix-4` yoktur.
R-06'nın "continue" seçeneği yalnız **insanın açtığı** ek bir turdur (plana Amendment olarak
yazılır); ajan kendiliğinden açamaz. Durma yalnız açık bir **Medium+** bulgu varsa olur: 3. turdan
sonra açık kalan Low/Info bulgu, tur hakkı dolmamış olsa bile beklemeden `defer` olur (Note: `R-06
sınırı`) ve akış durmaz. Diğer kurtarma rampaları (R-01…R-13) ve değişmez kural 8 aynen
geçerlidir.

R-06 durması triyaj tablosuna şöyle yazılır:
`| F-n [Medium] <özet> | real | = review round 3 F-k; R-06 sınırı: 3 fix turu doldu, akış durdu |`.
Bu durumda `scripts/status` yine "FIX ROUND" gösterebilir (çekirdek metin); bu, fix-4 önerisi
değildir — sonraki adım insanın R-06 kararıdır.

**Aynı bulgu.** Re-review raporları bulguları her turda yeniden numaralar. Bir bulgu, önceki
turdaki bir bulguyla aynı dosya:satır bölgesinde ve aynı konudaysa "aynı bulgu"dur; ajan bunu Note
sütununda önceki turun türü ve numarasıyla (`= review round 1 F-3`, `= VERIFY round 1 F-2`) yazar;
gönderme hep Note sütunundadır. Tur hakları (Low/Info için 2) bu zincir üzerinden sayılır.

**Yeniden review.** ANEW kuralı aynen: Medium veya üstü bulgu içeren bir fix turu yeniden review'a
gider; yalnız Low/Info içeren tur (veya yalnız belge değiştiren tur) VERIFY'a geçer. Hassas alanda
her tur yeniden review'a gider (`workflows/README.md`, Sensitive areas).

**Triyaj kaydı.** Planın `## Triage` bölümüne, ANEW biçiminde (`scripts/status` okur):

```
### Review round <n> — auto (ADR-0002), <YYYY-MM-DD>
| Finding | Verdict (real / noise / defer / investigate) | Note (fix commit, rationale, B-<n>, A-<n>) |
|---|---|---|
| F-1 [High] <özet> (<dosya:satır>) | real | fix-<k>; <seçilen öneri, gerekçe> |
```

VERIFY turları aynı tabloyla, başlığı `### VERIFY round <n> — auto (ADR-0002), <YYYY-MM-DD>`
olarak yazılır (`specs/plans/TEMPLATE.md`, Triage).

Şiddet Finding sütununda köşeli parantezde yazılır: reviewer'ın verdiği haliyle, yükseltilmişse
`[<yeni>; reviewer: <eski>]`. Temiz tur: yalnız başlık, satırsız. `scripts/status`'un "then TRIAGE
— human" satırı bu politikada "ajan triyajı" demektir.

**Backlog kaydı (otomatik erteleme).**

```
- **B-<n>** — <bulgu> — Source: spec <NNNN>, <review|VERIFY> round <n> (<dosya:satır>) — Severity: <…>
  — Recommendation: <reviewer'ın önerisi, aynen> — Deferred by: auto (ADR-0002), <YYYY-MM-DD>, <2 turda çözülmedi | R-06 sınırı>
```

`Source` turu, bulgunun **ertelendiği** turdur (ilk raporlandığı tur Note'taki gönderme zincirinde
durur). Gerekçe: tur hakkı dolduysa `2 turda çözülmedi`, toplam tur sınırı yüzündense `R-06
sınırı`.

Proje sahibi `auto` kayıtlarına sonra toplu karar verir.

**VERIFY.** Kanıtsız kalan bir kriter bulgudur ve aynı kurallarla işler: eksik kanıtı (test,
gözlem) tamamlayan düzeltme otomatik yapılır. Bu bulgunun şiddetini **QA** yazar (VERIFY'da
reviewer'ın yerini QA tutar; ajan şiddet atamaz). QA yazmamışsa şiddet **Medium**, kriter hassas
alandaysa **High** sayılır. Bir kriteri kapsamdan çıkarmak (R-08, `→ moved to`) **otomatik
yapılmaz**: ship kapısında insana öneri olarak sunulur (ANEW-0012).

**Kalan insan kapıları.** Spec onayı, plan onayı, ship. "Temiz" review'da triyaj onayı da bu
politikadadır: akış doğrudan VERIFY'a (veya one-pass review'da SHIP'e) geçer.

**Ship kapısı özeti.** Ship mesajı, bu spec'in tüm otomatik triyaj kararlarını (tur, bulgu,
şiddet, karar, tek satır gerekçe) ve bu spec'ten `auto` ertelenen backlog kayıtlarını listeler;
**Medium+ `noise` kararlarını ayrı bir başlıkta** gösterir. Mesaj **tek karar** sorar: ship.
Kapsamdan çıkarma önerisi varsa ayrı bir soru değil, bu kararın seçeneklerinden biridir (ör. "ship
· AC-n'yi B-<n>'e taşıyarak ship · ship etme").

## Paralel yürütme — ADR-0003 (spec 0002)

Karar kaydı: [ADR-0003](decisions/0003-paralel-worktree.md)
(`docs/decisions/0003-paralel-worktree.md`).

**Plan eki.** Planda birbirinin dosyalarına dokunmayan adımlar varsa plan, `## Ordered steps`
bölümünden sonra şu bölümü ekler (ANEW plan şablonu değişmez; ek burada tanımlıdır):

```
## Parallel groups
| Grup | Adımlar | Dosya kümesi |
|---|---|---|
| G1 | 1, 2 | `src/A/…`, `tests/A/…` |
| G2 | 3 | `src/B/…` |
```

Tek grup varsa bölüm yazılmaz ve plan sırayla yürür. Plan onayı gruplamayı da onaylar; 2 veya
daha fazla grup varsa paralel yürütme varsayılandır.

**Ayrıklık.** İki grubun dosya kümesi kesişirse (aynı dosya ya da biri diğerinin klasörü) plan
**onaya sunulmaz**: zincir planı düzeltir (adımları yeniden gruplar ya da grupları birleştirir).
Reviewer da plan uyumunu incelerken kümelerin ayrıklığını kontrol eder.

**Worktree yaşam döngüsü** (her grup için, zincir yürütür):
0. Hazırlık: zincir özellik dalını (`feature/<NNNN>-<ad>`, `docs/git.md`) açar; bu dalı checkout
   etmiş ağaç **birleştirme ağacı**dır — tek spec yürürken ana çalışma ağacı, bağımsız spec'ler
   paralel yürürken (bir spec'in BUILD'i başlarken `git -C "$ANA" branch --show-current` ne
   `main` ne de bu spec'in kendi özellik dalı `feature/<NNNN>-<ad>` ise — ana ağaç başka bir işle,
   başka bir spec'in birleştirme ağacı ya da bir `fix/`/`trivial/` dalıyla meşguldür) o spec'in
   kendi worktree'si
   (`"$ANA/../company-scorecard-wt/<NNNN>"`). `$ANA` her zaman **ana çalışma ağacının** köküdür
   ve hangi worktree'den koşulursa koşulsun aynı sonucu verir:
   `ANA="$(dirname "$(git rev-parse --path-format=absolute --git-common-dir)")"`.
1. Aç: `git worktree add "$ANA/../company-scorecard-wt/<NNNN>-<grup>"
   -b feature/<NNNN>-<ad>-<grup> feature/<NNNN>-<ad>` — başlangıç noktası **her zaman özellik
   dalı**; yol ana çalışma ağacının kökünden (`$ANA`) türetilir, worktree **repo klasörünün dışında** kalır (ör. dal
   `feature/0004-musteri-G1`). Claude Code'un `isolation: worktree` özelliği kullanılmaz (repo
   içinde açar).
2. Builder: ayrı bir alt ajan, yalnız o grubun adımlarını, yalnız worktree'nin mutlak yolunda
   çalışarak yapar (`prompts/build.md`, commit'ler `[plan NNNN/<adım>]`); başka yola yazmaz.
   `prompts/build.md`'ye karşı istisnalar (bu dosya kazanır): grup builder'ı **yalnız kendi dosya
   kümesine** yazar — spec ve plan dosyalarına (`Status`, `## Build evidence`) yazmaz, doğrulama
   satırlarını raporunda döndürür; yalnız `check --fast` (ve tek test) çalıştırır, tam `check`
   builder'da koşmaz. Spec'i `In progress` yapmak (commit: `chore(spec): <NNNN> In progress
   [plan NNNN/<planın ilk adım no'su>]`) worktree'ler açılmadan önce, `## Build
   evidence` satırını yazmak birleşik dalda tam `check`'ten sonra **zincirin** işidir.
3. Birleştir: tüm grupların builder'ları bitince zincir, birleştirme ağacının temiz olduğunu
   doğrular — ölçüt **izlenen dosyalarda değişiklik yok** (`git status --short
   --untracked-files=no` boş); izlenmeyen dosyalar (ör. başka spec taslakları) engel değildir.
   **Küme doğrulaması:** her grup birleştirilmeden önce `git diff --no-renames --name-only
   <özellik-dalı>...<grup-dalı>` çıktısındaki her yol, planda o grubun dosya kümesinin içinde
   olmalıdır; dışına taşan tek bir yol varsa o grup birleştirilmez, durur ve R-07 (plan sapması)
   ile insana tek soru gelir — çakışma üretmeyen küme dışı yazmalar böylece sessizce birleşmez.
   Diğer gruplar birleşmeye devam eder. Onaylı Amendment kümeyi genişletirse kümelerin ayrıklığı
   yeniden kontrol edilir; devam yolu "Çakışma"daki gibidir. Kümeyi genişletmezse küme dışı yazma
   grup dalında geri alınır ve grup yeniden birleştirilir; ayrıklık bozulursa plan "Ayrıklık"taki
   gibi yeniden gruplanır (yeni plan onayı).
   `--no-renames` şarttır: rename tespiti açıkken küme dışından taşınan bir dosyanın kaynak yolu
   (silme) listede görünmez.
   Grup dalları özellik dalına **plan sırasıyla** alınır; commit `check`'in kendi çıkış koduna
   bağlıdır (`docs/git.md`): `git merge --no-ff --no-commit <grup-dalı>` → `check --fast` →
   yalnız yeşilde `git commit -m "chore(merge): <grup> [plan NNNN/<grup>]"`. Bu commit
   `docs/git.md`'nin "yalnız adı verilen yollar" kuralının istisnasıdır: git kısmi birleştirme
   commit'ine izin vermez; yukarıdaki izlenen dosya temizliği kontrolü kuralın yerini tutar. Plan
   onayı `[plan NNNN/<grup>]` birleştirme commit'lerini de kapsar. Kırmızıda
   `git merge --abort`, o grup durur ve R-02 (kırmızı test) / R-04 (gerileme) uygulanır. Hepsi
   birleşince tam `check`; kırmızıysa aynı rampalar.
4. Kaldır: yalnız **birleşmiş** grubun worktree'si (`git worktree remove <yol>`) ve dalı
   (`git -C <birleştirme ağacı> branch -d <grup-dalı>`, **`-D` asla**) kaldırılır — `-d` dalın
   o ağaçta checkout edilmiş özellik dalına birleştiğini denetler; başka bir ağaçtan koşulursa
   (o ağacın HEAD'i birleşmeyi içermiyorsa) "not fully merged" ile reddedebilir. İzin reddedilirse akış durmaz; kalan worktree
   ship özetinde listelenir ve insana kaldırma komutu verilir. Bağımsız spec'ler paralel
   yürürken açılan **spec worktree'si** (adım 0) o spec'in ship birleştirmesinden sonra aynı
   şekilde kaldırılır (`git worktree remove "$ANA/../company-scorecard-wt/<NNNN>"`, ardından
   özellik dalı, güncel `main`'i checkout etmiş ana ağaçta `git -C "$ANA" branch -d
   <özellik-dalı>`; `$ANA` `main`'de değilse — ana ağaç başka bir işle (başka bir spec'in
   birleştirme ağacı ya da bir `fix/`/`trivial/` dalıyla) meşgulse — silme o
   ağaç `main`'e dönene kadar ertelenir ve ship özetinde listelenir); red durumunda yine ship
   özeti + komut. İş bitince
   `git worktree list` yalnız ana çalışma ağacını gösterir. Ship squash-merge ile yapıldıysa (`docs/git.md`, Pull
   requests) `git branch -d` dalı "not fully merged" diye reddeder; o zaman dal silinmez, ship
   özetinde listelenir ve silme kararı insana kalır (`-D` yine asla).

**Çakışma.** Birleştirme çakışırsa zincir `git merge --abort` yapar; o grup durur ve R-07 (plan
sapması) ile insana **tek** soru gelir — ayrık kümelere rağmen çakışma planın yanlış olduğunu
gösterir. Diğer gruplar birleşmeye devam eder. Durdurulan grubun worktree'si ve dalı korunur.
Devam yolu: onaylı Amendment (A-n) → aynı worktree'de özellik dalı grup dalına alınır ve çakışma
çözülür → grup yeniden birleştirilir (adım 3). Review tüm gruplar birleşince yapılır.

**Eşzamanlılık sınırı.** Aynı anda en fazla **3** alt ajan çalışır: builder, reviewer ve QA
toplamı. Fazlası kuyruğa alınır (FIFO) ve biri bitince başlar. Sayaç ve kapı kuyruğu **tek bir
zincir oturumunun** içindedir: paralel spec'ler aynı `/new-feature` (ya da `/change`) oturumundan
yürütülür; ayrı oturumlar birbirinin sayacını göremez, bu yüzden paralel iş ayrı oturumlara
bölünmez.

**Bağımsız spec'ler.** Birbirine bağımlı olmayan spec'ler aynı anda yürüyebilir; her biri kendi
özellik dalında ve kendi worktree'sinde. Aynı anda gelen insan kapıları **kuyruğa** girer: her
mesajda tek karar, spec numarası sırasıyla.

**Review.** Gruplar başına değil: tüm gruplar birleştikten sonra özellik dalının tamamı üzerinde
**bir kez** yapılır; otomatik triyaj (ADR-0002) bu review'a uygulanır.

## Mockup ve arayüz kalitesi — ADR-0004 (spec 0003)

Karar kaydı: [ADR-0004](decisions/0004-mockup-artifacts.md)
(`docs/decisions/0004-mockup-artifacts.md`). Tasarım sistemi:
`docs/design/design-system/project/README.md` (artifact: https://claude.ai/artifact/RrWw5vhGUeyvucUexRH6nu, özel). Mockup klasörü: `docs/design/mockups/`.

**Arayüzlü spec.** "User experience" bölümü "none" ile başlamayan her spec. CHANGE hattında
(`specs/TEMPLATE-mini.md`) `- Design:` satırı bir arayüz değişikliği gösteren mini-spec de
arayüzlüdür: mockup'ı mini-spec'in kendi numarasıyla `docs/design/mockups/<mini-spec no>/` altına
yazılır ve Design satırı aşağıdaki `Mockup: … · kaynak: …` biçimini alır. Ship edilmiş bir spec'in
mockup'ı değiştirilmez; değişiklik yeni mockup'ta yaşar.

**Mockup (ANALYZE, Analyst).** Spec yazılırken, onay kapısından önce:
1. Tasarım sistemini kullanan **tek** bir HTML mockup üretilir; spec'teki her ekran ve her durum
   (boş, yükleniyor, hata, başarı, yetki yok — spec'te listelenenler) dosya içinde bir sekmedir.
   Veriler uydurma ve Türkçedir; gerçek bir şirketin adı veya markası kullanılmaz.
2. Kaynak `docs/design/mockups/<NNNN>/index.html` olarak yazılır, spec taslağıyla aynı commit'te
   commit'lenir (onaya sunulmadan önce commit'li olmalıdır) ve Claude Artifacts'a **özel** olarak
   yayımlanır.
3. Spec'in "User experience" bölümündeki Design reference satırı:
   `Mockup: <artifact bağlantısı> · kaynak: docs/design/mockups/<NNNN>/index.html`.
3a. Karne ekranının mockup'ı 390×844'te mobil düzeni de gösterir (yan menü üst şerit, kahraman
   kartlar 2×2 — tasarım sistemi `Sidebar`, `KpiCard`).
4. Mockup, spec onay kapısında spec'le **birlikte** gösterilir; spec onayı mockup onayıdır.
   Mockup'ı olmayan arayüzlü spec onaya sunulmaz. Onaydan sonra mockup değişirse bu bir spec
   değişikliğidir (R-08).
5. Mockup üretilemiyorsa (araç yok, ortam açığı) spec Draft kalır; durum spec'in "Constraints"
   bölümüne `[NEEDS CLARIFICATION: mockup üretilemedi — <neden>]` olarak yazılır (R-13) ve insana
   söylenir. Taslak ile mockup'ın birlikte commit'i plan öncesidir: mesaj
   `docs(spec): <NNNN> <ad> taslağı ve mockup` (plan referansı yok, plan henüz yok).

**Ekran görüntüsü (VERIFY, QA).** `docs/testing.md` "Evidence for UI criteria" aynen; ek olarak:
- Araç: Playwright (`pnpm dlx playwright`), headless; betik ve görüntüler oturumun scratchpad
  dizininde, repo ve `check` dışında.
- Boyutlar: masaüstü 1440×900; karne ekranı ayrıca mobil 390×844.
- Her ekran ve durum için hem gerçek ekranın hem mockup sekmesinin (`index.html#<ekran>-<durum>`,
  `docs/design/mockups/README.md`) görüntüsü aynı boyutta alınır.

**Yapısal kontrol listesi** (sabit; her ekran × durum için):
1. Bölgeler ve sıraları (yan menü, üst çubuk, kahraman kartlar, tablo, yan panel) mockup'la aynı.
2. Başlık ve etiketler alan sözlüğüne uygun (`docs/domain.md`; ör. "Tahsilat", "Teklif Hattı").
3. Spec'te listelenen her durum var ve mockup'taki içerik/mesajla aynı anlamda.
4. Rozet renkleri durumla eşleşiyor — tek kaynak:
   `docs/design/design-system/project/components/Badge/README.md` eşleme tablosu.
5. Tutar biçimi: kurumun para birimi (v1: `₺`), tr-TR, bin ayracı; aşağıda istisnası sayılmayan
   her yerde kuruşsuz (`docs/domain.md` BR-15) — tabloda ve özet kartlarda tam tutar, kuruşsuz
   (`₺395.000`); formda girildiği ve saklandığı gibi kuruşlu, sembolsüz (`1.250.000,50`, spec 0006
   Req 3); salt okunur panel ayrıntısında ve Sürümler listesinde sembollü, kuruşlu tam tutar
   (`₺1.250.000,50`; mockup 0006–0008); yalnız karnenin kahraman
   kartlarında kısaltma: tr-TR compact sayı (`Intl.NumberFormat('tr-TR', {notation: 'compact',
   maximumFractionDigits: 1})`) ve sembol **önde** — `₺4,5 Mn`, `₺3,3 Mn`, `₺612 B`.
6. Boş ve hata metinleri mockup'taki metinle aynı anlamda; teknik ayrıntı göstermiyor.
7. Mobil (karne, 390×844): dört kahraman sayı yatay kaydırmasız okunuyor.

Her sapma bir VERIFY bulgusudur; şiddeti otomatik triyajın VERIFY kuralına göredir (bu dosya,
"Otomatik triyaj" → VERIFY) ve otomatik triyaja (ADR-0002) girer. Piksel farkı bulgu değildir.

**Ship galerisi.** Ship kapısında mockup ↔ gerçek ekran yan yana, ekran × durum başına bir satır
olan **özel** bir Artifacts sayfası; bağlantısı ship mesajındadır. Galeri ve görüntüler repoya
girmez. Ship onayı görsel değerlendirmeyi de kapsar (`docs/testing.md`).

**Temizlik.** Ship sonrası görüntü dizini silinir; izin reddedilirse dizin ship özetinde
listelenir.
