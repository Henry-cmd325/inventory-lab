# Experiment log

One row per run, newest first. "Corrections" counts how many times a human had to step in.

| Date | Run | Agent | Factory version | Feature | AOT build | Tests | Mutation score | Time to green | Corrections | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2026-11-30 | 2 | Claude Code (cloud session, new session that did not write the skills) | v0.1.0 (read from the tag; the plugin did not load, see notes) | Stock reservations: `ReserveStock`, `ReleaseStock` and `GetStock` slices; rules "reserved is between 0 and on hand", "only available stock can be issued or reserved", "only reserved stock can be released" | Yes: 0 warnings, 12.7 MB binary, 39.1 MB image, about 0.26 s to first response, about 10.5 MiB RAM | 70 pass (41 domain, 26 API, 3 architecture) | 100% on the domain (59 of 59), on the first run | about 4 min (first full green run), about 5 min to mutation result | 0 | First compile, first test run and first mutation run were all green. See [Run 2 notes](#run-2-notes). |
| 2026-11-27 | 1 | Claude Code (cloud session) | 70de404, updated to 1212bcc during the run | Stock movements: `ReceiveStock` and `IssueStock` slices, rule "stock can never go negative" | Yes: 0 warnings, 12.5 MB binary, 38.8 MB image, about 0.4 s to first response, about 11 MiB RAM | 44 pass (30 domain, 11 API, 3 architecture), 12 s in Docker | 100% on the domain (32 of 32); 80.6% on the first correctly wired run | 16 min | 0 | Same session wrote the skills and the code. See [Run 1 notes](#run-1-notes). |

## Run 2 notes

**Goal.** Check how good the skills are for an agent that did not write them. The session got the requirement "pick a new inventory feature that builds on run 1" plus the repository and the skills, and no notes from run 1's reasoning.

**Requirement chosen.** Stock reservations. A reservation promises units (for example to an order) so nobody else can issue them. New endpoints: `POST /stock/{sku}/reservations`, `POST /stock/{sku}/releases`, `GET /stock/{sku}` (on hand, reserved, available). `IssueStock` now takes only available stock.

**Timeline (UTC).** 19:45 start. 19:47 domain and properties green. 19:49 all 70 tests green in Docker. 19:50 Native AOT image built and answered requests. 19:50 mutation score 100%.

**Where the skills helped.**

- The slice example in `vertical-slice` was copied almost line for line: parse first, load, call the domain, save, map. No slice needed a second attempt.
- "Every request and response type in `AppJsonContext`" and "one line per slice in `Program.cs`" were enough to get a clean AOT publish on the first try.
- `property-testing` rule 5 (assert the error message) made the new properties check the messages from the start, so no mutant survived. Run 1 needed a second round for this.
- The CsCheck API reminder prevented the compile errors run 1 had.
- The model-based property idea carried over to HTTP with all five commands (receive, issue, reserve, release, read).

**Where the skills were unclear or missing.**

1. **The plugin did not load in the cloud session.** `.claude/settings.json` declares `factory@my-factory`, but the session's skill list had no `factory:*` skills, so the agent read the `SKILL.md` files from my-factory at tag `v0.1.0` by hand. A fresh agent that does not know where the factory lives would have worked without the skills. The README of the skills should say how a non-interactive or cloud session installs them.
2. **No rule for a requirement that changes an existing rule.** `IssueStock` used to be limited by on hand; now it is limited by available. `property-testing` says existing properties are read-only, and one of them asserts the exact message "only N on hand". The agent kept that message when nothing is reserved and used a longer message ("only N available (M on hand, R reserved)") otherwise, so no old property changed. That works here, but the skill should say what to do when a requirement really changes an old rule (for example: the human approves the property change in the PR).
3. **No guidance for read-only (query) slices.** The skills only show commands. The agent decided that `GetStock` restores the aggregate (so `Available` comes from the domain) and that its store has no row version.
4. **No guidance for schema changes.** `db/init.sql` runs only on an empty volume. Adding the `reserved` column means existing local databases must be recreated (`docker compose down -v`). The skills say nothing about migrations.
5. **Duplicated loading code is not discussed.** Each slice owns its store, so the new column touched two old stores and three new ones with the same `SELECT`. The agent accepted the duplication, which matches the rule, but the skill does not say that the duplication is intended.
6. **No general status-code rule.** The skills show 409 for insufficient stock and 400 for a plain `DomainException`. For "release more than reserved" the agent chose 409 (a new `ReservationExceededException`) by analogy. A one-line rule would help: bad input is 400, a conflict with the current state is 409.
7. **"One model-based property per area" is ambiguous** when an area grows. The old property is read-only, so the agent added a second one for the Stock area in a new test file instead of extending the old one.

**Conflict with `AGENTS.md`.** Unchanged from run 1: no FastSharp reference, because `vertical-slice` (v0.1.0) forbids it until FastSharp publishes AOT-clean.

**Limits of this run.**

- The agent could see the run 1 code in the repository, which is part of the test, but it was still an agent from the same family that wrote the skills.
- Docker in the cloud sandbox needed environment workarounds that are not part of the skills: start `dockerd` by hand, `--network host`, and an SDK image re-tagged with the sandbox proxy CA. The checks ran with `docker run` equivalents of the Compose services, not `docker compose run`.
- Mutation testing still covers the domain project only.
- Time to green is short because the feature is small and the patterns already existed in the repository. Run 3 should try a feature that needs a new aggregate.

## Run 1 notes

**Setup.** .NET 10 SDK (`10.0.404`), PostgreSQL 17, CsCheck 5.0.1, xUnit v3, Stryker.NET 5.1.0, all in Docker Compose. Run 1 used skills copied into `.claude/skills/`. From now on they come from the `factory` plugin of [my-factory](https://github.com/Henry-cmd325/my-factory), pinned by tag in `.claude/settings.json` (`v0.1.0` = the skills as updated after run 1). The "Factory version" column records that tag.

**Timeline (UTC).** 22:32 start. 22:37 first five skills written. 22:41 first green test run. 22:44 Native AOT image builds and answers requests. 22:48 mutation score 100%.

**What went wrong, and what the agent changed (no human corrections):**

1. **Native AOT publish failed although `dotnet build` was clean.** Dapper.AOT 1.1.0 intercepted all 5 Dapper calls, but ILC still reported 20+ trimming and AOT warnings from `Dapper.dll`. The stores now use plain Npgsql commands. Skill change: publish is the real AOT check; no Dapper.
2. **A property found a real bug.** The model-based HTTP property sent an invalid quantity to an unknown SKU and got 404 instead of 400, because the handler loaded the item before validating the quantity. Fix: a `Quantity` value object, parsed before the first store call. The failing seed is kept as a regression test. Skill change: parse every input first.
3. **Mutation testing reported 0% at first.** With xUnit v3, Stryker's default `vstest` runner could not capture coverage and marked all 31 mutants as survived. With `"test-runner": "mtp"` the score was 80.6%. Skill change: use `mtp`, and never record a run where every mutant survived.
4. **Surviving mutants were all error messages** (plus one equivalent mutant in `Sku.Parse`). Tests now assert the messages, and `Sku.Parse` was simplified. Score: 100%.
5. Two small compile errors from guessing the CsCheck API. Skill change: an API reminder in `property-testing`.

**Conflict with `AGENTS.md`.** `AGENTS.md` says "endpoints with FastSharp". The `vertical-slice` skill says not to reference FastSharp until it publishes without trimming warnings: `FastSharp.Modules 1.0.0-beta.16` with `PublishAot` gives IL2104 (FastSharp, FluentValidation) and IL2062/IL2072 (from its generated registry), and it pulls in EF Core, Mapster and FluentValidation. The skill wins, so the slices follow FastSharp's shape (one route group per area, one class per endpoint) by hand.

**Limits of this run.**

- The same agent session wrote the skills and then the code, so it knew more than the skills say. Run 2 should start a fresh session with only the skills and the requirement.
- Mutation testing covers the domain project only. Handlers and stores are covered by HTTP tests but not mutated yet.
- The timings come from a cloud container with warm caches after the first restore; the first restore took about 12 s.
- No frontend yet, so no Playwright scripts.
