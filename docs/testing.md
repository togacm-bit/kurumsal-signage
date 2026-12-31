# Testing

> **Template — filled during bootstrap.**

## The contract
- Every acceptance criterion maps to at least one test (criterion ↔ test map lives in the plan).
- Tests assert **behavior**, not implementation details or mere status codes.
- The whole suite runs inside `scripts/check` — one command, everywhere.

## Frameworks & layout
- **Backend Birim Testleri:** `xUnit` + `FluentAssertions` (`backend/tests/Unit/`), `[fast]` profilinde çalışır (`Category!=Integration`).
- **Backend Entegrasyon Testleri:** `WebApplicationFactory` + Docker PostgreSQL / Testcontainers (`backend/tests/Integration/`), `full` profilinde çalışır (`Category=Integration`).
- **Frontend Bileşen Testleri:** `Vitest` + `React Testing Library` (`frontend/src/**/*.test.tsx`), `[fast]` profilinde çalışır (`vitest run` ile tek seferlik).
- **Deterministik Test Modu:** Testlerde `TimeProvider` ile sabit saat (`Europe/Istanbul` zaman dilimi), sabit locale (`tr-TR`), sabit seed ve CSS `prefers-reduced-motion: reduce` / animasyon kapalı bayrağı kullanılır.

## What must be tested
- Tüm iş kuralları (`BR-1`…`BR-7`), domain değişmezleri (özellikle `Görüntüleyici` mutasyon reddi, `ConsentLog` / `AuditLog` append-only davranışı, `Kazasız Gün Sayacı` hesaplaması) ve yasak bağımlılık kuralları.
- UI kabul kriterleri bileşen testleriyle kanıtlanır (signage yatay/dikey yerleşim, mobil katılımcı soru yanıtlama, KVKK onay akışı).
- E2E testi yoktur; bunun yerine full profilde ince bir tarayıcı smoke adımı (`browser-smoke`, spec 0037) gerçek headless Edge'de 8 kritik akışı 3 viewport'ta stub API ile koşar (aşağıda "Tarayıcı smoke adımı"). Playwright veya başka bir tarayıcı kütüphanesi eklenmez; CI'da tarayıcı yoksa gereksinim ADR ile karara bağlanır.

## Test layers
1. **The cheapest test that proves the criterion.** Unit first, then component or integration
   (UI states render in component tests), and a browser end-to-end test only for what no lower
   layer can prove. A test sits at the lowest layer that fails for the right reason.
2. **e2e is optional, and budgeted.** ANEW does not require end-to-end tests. A project that
   has them names at bootstrap the few critical journeys they cover and a budget (journeys and
   minutes, under "What must be tested"). Over budget, no e2e test is added: the next test goes a
   layer down, or an existing one moves down.
3. **What exists runs in check.** Every test, e2e included, is a check step — slow suites
   full-only (Two speeds). A suite outside check costs its upkeep and proves nothing: it is never
   evidence, and nobody sees it break.
4. A UI criterion also needs a screenshot against the spec's User experience (Evidence for UI
   criteria). The agent captures it and the human judges it at SHIP. The screenshot is no reason
   for an e2e test: the states are tested at the lowest layer that can (rule 1).

## Protected-tests rule
Weakening asserts, deleting, or skipping tests to reach green is forbidden. A red test triggers
`prompts/recovery/red-test.md` (R-02) — first decide what is wrong: code, test, or spec.

**Lists that grow.** A list that later work extends (navigation, menus, report columns):
- its test asserts what its criterion needs — the items it adds, in order where order matters —
  not the whole list, unless the exact list is the behavior;
- when a shipped test pins an exact list and a criterion of the new spec adds an item, adding
  that item to the expected list is an allowed edit: it removes no expectation. It is on the
  plan's file list and named in the commit message; no spec revision is needed;
- except where the list's exactness is itself the behavior — an allow-list (roles, permissions,
  accepted values: "nothing else is accepted") or any list in a sensitive area (`docs/domain.md`).
  There an added item removes the expectation that it is refused, so that change is its own
  mini-spec (CHANGE lane, `workflows/change-request.md`) — even when a feature spec needs it —
  with `Supersedes: <NNNN>/AC-x` naming the shipped criterion; the shipped spec stays as it is;
- removing or loosening an expectation stays forbidden, and reordering an exact list changes
  behavior — it needs the criterion that orders it.

## Characterization tests
Before refactoring untested code (`workflows/refactor.md`) and for brownfield change requests
(`workflows/change-request.md`, Preserved behavior), pin the current behavior first — warts
included. They are written from observation, not from what the code "should" do.

## Evidence for UI criteria
A screenshot is evidence for a UI criterion; for change requests, before/after screenshots that
also show the preserved behavior. Tests prove the states (Test layers 1); the screenshot is the
human's visual sign-off.

**The agent captures, the human looks.**
1. **Capture.** The session running VERIFY captures one screenshot per screen and state listed in
   the spec's User experience:
   - with a scripted, headless browser (the tool is the project's choice);
   - with the app in its deterministic mode (Determinism) and its data stubbed;
   - with the capture script from the repo (`scripts/visual/capture.js`, see Visual gallery
     harness below) and the images outside the repo and outside check, in a temporary directory
     that is deleted after the SHIP gate. They are never stored in the repo (Evidence policy).
2. **Look.** The SHIP gate shows them as one gallery (state → image). The ship approval covers
   looking at them; it is not a separate decision. The evidence table records `S-1…S-n
   agent-captured, judged by <name> at SHIP, <date>`.
3. **PR.** With a PR, the human may attach the screenshots before the gate closes; without one,
   the gate is enough.
4. **Fallback.** A human captures a state only when the agent cannot reach it (a real device, an
   external system), and the table says so.

A screenshot proves a criterion only against the spec's "User experience": every state it lists
(empty, loading, error, success, no permission), compared with the linked design if there is one.

## Visual gallery harness
`scripts/visual/` holds the reusable, deterministic capture harness for the education and signage
screens: a local mock server (`mock-server.js`) that serves `frontend/dist` and stubs every API per
scenario state, a scenario catalog (`scenarios.js`, S-1…S-35) covering the states in the spec's User
experience, and the headless Edge/CDP capture CLI (`capture.js`).

- `node --test "scripts/visual/*.test.js"` runs in `./scripts/check` (`visual-harness`, fast)
  and needs no browser; the selector picks up every `*.test.js` in `scripts/visual/` (`harness.test.js`,
  `smoke.test.js`).
- `node scripts/visual/capture.js [--only name1,name2] [--out <dir outside the repo>] [--edge <path>]`
  builds on `frontend/dist`, starts the mock server on an ephemeral `127.0.0.1` port, launches Edge
  headless, and writes one PNG per scenario to a temporary directory (default under the OS temp
  directory, deleted after the SHIP gate). It prints `TEXT <name> | …` (fails when a scenario's
  expected marker text is missing) and `MEASURE <name> {…}` overflow metrics for the measured
  scenarios (390 px mobile and 1440 px desktop). It never writes inside the repository and refuses
  an `--out` inside it.
- Requires Node 22+ (global WebSocket) and a local Microsoft Edge (`--edge` or `EDGE_PATH` override
  the default lookup).
- **Open media channel scenarios (S-24…S-34):** the mock server serves the open channel API state
  and, only for those scenarios, injects the same-origin `/__visual-media.js` script that sets
  `window.__KS_VISUAL_MEDIA__`. The frontend adapter factory (`createMediaAdapter`) then returns
  the deterministic visual stub instead of the LiveKit adapter: synthetic video/audio tracks come
  from a canvas stream and WebAudio with no LiveKit server, network, camera or microphone, and
  `audioBlocked` scenarios make `HTMLMediaElement.play()` reject so the "Sesi aç" control renders
  deterministically. In normal app runs the flag is absent and the real LiveKit adapter is used.
  The capture CLI freezes `Date.now()` (fixed signage clock) and allows video autoplay in headless
  Edge so screenshots repeat run to run; audio blocks still come from the scenario preload.
- Adding a scenario: append an entry to `scenarios.js` (`name` as `S-<n>-<slug>`, `state`, `role`,
  `url`, `width`, `height`, optional `mobile`, `measure`, `title`/`body`, `action.clickText`,
  `scrollTo` (selector scrolled to the top before the screenshot), `expectedText`, and for open
  media `media` with `local { key, kinds }`, `remote [{ key, kind }]` and `audioBlocked`), add its
  state key to `STATE_KEYS`, and add the matching response branch in `mock-server.js`;
  `harness.test.js` fails if a scenario's `state` is missing from `STATE_KEYS`.

## Tarayıcı smoke adımı (full profil)

`./scripts/check` full profili `browser-smoke` adımını koşar (`--fast` profili bu adımı koşmaz).
Adım derlenmiş `frontend/dist`'i yerel stub API ile gerçek headless Edge'de açar ve
`scripts/visual/smoke-catalog.js` kataloğundaki 8 kritik akışı 3 viewport'un her birinde
(1440×900 pano, 390×844 mobil, 1920×1080 signage) — 24 koşu — çalıştırır: J-1 giriş ve rol ana
sayfası, J-2 eğitmen canlı eğitim sunumu ("Sonraki"/"Önceki"), J-3 eğitmen yeni oturum başlatma,
J-4 katılımcı eğitime katıl/ayrıl, J-5 katılımcı canlı sınav cevabı, J-6 katılımcı medyası
"Sesi aç", J-7 signage canlı yayın görünümü (salt-okunur), J-8 signage medyası "Sesi aç".

- Her koşuda yatay taşma olmadığı (`scrollWidth <= innerWidth`, 1 px tolerans, sağ kenarı aşan
  görünür öğe yok; başlangıç ve son durum), beklenen metin/seçici işaretçilerin görünür olduğu ve
  etkileşimli akışlarda temel etkileşimin (doldur, etiketle seç, tıkla) beklenen durumu
  ürettiği doğrulanır; J-7 ekranın etkileşim denetimi sunmadığı da kanıtlanır. Koşu başına temiz
  tarayıcı bağlamı açılır (`localStorage`/cookie sızmaz), saat sabitlenir; medya akışlarında
  sesi otomatik başlatma deterministik olarak engellenir, "Sesi aç" tıklamasıyla açılır.
- Çalıştırma: `node scripts/visual/smoke.js [--only J-1,J-4] [--edge <msedge yolu>] [--dist <dizin>]`
  (Edge yolu `EDGE_PATH` ile de verilebilir; Node 22+ gerekir). Kırmızıda `FAIL J-n@<viewport> — <sebep>`
  satırları basılır ve adım exit 1 döner; geçerli koşu `PASS J-n@<viewport> iw=… sw=… son_sw=…` yazar.
  `--check` Node 22+ (global `WebSocket`) desteğini ve tarayıcı bulunabilirliğini sınar;
  `scripts/check.conf` ön koşulu
  `requires browser-smoke: node scripts/visual/smoke.js --check` budur — Node 22+ veya tarayıcı
  yoksa adım atlanmaz, check kırmızı olur (ortam boşluğu, R-13). Yeni bağımlılık yoktur; CI ortamında
  tarayıcı bulunmuyorsa Playwright ekleme veya CI'a tarayıcı kurma kararı ADR'ye bağlıdır.
- Katalog ve yargı kuralları (`smoke-rules.js`) tarayıcısız olarak `smoke.test.js` ile
  `visual-harness` adımında kanıtlanır; `STATE_KEYS` katalog durumlarına ek olarak smoke
  state'leri `smoke-catalog.js` içindeki `SMOKE_STATE_KEYS`'ten gelir.

## Evidence policy
1. **Evidence is referenced, not stored.** Each acceptance criterion's evidence is a pointer: the
   test's name and the command that reproduces it (`./scripts/check`). The criterion ↔ evidence
   table in the spec/plan is the only evidence artifact that lives in the repo.
2. **Reproducible evidence is never filed.** No saved check output, console dumps, coverage reports
   or log copies in the repo — git history and CI runs already archive every execution.
3. **Non-reproducible evidence** (a human-captured screenshot, a one-off measurement, an
   external-system confirmation) goes into the pull request (description or attachment), or,
   with no PR, is shown at the SHIP gate; the evidence table links to it or names it. It is the
   exception, not the rule. Agent-captured screenshots follow Evidence for UI criteria.
4. **Never clone or copy the repository inside its own working tree.** Clean-clone verification
   runs in a temporary directory outside the repo; only the one-line result (command + green/red)
   is recorded in the evidence table. The clone is always deleted, never kept.
5. **There is no `evidence/` (or `.evidence/`) directory in this workspace.** An agent that feels
   the need to create one is about to violate rule 1. `scripts/doctor` warns on both violations.

## Resource hygiene
1. **A check run leaves nothing running.** No survivors of any kind: build/compile daemons,
   package-manager services, test hosts and parallel workers, watch modes, browsers, the application
   under test, containers or emulators started for the run. Agents run check an order of magnitude
   more often than humans; per-run residue compounds into machine starvation.
2. **The residue test** (the rule's definition, not advice): run `./scripts/check` twice back to
   back; after each run, no process that check started is still alive. `./scripts/residue` runs
   it (`--fast` for the fast profile) and judges every new survivor by its parent chain:
   - an orphan (parent gone, or handed to init or a subreaper) is check's, named with its
     command line;
   - a process under a live parent from before the first run (another session, an OS service)
     is listed as "not from check" with its parent and never fails the test, so no idle machine
     is needed. The known limit: work a step hands to a process that ran before the first run
     (an earlier daemon, a browser a URL opener reuses) counts as not from check too.
   Memory is reported, not judged. Kernel threads (`[kworker/…]` on Linux) are left out: no step
   can start one. Zombies still count. The agent runs both profiles whenever `scripts/check.conf`
   changes. That is part of BUILD's Done, never an acceptance criterion. The gate shows one line,
   `Residue: clean (fast + full)`. A human decides only on RESIDUE FOUND, given the leaking step
   and a proposed fix.
3. Warm-process caches trade memory for speed for humans who build rarely; with an agent, trade the
   seconds back for a flat memory profile.
4. Interactive modes (watchers, dev servers, REPLs) never belong in check. e2e, where a project
   has it, runs single-worker and headless by default; one component owns the app-under-test
   lifecycle — started for the run, stopped at the end, including on failure and timeout.
5. **Data counts too.** Every run starts from a known state: what a run writes — database rows,
   files, queues, uploaded objects — never reaches the next run, also after a run killed halfway.
   Use a fresh database (or schema) per run, or seed and clean up inside the same step, keeping its
   exit code. The residue test measures processes and memory only; tests that pass on a clean state
   and fail on a used one are this rule failing, not the code (R-02, environment first).

## Two speeds, one contract
1. `./scripts/check` is still the one way to ask "is this good?"; `--fast` is a speed of the
   contract, not a second contract.
2. **Fast green is a working state; only full green is evidence.** Per step, per finding, per
   iteration → `--fast`. Segment exits, PROVE steps, recovery-ramp exits, the verify table and CI
   → `CHECK GREEN (full, …)`. `scripts/doctor` warns when a shipped spec, or in CI the pull
   request description, shows `CHECK GREEN (fast, …)` and no `(full, …)`.
3. Fast: compile and the quick tests (unit, lint). Full only: long integration suites, e2e, and
   any single step over ~a minute — the minute is a per-step threshold, not a total for the fast
   profile; fast has no fixed total. Bootstrap decides per stack and tags the steps `[fast]` in
   check.conf. When fast grows too long to iterate with, take steps out in this order: lint
   first, then formatting, then unit tests; compilation stays longest.
4. **Split a test step by a selector, never by a list.** The fast step selects with a filter
   (a category, trait, tag or namespace) and the full-only step runs the same filter inverted,
   so "fast ∪ the rest = every test" holds by construction: a test added later still runs in
   one of them. Splitting by naming projects or files leaves a silent hole — a new one that is
   not added to check.conf runs in neither profile while check stays green.
5. Durations come from check itself (`<== <step> (n s)` per step, the total in the green line).
   Decide a split, or report a profile's duration, on the median of at least 3 runs — single
   runs vary too much to decide on.
6. **A full green is evidence for its commit — run it once.** When `CHECK GREEN (full, …)` exists
   for the exact commit at hand (the builder's handoff, or a CI run), review, verify and the gates
   cite it — the line, plus the CI run link and its commit SHA, which must equal HEAD — instead of
   running full again. A new commit needs a new full run — with one exception: a commit whose
   diff against the commit with the cited full green touches only `specs/` (the ship commit:
   spec moved to done/, criteria ticked, evidence table, scorecard) inherits that green — once
   `./scripts/doctor --strict` has judged the ship itself before it is committed, output shown
   (the inherited green never saw the move or the ticks). The evidence names both SHAs and the
   proof: `git diff --name-only <green-sha> HEAD -- . ':!specs/'` prints nothing (a tree diff;
   the green commit need not be an ancestor, e.g. after a squash-merge).
7. **Writing one test runs that test.** While writing or fixing a single test, run it alone with
   the test tool's own filter, without the suites that depend on it. That is authoring, never
   evidence; `scripts/check` stays the way to ask "is this good?". Repeat runs are for the
   flaky-test hunt only (R-03).
8. **Before a push, run the touched area.** `--fast`, plus the full-only tests that cover what
   changed (the touched module's integration tests; the touched journey's e2e test, if there is
   one), selected with the test tool's own filter. Failures that only show against real
   infrastructure or in a real browser then surface in minutes, not after a CI round, a review
   and a triage. Like rule 7 this is authoring, never evidence. When CI runs the full profile on
   the pushed commit, that run is the full green (rule 6): do not also run full locally before
   pushing.
9. **A step states what it needs of the machine.** A step that needs a toolchain version, a
   container runtime or a service gets `requires <step>: <command>` in check.conf — a command the
   project writes, exit 0 = met; ANEW names no tool (ANEW-0011). check runs them before the first
   step (unmet → red, never skipped); doctor says which profile this machine can run. A profile
   that cannot run here is decided at bootstrap or plan time, not found at BUILD's end (R-13).

## Determinism
Flaky tests are fixed, not retried or skipped — see R-03. Evidence of a fix: 5 consecutive green runs.
An infrastructure failure outside the tests (mirror timeout, lost runner) is not a flake: rerun
only the failed jobs and write the cause down (R-03 tells the two apart).

**The app under test runs in a deterministic mode.** Animations and transitions are off; the
clock, time zone, locale and random seeds are fixed; third-party services are replaced by stubs.
A test that measures or asserts while an animation runs is waiting on time, not on state — its
result depends on the machine's speed. Turn motion off in both places the stack offers: the test
tool's setting (e.g. a reduced-motion preference) and the app's own switch for test builds.
Bootstrap records how this stack does it under "Frameworks & layout"; a decision that is not
obvious gets an ADR.
