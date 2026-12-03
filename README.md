# inventory-lab

The first experiment of [my-factory](https://github.com/Henry-cmd325/my-factory): can a coding agent, guided only by the factory skills, build an inventory system that passes the factory's quality gates?

> This repository is disposable. The factory will change after each experiment, and this code may be thrown away and rebuilt.

## The experiment

An agent (Claude Code first) gets plain-language inventory requirements and the factory skills, and nothing else. It writes the C# domain classes, the vertical slices, the property-based tests and the Playwright UI scripts.

We measure, for each run:

| Measure | Why |
| --- | --- |
| Builds with AOT analyzers on | AOT-first is a factory default |
| Tests pass | Basic correctness |
| Mutation score (Stryker.NET) | Do the tests really catch bugs? |
| Time from request to green | The "insane velocity" goal |
| Human corrections needed | How good the skills are |

Results go into [`EXPERIMENTS.md`](EXPERIMENTS.md). Quality-gate thresholds will be chosen from these numbers.

## Stack

.NET (AOT-first), Clean Architecture + Vertical Slice Architecture, [FastSharp](https://github.com/Henry-cmd325/FastSharp), everything in Docker.

## Run it

Only Docker is needed.

| Goal | Command |
| --- | --- |
| Run the API on http://localhost:8080 | `docker compose up --build api` |
| Apply new database migrations | `docker compose run --rm migrate` |
| All tests (agent loop and PR tier) | `docker compose run --rm test` |
| Mutation testing (domain) | `docker compose run --rm mutation` |
| Stop and delete the data | `docker compose down -v` |

```bash
curl -X POST localhost:8080/stock/ABC-1/receipts -H 'content-type: application/json' -d '{"quantity":5}'
curl -X POST localhost:8080/stock/ABC-1/reservations -H 'content-type: application/json' -d '{"quantity":3}'
curl -X POST localhost:8080/stock/ABC-1/issues   -H 'content-type: application/json' -d '{"quantity":3}'   # 409: only 2 available
curl -X POST localhost:8080/stock/ABC-1/releases -H 'content-type: application/json' -d '{"quantity":1}'
curl localhost:8080/stock/ABC-1                                                                           # on hand, reserved, available

# Purchase orders: goods arrive against an order and go on hand in the same step
curl -X POST localhost:8080/purchase-orders -H 'content-type: application/json' \
     -d '{"supplier":"Acme","lines":[{"sku":"ABC-1","quantity":10},{"sku":"XYZ-9","quantity":4}]}'   # 201, returns the id
curl -X POST localhost:8080/purchase-orders/<id>/receipts -H 'content-type: application/json' -d '{"sku":"ABC-1","quantity":6}'
curl -X POST localhost:8080/purchase-orders/<id>/receipts -H 'content-type: application/json' -d '{"sku":"ABC-1","quantity":5}'  # 409: only 4 outstanding
curl -X POST localhost:8080/purchase-orders/<id>/cancellation
curl 'localhost:8080/purchase-orders?status=open&page=1&size=20'

# Cycle counts: count the shelf, then the count corrects stock on hand. The SKU is frozen while it is counted.
curl -X POST localhost:8080/stock-counts -H 'content-type: application/json' -d '{"sku":"ABC-1"}'     # 201, returns the id
curl -X POST localhost:8080/stock/ABC-1/issues -H 'content-type: application/json' -d '{"quantity":1}'   # 409: being counted
curl -X POST localhost:8080/stock-counts/<id>/result -H 'content-type: application/json' -d '{"counted":3}'
curl -X POST localhost:8080/stock-counts/<id>/posting                                                    # on hand becomes 3
curl -X POST localhost:8080/stock-counts/<id>/cancellation                                               # or abandon the count
curl 'localhost:8080/stock-counts?sku=ABC-1&status=posted&page=1&size=20'

# Stock adjustments: write off damaged, expired or lost units, add found units, reverse a mistake once
curl -X POST localhost:8080/stock-adjustments -H 'content-type: application/json' \
     -d '{"sku":"ABC-1","reason":"damaged","quantity":2,"note":"forklift"}'                       # 201, change -2
curl -X POST localhost:8080/stock-adjustments -H 'content-type: application/json' -d '{"sku":"ABC-1","reason":"found","quantity":1}'
curl -X POST localhost:8080/stock-adjustments/<id>/reversal                                             # units move back; 409 the second time
curl 'localhost:8080/stock-adjustments?sku=ABC-1&reason=damaged&status=applied&page=1&size=20'

# Sales orders: placing reserves every line (or none), shipping sends the reserved units out, cancelling releases them
curl -X POST localhost:8080/sales-orders -H 'content-type: application/json' \
     -d '{"customer":"Corner Shop","lines":[{"sku":"ABC-1","quantity":2}]}'                       # 201, returns the id
curl -X POST localhost:8080/sales-orders/<id>/shipment                                                 # on hand and reserved drop by 2
curl -X POST localhost:8080/sales-orders/<id>/cancellation                                             # 409: already shipped
curl 'localhost:8080/sales-orders?customer=Corner%20Shop&status=open&page=1&size=20'
```

## Layout

| Path | What lives there |
| --- | --- |
| `src/Inventory.Domain/` | The domain classes: the documentation of the business rules |
| `src/Inventory.Api/Features/<Area>/<Slice>/` | One folder per use case: endpoint, handler and store |
| `tests/` | Property-based domain tests, HTTP tests against PostgreSQL, architecture tests |
| `db/migrations/` | Database schema as forward-only SQL migrations, applied by the `migrate` service |
| `.claude/settings.json` | Installs the factory skills as the `factory` plugin, pinned to a my-factory release tag |

## Status

Run 1 built the first feature: stock receipts and issues, with the rule "stock can never go negative". Run 2 added stock reservations: reserved units cannot be issued or reserved again. Run 3 added purchase orders: goods are ordered from a supplier and received against the order, possibly in several deliveries, never more than ordered. Run 4 added cycle counts: while a SKU is counted it cannot be received, issued or reserved, and posting the count sets stock on hand to what was found. Run 5 added stock adjustments: units are written off (damaged, expired, lost; only available stock) or found, and a mistaken adjustment can be reversed once. Run 6 added sales orders: placing an order reserves every line or none, shipping takes the reserved units off hand, and cancelling releases them. Results are in [`EXPERIMENTS.md`](EXPERIMENTS.md).

Schema changes are new files in `db/migrations/`; `docker compose up` applies the ones that have not run yet, so existing databases keep their data.

## License

[Apache License 2.0](LICENSE)
