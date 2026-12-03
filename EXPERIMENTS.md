# Experiment log

One row per run, newest first. "Corrections" counts how many times a human had to step in.

| Date | Run | Agent | Factory version | Feature | AOT build | Tests | Mutation score | Time to green | Corrections | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2026-12-03 | 6 | Claude Code (cloud session, new session that did not write the skills) | v0.3.0, **plugin loaded at the pinned version** (`factory@my-factory` 0.3.0, installed by the software-factory environment's new setup script; first proof on a fresh container) | Sales orders: new `SalesOrder` aggregate, 5 slices (place, ship, cancel, get, paged list); placing reserves every line on its stock item or none, shipping takes the reserved units off hand (not while counted), cancelling releases them (also while counted); one order changes up to 50 stock items in one transaction | Yes: 0 warnings, 14.4 MB binary, 41.5 MB image, about 13 MiB RAM | 265 pass (133 domain, 125 API, 7 architecture), about 3 s of API test time in Docker, 5 runs in a row | 100% on the domain (335 of 335 killed); 99.7% (334 of 335) on the first run, the survivor in old purchase order code | 4 min to domain green, 5 min to first mutation result, 10 min to all tests green, 12 min to AOT and live checks | 0 human; 2 agent fixes (both in one store, found by the first API run) | No FastSharp problems. See [Run 6 notes](#run-6-notes). |
| 2026-12-02 | 5 | Claude Code (cloud session, new session that did not write the skills) | v0.2.2 read from the tag; the plugin **loaded but stale** (`factory@my-factory` 0.2.1 from the environment's cached setup, see notes) | Stock adjustments: new `StockAdjustment` aggregate, 4 slices (record, reverse, get, paged list); damaged, expired and lost units are written off (only available stock), found units are added, an adjustment is reversed at most once, nothing is adjusted while the SKU is counted | Yes: 0 warnings, 13.9 MB binary, 40.8 MB image, about 11.8 MiB RAM | 215 pass (114 domain, 98 API, 3 architecture), about 3 s of API test time in Docker, 5 runs in a row | 100% on the domain (277 of 277 killed), on the first run | 6 min to domain green and 100% mutation, 8 min to all tests green, 14 min to AOT and live checks | 0 human; 0 agent fixes (first compile and first test run green) | Measured boundary picks in the HTTP property. See [Run 5 notes](#run-5-notes). |
| 2026-12-01 | 4 | Claude Code (cloud session, new session that did not write the skills) | v0.2.1, **plugin loaded** (`factory:*` skills listed, from the software-factory environment) | Cycle counts: new `StockCount` aggregate, 6 slices (start, record result, post, cancel, get, paged list); while a SKU is counted, receipts, issues and reservations are rejected; posting sets on hand in one transaction with the count | Yes: 0 warnings, 13.7 MB binary, 40.5 MB image, about 12.5 MiB RAM | 156 pass (81 domain, 72 API, 3 architecture), about 2 s of API test time in Docker | 100% on the domain (207 of 207 killed), on the first run | 4 min to domain green and 100% mutation, 9 min to all tests green and stable, 13 min to AOT and live checks | 0 human; 4 agent fixes (1 compile error, 1 wrong test assumption, 2 test-isolation problems) | No FastSharp problems. See [Run 4 notes](#run-4-notes). |
| 2026-12-01 | 3 | Claude Code (cloud session; the same session updated the skills just before) | my-factory `b1056bc` (v0.2.0 candidate, [my-factory#4](https://github.com/Henry-cmd325/my-factory/pull/4)); plugin did not load | Purchase orders: new `PurchaseOrder` aggregate, 5 slices (create, receive, cancel, get, paged list); a receipt updates the order and the stock in one transaction. Also: stock slices moved to FastSharp, `init.sql` moved to migrations | Yes: 0 warnings, 13.3 MB binary, 40 MB image, about 11 MiB RAM | 111 pass (57 domain, 51 API, 3 architecture), about 3 s of test time in Docker | 100% on the domain (137 of 137 killed); 97.1% (134 of 138) on the first run | 7 min to all tests green, 11 min to 100% mutation | 0 | Two FastSharp problems found. See [Run 3 notes](#run-3-notes). |
| 2026-11-30 | 2 | Claude Code (cloud session, new session that did not write the skills) | v0.1.0 (read from the tag; the plugin did not load, see notes) | Stock reservations: `ReserveStock`, `ReleaseStock` and `GetStock` slices; rules "reserved is between 0 and on hand", "only available stock can be issued or reserved", "only reserved stock can be released" | Yes: 0 warnings, 12.7 MB binary, 39.1 MB image, about 0.26 s to first response, about 10.5 MiB RAM | 70 pass (41 domain, 26 API, 3 architecture) | 100% on the domain (59 of 59), on the first run | about 4 min (first full green run), about 5 min to mutation result | 0 | First compile, first test run and first mutation run were all green. See [Run 2 notes](#run-2-notes). |
| 2026-11-27 | 1 | Claude Code (cloud session) | 70de404, updated to 1212bcc during the run | Stock movements: `ReceiveStock` and `IssueStock` slices, rule "stock can never go negative" | Yes: 0 warnings, 12.5 MB binary, 38.8 MB image, about 0.4 s to first response, about 11 MiB RAM | 44 pass (30 domain, 11 API, 3 architecture), 12 s in Docker | 100% on the domain (32 of 32); 80.6% on the first correctly wired run | 16 min | 0 | Same session wrote the skills and the code. See [Run 1 notes](#run-1-notes). |

## Run 6 notes

**Goal.** Check factory v0.3.0 (400/409 by cause, one shared status mapping, state-dependent edge picks, HTTP test isolation rules) in a fresh session, and confirm that the software-factory environment now installs the pinned plugin version.

**Requirement chosen.** Sales orders. The notes of run 5 point to stock transfers between locations, but stock has no locations yet: a transfer would reshape every stock slice and add fields to existing responses, which is run 4 gap 4 and still waits for Henry's decision. Sales orders are the outbound side of purchase orders and build on reservations without changing any existing response. A customer orders 1 to 50 SKUs, each once, 1 to 1,000,000 units per line. Placing the order reserves every line on its stock item, or none: only available stock, not while the SKU is counted; a SKU never stored has nothing available (409, not 404). Only an open order can be shipped or cancelled. Shipping takes every line's units off hand and out of reserved, or none: not while a SKU is counted, and only units still reserved. Cancelling releases every line's units, or none, and is allowed while a SKU is counted (releases are). Endpoints: `POST /sales-orders`, `POST /sales-orders/{id}/shipment`, `POST /sales-orders/{id}/cancellation`, `GET /sales-orders/{id}`, `GET /sales-orders?customer=&status=&page=&size=`.

**How the skills were loaded.** The session listed `factory:docker`, `factory:domain-modeling`, `factory:mutation-testing`, `factory:property-testing` and `factory:vertical-slice`, and `claude plugin list` showed `factory@my-factory` **0.3.0**, the tag in `.claude/settings.json`. The setup script that installs the newest release and removes the cached copy works on a fresh container; run 5 gap 1 is closed. The agent did not read the my-factory repository.

**Timeline (UTC).** 21:30 start (existing 220 tests). 21:33 domain and properties green on the first compile. 21:34 mutation 99.7% (one survivor, in old code; see gap 4). 21:35 API builds clean. 21:37 first API run: 15 failures from one cause (gap 1). 21:38 2 failures (gap 1, empty list). 21:39 all 265 tests green, then 4 more runs green. 21:39 mutation 100%. 21:40 Native AOT image built. 21:41 live checks against the native binary (15 calls, all as expected). `0005` applied on a database migrated to `0004` first; a second `migrate` applied nothing.

**Where the skills helped.**

- The 400 vs 409 rule, with the v0.3.0 sentence "a missing thing named in the body is 400 or 409", answered the one new hard case at once: an order for a SKU never stored is 409 (it can become valid after a receipt), never 404. Every other error was a plain lookup: line rules 400, stock rules 409, closed order 409. `ProblemMapping` needed one new line (`SalesOrderNotOpenException`), and the architecture tests would have failed without it.
- "Check 400 rules before state rules": `SalesOrder.Place` checks line count and duplicate SKUs before any stock rule, so a duplicate SKU on a counted item is 400. A domain test proves it.
- The two-aggregate rule (domain-modeling rule 5) said who calls whom: the order decides what happens to its stock items, so it calls them. It also says "guards first, state change last", which shaped the design for many items (gap 2).
- "A JSON number the request must contain is `int?`" (new in v0.3.0) gave `Quantity is required.` for a missing quantity, tested over HTTP.
- "Reference models per aggregate": the Selling HTTP property reuses `StockModel` and `StockCountModel` unchanged except for six small internal methods on `StockModel`; `SalesOrderModel` takes the stock models of its lines. No stock rule was repeated.
- "Edges that depend on the state": the domain and HTTP properties both use picks (exactly available, one more, exactly reserved, one more) for order quantities and for releases made through the stock endpoints.
- "A list test filters by a key it owns": the list has a `customer` filter and every test uses its own customer, so no xUnit collection was needed, and the concurrency test checks totals safely.
- "Accept 409 from a lost race": the concurrency tests (30 parallel two-line orders in both SKU orders; ship and cancel of one order at once) accept 409 and then check the invariant.

**Where the skills were wrong, unclear or missing.**

1. **`NpgsqlSlimDataSourceBuilder` has no arrays.** The first store loaded the order's stock items with `WHERE sku = ANY($1)` and a `string[]` parameter. It compiles and publishes clean, but every call fails at run time (500) because the slim builder leaves array types off unless `EnableArrays()` is called. The agent used one parameter per SKU (`IN ($1, $2, ...)`) and then had to skip the query for an empty list (`IN ()` is a syntax error; the domain answers "no lines" with 400). The `vertical-slice` data access section recommends the slim builder but does not mention this. Candidate: say that arrays (and other optional types) need `EnableArrays()`, or show the parameter-per-value pattern.
2. **One command that changes many aggregates.** The skills cover two aggregates. Here one order changes up to 50 stock items. Two things were not in the skills: (a) all-or-nothing in the domain: `StockItem` got `internal CheckReserve`, `CheckShip` and `CheckRelease` methods that throw what the change would throw, and the order checks every line before it changes any (the public `Reserve` and `Release` now call the same checks, so no rule is written twice); (b) lock order in the store: two orders that share SKUs could deadlock if they update stock rows in different orders, so every store updates stock rows sorted by SKU. A concurrency test sends orders with the lines in both orders. Candidate rule for `domain-modeling` and `vertical-slice`.
3. **Reservations are not owned.** A reservation is a number on the stock item, not a record of who it is for. Anyone can release an order's units through `POST /stock/{sku}/releases`; then shipping or cancelling that order answers 409 "Cannot ship 4 of X: only 2 reserved" until units are reserved again. The agent kept this (it follows the existing rules and is tested), but it is a domain design question, not a skill question: should reservations belong to an order? The skills do not say how to model a share of another aggregate's state.
4. **A random edge is not an edge.** The first mutation run reported one survivor, in run 3 code: `PurchaseOrder`'s line limit `> MaxLines` mutated to `>= MaxLines`. Its property draws the line count from `Gen.Int[0, 53]`, which hits exactly 50 in about 85% of runs, so the mutant survives now and then. The agent added a separate test for 50 and 51 lines (the existing property is unchanged), and the new `SalesOrder` property draws the count from a generator that includes 49 to 51 on purpose. `property-testing` already says "generate edge values on purpose", but nothing catches a property that does not. Candidate: fixed limits get their exact edge from `Gen.Const` or an example test; and a survivor in code nobody changed means a flaky property, not a new gap.
5. **Growing an old property with picks.** The `StockItem` domain property got the new `Ship` move ("Growing a model-based property"), but its generator still draws random quantities, without the state-dependent picks that v0.3.0 asks for. Changing the generator of an existing property is not clearly "growing" (it adds coverage) or "changing" (it touches a read-only property), so the agent left it. The skill could say that adding picks to an old property's generator counts as growing.
6. **An existing exception gained a parameter.** `ReservationExceededException` now takes the movement (`release` or `ship`) so its message fits shipping. No existing test or message changed, but the skills do not say whether widening a shared exception is fine or whether a new type is preferred. One type kept `ProblemMapping` and the title ("Not enough reserved") the same for both.

**Agent corrections (no human corrections).** Two, both in `PlaceSalesOrderStore` and both from gap 1: the array parameter, then the empty `IN ()` list. The first compile of every project and the first domain test run were green. One test added for an old survivor (gap 4).

**Conflict with `AGENTS.md`.** None. The plugin loaded at the pinned version, so the fallback was not needed.

**Run 4 gap 4.** Not touched: no existing response changed. `GET /stock/{sku}` already shows reserved units, which is all an order changes.

**Limits of this run.**

- Docker workarounds from the `docker` skill: `dockerd` started by hand, `postgres:17` pulled from `mirror.gcr.io`, the SDK image re-tagged with the sandbox proxy CA, and `--network host`. Checks ran with `docker run` equivalents of the Compose services. None of this is committed.
- Mutation testing still covers the domain project only; the stores with many stock rows are covered by HTTP and concurrency tests but not mutated.
- The agent is from the same model family that wrote the skills, but it saw only the skills and this repository.

## Run 5 notes

**Goal.** Check factory v0.2.2 (one reference model per aggregate for HTTP properties) on a feature that touches the stock rules again, and look at the run 4 gap "the HTTP generator rarely hits the exact edge".

**Requirement chosen.** Stock adjustments. Stock transfers between locations were the other candidate, but stock has no locations yet, so a transfer would first reshape every stock slice; that is a run of its own. An adjustment corrects stock on hand outside receipts and issues. The reason decides the direction: damaged, expired and lost units are written off, found units are added. Rules: an adjustment moves 1 to 1,000,000 units; only available stock can be written off (reserved units stay; release first); a note is optional, trimmed, at most 200 characters; a mistaken adjustment can be reversed once, and its units move back the other way (taking found units back needs them available); nothing is adjusted or reversed while the SKU is counted; a SKU never stored has nothing on hand, so found units create it and a write-off answers 409. Endpoints: `POST /stock-adjustments`, `POST /stock-adjustments/{id}/reversal`, `GET /stock-adjustments/{id}`, `GET /stock-adjustments?sku=&reason=&status=&page=&size=`.

**How the skills were loaded.** The session listed the `factory:*` skills, but from `factory@my-factory` **0.2.1**, installed on 2026-12-01 at 17:57 UTC: the software-factory environment reuses its cached setup, so the setup script did not run again after `.claude/settings.json` moved to `v0.2.2`. The agent read every `SKILL.md` from the `v0.2.2` tag instead (the only differences from 0.2.1 are in `property-testing` and `vertical-slice`).

**Timeline (UTC).** 18:55 start (existing 156 tests green). 19:00 domain and properties green on the first compile. 19:01 mutation 100% on the first run. 19:03 all 215 tests green on the first run; `0004` applied on a database that already had `0001` to `0003`, a second `migrate` applied nothing. 19:05 four more API runs green. 19:05 to 19:07 boundary experiment (below). 19:08 Native AOT image built. 19:09 live checks against the native binary (13 calls, all as expected).

**Where the skills helped.**

- "Reference models for HTTP properties" (new in v0.2.2) paid off at once: the Adjusting property reuses `StockModel` and `StockCountModel` unchanged except for two new `StockModel` commands (`WriteOff`, `AddFound`), and `StockAdjustmentModel` takes the stock model in its constructor. No stock rule was repeated in the new property.
- The 400 vs 409 question classified every new error, including two cases no earlier run had: a write-off on a SKU never stored (409: it has nothing on hand, and the same request can succeed after a receipt) and found units that would pass the on-hand maximum (409 by the rule, see gap 3).
- "Parse every input first" and "check 400 rules before state rules": a bad reason, quantity or note on an unknown SKU is 400, and the HTTP tests prove it.
- The two-aggregate rule from run 3 shaped the reversal store (adjustment and stock in one transaction, a version check on each) and the order of the guards (the adjustment named in the route first).
- "Growing a model-based property": the `StockItem` domain property got two new moves (write off, add found) and kept every assertion.
- Run 4 gap 2 did not come back because the new list tests filter by a SKU the test owns, so the class needs no collection.

**Boundary experiment.** Run 4 found that the HTTP properties rarely hit "release exactly everything reserved". The new HTTP property picks each quantity as `Random`, `Available`, `OneMoreThanAvailable`, `Reserved` or `OneMoreThanReserved`, and turns the pick into a number from the reference model when the step runs. Each line below is 10 runs of one property against a planted bug (CsCheck picks new seeds each run); the number is how many runs caught it.

| Planted bug | Counting property (random quantities) | Adjusting property, picks on | Adjusting property, picks off |
| --- | --- | --- | --- |
| Releasing exactly all reserved is rejected (`>` became `>=`) | 2 of 10 | 6 of 10 | 2 of 10 |
| Writing off exactly all available is rejected | (not covered) | 10 of 10 | 8 of 10 |

State-relative picks triple the catch rate of the exact-edge bug at no extra cost. The domain properties catch both bugs every time, so the gap is only in the slower HTTP tier.

**Where the skills were wrong, unclear or missing.**

1. **A pinned tag does not reach a cached environment.** The plugin loaded, but it was the old version, and nothing warned about it. `AGENTS.md` only covers "no `factory:*` skills loaded". Candidates: the setup script (or a SessionStart hook) compares the installed version with the pin and reinstalls; `AGENTS.md` says to check the version shown by `claude plugin list`.
2. **Boundary values that depend on state.** `property-testing` says "generate edge values on purpose: 0, 1, -1, int.MaxValue", which are fixed numbers. The edges that matter in a sequence ("exactly what is available") change with the state. Candidate rule: generate a *pick* (exact, one more, random) and resolve it against the model at run time, in domain and HTTP properties. Evidence: the table above.
3. **"Exceeds the maximum on hand": the rule says 409, the old code says 400.** Found units that would pass the maximum answer 409 (`OnHandLimitExceededException`), as the 400 vs 409 rule says; a receipt that would pass it still answers 400 (run 1). Run 4 noted the same conflict (gap 6). The fix changes an old rule, so it needs a decision.
4. **A missing resource named in the body.** The status table says 404 is "the resource in the route". It does not say what to answer when the body names something that does not exist (here, a SKU never stored). The 409 rule gave an answer, but the skill could say it directly: a reference in the body is never 404; it is 400 if it can never be valid, 409 if it can become valid.
5. **Who orchestrates two aggregates in the domain.** In run 4 the handler called both aggregates (`count.Post()`, then `stock.PostCount(...)`). Here `StockAdjustment.Apply` and `Reverse` call an `internal StockItem.Adjust`, so the direction rule lives in one place and a failed guard leaves both unchanged. Both work; the skills do not say which to prefer.
6. **Run 4 gaps 1, 4, 5 and 7 are still not in the skills** (connection pool size, additive response fields, required JSON numbers, concurrency tests that accept a lost race). This run did not need gap 4 or 5; it followed the existing code for gaps 1 and 7 (pool of 20; the concurrency tests accept 409). Four parallel test collections × 20 connections = 80 of PostgreSQL's 100; a fifth parallel class with concurrency tests reaches the limit again.

**After review (2026-12-03).** Henry decided gap 3: choose 400 or 409 by the cause, judged on the resource that holds the rule (the stock item, not the receipt being created). A quantity that can never be valid alone is 400; stock on hand plus the quantity passing the maximum is 409, for receipts and adjustments alike. The receipt guard and two domain tests changed in their own commits (`feat(stock)!`, `test(stock)!`); the old test "a too-large receipt is a bad request even while counting" encoded the run 1 rule and was renamed. Errors now map to status codes in one table (`ProblemMapping`), and architecture tests check that every domain error is in it and that no slice answers 400 or 409 by itself. Result: 220 tests (115 domain, 98 API, 7 architecture), domain mutation 100% (276 of 276). The skill changes are in my-factory.

**Agent corrections (no human corrections).** None. The first compile and the first test run were green, and mutation was 100% on the first run.

**Conflict with `AGENTS.md`.** The plugin loaded, so the fallback rule did not apply, but the loaded version was wrong (gap 1). The agent followed the tag named in `.claude/settings.json`.

**Limits of this run.**

- Docker workarounds from the `docker` skill: `dockerd` started by hand, `postgres:17` pulled from `mirror.gcr.io`, the SDK image re-tagged with the sandbox proxy CA, and `--network host`. Checks ran with `docker run` equivalents of the Compose services. None of this is committed.
- The boundary experiment is small (10 runs per cell, 25 sequences per run). It shows the direction, not a precise rate.
- Mutation testing still covers the domain project only.
- The agent is from the same model family that wrote the skills, but it saw only the skills and this repository.

## Run 4 notes

**Goal.** Check factory v0.2.1 in a fresh session that did not write the skills, with the plugin installed by the software-factory cloud environment, on a requirement that changes rules owned by an existing aggregate.

**Requirement chosen.** Cycle counts. A warehouse worker counts the units of one SKU on the shelf, and the count corrects the stock on hand. Starting a count freezes the SKU: no receipts (also not through purchase orders), issues or reservations until the count is posted or cancelled; releases are still allowed. The count remembers the stock on hand when it started (expected). The counted quantity is zero or more and can be corrected while the count is open. Posting needs a recorded result, sets on hand to it and unfreezes the SKU; it is rejected when the counted units do not cover what is reserved (release first). Only one count of a SKU runs at a time. A SKU never stored can be counted (stray units are found). Endpoints: `POST /stock-counts`, `POST /stock-counts/{id}/result`, `POST /stock-counts/{id}/posting`, `POST /stock-counts/{id}/cancellation`, `GET /stock-counts/{id}`, `GET /stock-counts?status=&sku=&page=&size=`.

**How the skills were loaded.** The `factory` plugin loaded: the session listed `factory:docker`, `factory:domain-modeling`, `factory:mutation-testing`, `factory:property-testing` and `factory:vertical-slice` from `factory@my-factory` 0.2.1. The agent did not read the my-factory repository.

**Timeline (UTC).** 18:04 start (existing 111 tests). 18:07 domain and properties green (one compile error first). 18:08 mutation 100% on the first run. 18:11 first full run: 2 API failures. 18:13 all 156 tests green, five runs in a row. 18:14 migrations checked step by step. 18:15 Native AOT image built. 18:16 live checks against the native binary.

**Where the skills helped.**

- "When a requirement changes an existing rule" told the agent exactly what to do with `StockItem`: change the guards and the `<summary>` rules, name the change in the commit, and no flag for the old behaviour.
- "Growing a model-based property" settled the run 2 ambiguity: the existing `StockItem` model property was extended with start, post and cancel count moves and a `BeingCounted` assertion; no existing assertion changed and no second property was started.
- The two-aggregate rule from run 3 was followed for post and cancel: the count's guards run first (it is named in the route), then the stock's, and both rows are saved in one transaction with a version check on each. An HTTP test checks which 409 wins.
- The 400 vs 409 question ("could the same request succeed on this same resource later?") classified all seven new errors without hesitation. "Check 400 rules before state rules" decided that a too-large receipt on a frozen SKU is still 400.
- "The duplication is intended" plus "search for the table name" found all six stores that load `stock_items`; each now reads `being_counted`, and the HTTP tests prove it (a purchase order receipt into a frozen SKU answers 409).
- The query-slice rule "values derived by a domain rule are still computed by the domain" made the list call `StockCount.VarianceOf` instead of repeating `counted - expected` in the store.
- The shared-view rule from run 3 (`StockCountView` next to `CountingGroup`) and the migration recipe worked as written: `0003` applied on a database that had data from `0001` and `0002`, a second `migrate` applied nothing, and the API tests pass on that database.
- FastSharp 1.0.0-beta.18: `MapFastSharpEndpoints()` with no argument works under `WebApplicationFactory`; no diagnostics fired; AOT publish clean.

**Where the skills were wrong, unclear or missing.**

1. **Connection pools exhaust PostgreSQL in the HTTP tests.** Each test class has its own `WebApplicationFactory`, so its own Npgsql pool (100 connections by default), and xUnit runs classes in parallel. With a fourth class that has concurrency tests, PostgreSQL (`max_connections` 100) answered "sorry, too many clients already" and an old purchasing concurrency test got 500, about one run in three. Fix: `ApiFactory` sets `Maximum Pool Size=20`. The skills should set a pool size below `max_connections` for tests (and for the app when it runs several replicas).
2. **Shared database plus tests that assert global totals.** The run 3 list tests compare `TotalCount` with every order in the database. A new class that creates a purchase order in parallel made them flaky. Fix: an xUnit collection, `PurchaseOrderWriters`, so the classes that create orders run one after another (an attribute on the old class, no assertion changed). The skill should say that list tests filter by a key the test owns (the new list has a `sku` filter for this) or share a collection with every class that writes the table.
3. **Model-based HTTP property when a new area changes another area's rules.** The rule is "one property per area", but counting changes what the Stock endpoints answer. The agent wrote the Counting property with all four stock commands mixed in, and left the Stock property unchanged (it never starts a count, so it is still correct). The skill does not say which property owns cross-area behaviour.
4. **Adding a field to a response used by read-only tests.** `GET /stock/{sku}` should probably show that the SKU is being counted, but the existing tests compare the whole positional `GetStockResponse` record, so a new field means editing old tests, which the skills treat as read-only. The agent left the response unchanged; clients read the count's status instead. The skill should say whether an additive response change may touch old tests.
5. **A missing number in the JSON body becomes 0.** The existing requests use `int Quantity`, so a missing field becomes 0 and is rejected only because quantities start at 1. For a count, 0 is valid (an empty shelf), so the agent used `int? Counted` and answers 400 "Counted quantity is required." The skills do not mention required fields.
6. **"Exceeds the maximum on hand" is a 400, but by the v0.2 rule it is a 409** (the same receipt could succeed later, after an issue). It comes from run 1 and was not changed here; a candidate cleanup.
7. **Concurrency tests must accept a lost race.** A count that starts while issues run can lose the version check and answer 409 "Concurrent update". The first version of the test expected 201; the skill could say that concurrency tests accept `ConcurrencyConflictException` and retry like a client.

**Agent corrections (no human corrections).** One compile error (`Assert.Equal` with `long` and `int?`), one wrong test assumption (gap 7), and the two test-isolation problems above (gaps 1 and 2). One live check in the script expected 200 for an issue when nothing was available; the API was right (409) and the script was corrected.

**Conflict with `AGENTS.md`.** None.

**Limits of this run.**

- Docker workarounds from the `docker` skill: `dockerd` started by hand, `postgres:17` pulled from `mirror.gcr.io`, the SDK image re-tagged with the sandbox proxy CA, and `--network host`. Checks ran with `docker run` equivalents of the Compose services. None of this is committed.
- Mutation testing still covers the domain project only; the two-aggregate stores are covered by HTTP tests but not mutated.
- The agent is from the same model family that wrote the skills, but it saw only the skills and this repository.

## Run 3 notes

**Goal.** Check factory v0.2.0: FastSharp instead of hand-written route groups, forward-only migrations, query slices and paging, and the rules added after run 2. Run 2 suggested a feature that needs a new aggregate.

**Requirement chosen.** Purchase orders. A buyer places an order with a supplier for 1 to 50 SKUs. Goods arrive against the order, possibly in several deliveries; each receipt is recorded on its line **and** puts the units on hand in stock, in one step. Rules: a SKU appears on at most one line; a receipt brings at most the outstanding units of its line; only SKUs on the order can be received; only an open order accepts receipts or a cancellation; the order becomes "received" when every line is complete, and only then; a cancelled order keeps what already arrived. Endpoints: `POST /purchase-orders`, `POST /purchase-orders/{id}/receipts`, `POST /purchase-orders/{id}/cancellation`, `GET /purchase-orders/{id}`, `GET /purchase-orders?status=&page=&size=`.

**How the skills were loaded.** The `factory` plugin did **not** load: the session's skill list had no `factory:*` skills (the session starts in the parent folder of all repositories, and tag `v0.2.0` did not exist yet because only Henry can create tags). The skills were read from my-factory at commit `b1056bc`, the head of the v0.2.0 pull request. `.claude/settings.json` now pins `v0.2.0`, and `AGENTS.md` says where to read the skills when the plugin is missing.

**Timeline (UTC).** 14:50 start (existing 70 tests). 14:52 stock slices on FastSharp, migrations in place, 70 tests green. 14:53 AOT image clean with FastSharp. 14:55 domain and properties green on the first run. 14:57 all 111 tests green on the first run. 14:58 Native AOT image built and answered real requests. 15:00 mutation 97.1%. 15:01 mutation 100%.

**Where the skills helped.**

- The new `vertical-slice` sections were followed directly: one `PurchasingGroup`, slices as `IEndpoint`, query slices (the list reads straight into a summary, `GetPurchaseOrder` restores the aggregate), project-owned `PageRequest` and `Page<T>`, and every closed generic type in `AppJsonContext`. FastSharp's diagnostics never fired.
- The status-code table settled 400, 404 and 409 for every new error without guessing, except one case (gap 4 below).
- "Parse every input first" decided that `{id}` is a `string` parsed by `PurchaseOrderId.Parse`, so a malformed id answers 400, not 404.
- The migration recipe worked as written: `0002` applied on a database created by the old `init.sql`, and running `migrate` twice applied nothing the second time.
- The model-based HTTP property for the new area checked stock on hand after every request, so the "one transaction for two aggregates" store is covered by the property, the concurrency test and the examples.
- Mutation testing found 4 survivors on the first run; all were real test gaps or an equivalent mutant (`Guid.ToString("D")` is the same as `ToString("")`; the code was simplified). The skill's "assert the message" rule was missed once (the message of "receive on a closed order").

**Where the skills were wrong, unclear or missing.**

1. **`MapFastSharpEndpoints()` with no argument breaks the HTTP tests.** It maps the *entry assembly*, and under `WebApplicationFactory` the entry assembly is the test host, so every API test failed with "FastSharp requires source-generated endpoint metadata for assembly 'Inventory.Api.Tests'". Fix: `app.MapFastSharpEndpoints(typeof(Program).Assembly)`. The `vertical-slice` skill and the FastSharp README both show the no-argument call.
2. **FastSharp's generator also runs in the test project.** The analyzer flows to `Inventory.Api.Tests` through the project reference and emits a second internal `FastSharpAssemblyRegistry`. Because the API has `InternalsVisibleTo` for the tests, the compiler reports CS0436, which is an error with `TreatWarningsAsErrors`. Workaround: an MSBuild target in the test project removes the FastSharp analyzer. The real fix belongs in FastSharp (emit nothing for an assembly without groups or endpoints, or give the type a per-assembly name).
3. **No rule for one command that changes two aggregates.** A receipt changes the order and the stock item. The agent loaded both in one store, called the order's guard first and the stock's second, and saved both in one transaction with a version check on each. The skills say nothing about this, nor about which guard runs first (it decides which 409 the client sees).
4. **The 400 vs 409 question is ambiguous for "SKU not on this order".** The order's lines never change, so this request can never succeed against this order, but the skill's question ("would the same request succeed against a different stored state?") says 409. The agent followed the skill (409). Henry decided it is 400: the order's lines never change, so the request is wrong whatever the order's state, and it is checked before "order not open". Changed in this PR; the skill rule now says "the same resource".
5. **No place for types shared by an area.** All four order endpoints answer with the same order view. `vertical-slice` forbids `DTOs` folders and the architecture test forbids one slice using another's namespace. The agent put `PurchaseOrderView` in the area's namespace, next to `PurchasingGroup`, which the architecture test allows. The FastSharp docs show a `Shared/` folder for this; the skill should pick one.
6. **Moving an existing project from `init.sql` to migrations** needs `0001` to be safe on a database the old `init.sql` created (`IF NOT EXISTS`). The skill only covers new projects.
7. **Paging totals.** `count(*) OVER ()` returns no row past the last page, so the store needs a second count query for an empty page. The paging section could show the pattern.
8. **Docker Hub rate limit in the sandbox.** `postgres:17` returned 429 from Docker Hub; it was pulled from `mirror.gcr.io/library/postgres:17` and re-tagged locally. The `docker` skill's sandbox section does not mention this.

**What changed in the factory.** Gaps 1, 2, 3, 5, 6, 7 and 8 went into the same v0.2.0 pull request (my-factory `aed45cf`), before the tag. Gap 4 was decided by Henry (400) and also went into v0.2.0.

**Follow-up.** FastSharp 1.0.0-beta.18 (FastSharp PR #49) fixes gaps 1 and 2; the workarounds were removed and all 111 tests and the Native AOT publish passed again.

**Conflict with `AGENTS.md`.** None any more: `vertical-slice` v0.2.0 uses FastSharp, as `AGENTS.md` asks.

**Limits of this run.**

- The same session updated the skills and then built the feature, as in run 1, so it knew more than the skills say. Run 4 should be a fresh session again.
- Built from the PR head `b1056bc`, not from the published tag.
- Docker workarounds as in run 2 (start `dockerd`, `--network host`, SDK image re-tagged with the proxy CA), plus the Docker Hub mirror. Checks ran with `docker run` equivalents of the Compose services; `docker compose config` validates the committed file.
- Mutation testing still covers the domain project only; the two-aggregate store is covered by HTTP tests but not mutated.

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
