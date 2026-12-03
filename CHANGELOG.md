# Changelog

All notable changes to this project are documented here. Entries are generated from [Conventional Commits](https://www.conventionalcommits.org/) and follow [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- Sales orders: `POST /sales-orders`, `POST /sales-orders/{id}/shipment`, `POST /sales-orders/{id}/cancellation`, `GET /sales-orders/{id}` and the paged `GET /sales-orders?customer=&status=&page=&size=`. Placing an order reserves every line on its stock item or none; shipping takes the reserved units off hand (not while a SKU is counted); cancelling releases them. Order and stock change in one transaction, stock rows locked in SKU order.
- Migration `0005_create_sales_orders.sql`.
- Run 6 results in the experiment log.
- Stock adjustments: `POST /stock-adjustments`, `POST /stock-adjustments/{id}/reversal`, `GET /stock-adjustments/{id}` and the paged `GET /stock-adjustments?sku=&reason=&status=&page=&size=`. Damaged, expired and lost units are written off (only available stock), found units are added; an adjustment can be reversed once; nothing is adjusted while the SKU is counted. Stock and adjustment change in one transaction.
- Migration `0004_create_stock_adjustments.sql`.
- Run 5 results in the experiment log.
- Cycle counts: `POST /stock-counts`, `POST /stock-counts/{id}/result`, `POST /stock-counts/{id}/posting`, `POST /stock-counts/{id}/cancellation`, `GET /stock-counts/{id}` and the paged `GET /stock-counts?status=&sku=&page=&size=`. One count per SKU at a time; posting sets stock on hand to the counted units, which must cover what is reserved, in one transaction with the count.
- Migration `0003_create_stock_counts.sql`.
- Run 4 results in the experiment log.
- Purchase orders: `POST /purchase-orders`, `POST /purchase-orders/{id}/receipts`, `POST /purchase-orders/{id}/cancellation`, `GET /purchase-orders/{id}` and the paged `GET /purchase-orders?status=&page=&size=`. A receipt never brings more than the outstanding units, only open orders accept receipts, and received units go on hand in the same transaction.
- Forward-only SQL migrations (`db/migrations/`) applied by a `migrate` Compose service.
- Run 3 results in the experiment log.
- Stock reservations: `POST /stock/{sku}/reservations`, `POST /stock/{sku}/releases` and `GET /stock/{sku}`. Reserved stock is between 0 and on hand; issues and reservations take only available stock.
- Run 2 results in the experiment log.
- Stock movements: `POST /stock/{sku}/receipts` and `POST /stock/{sku}/issues`. Stock can never go negative (domain guard, database constraint and optimistic concurrency).
- Docker Compose for the API, PostgreSQL, tests and mutation testing; Native AOT image.
- Property-based, HTTP and architecture tests; Stryker.NET on the domain.
- Run 1 results in the experiment log.
- Repository skeleton: README describing the experiment, agent rules, and an experiment log.
- Apache 2.0 license.

### Changed

- The factory plugin is pinned to `v0.4.0` (interim rule for requests that change many aggregates, Npgsql arrays, exact-limit edges in properties).
- The factory plugin is pinned to `v0.3.0` (400/409 by cause, one status mapping, state-dependent edge picks, HTTP test isolation).
- A receipt that would put more than the maximum on hand answers 409 (`On hand limit exceeded`) instead of 400: the same request can succeed later, after units leave. One movement alone can never pass the maximum.
- One shared mapping from domain errors to HTTP status (`ProblemMapping`); architecture tests check that every domain error is listed and that no slice builds its own 400 or 409.
- `AGENTS.md`: read the skills from the pinned tag also when the loaded plugin version is stale.
- The factory plugin is pinned to `v0.2.2` (reference models per aggregate for HTTP properties).
- While a SKU is being counted, receipts (also through purchase orders), issues and reservations answer 409; releases are still allowed.
- HTTP tests cap each test host's connection pool at 20, and test classes that create purchase orders run one after another.
- The factory plugin is pinned to `v0.2.1` (FastSharp 1.0.0-beta.18 in the skills).
- FastSharp 1.0.0-beta.18: `MapFastSharpEndpoints()` works under `WebApplicationFactory` and the generator no longer clashes with the test project, so both run 3 workarounds are removed.
- Endpoints use FastSharp 1.0.0-beta.17: one endpoint group per area, slices implement `IEndpoint`, and `Program.cs` calls `MapFastSharpEndpoints`. The routes did not change.
- `db/init.sql` became migration `0001_create_stock_items.sql`.
- The factory plugin is pinned to `v0.2.0`.
- `POST /stock/{sku}/issues` takes only available stock (on hand minus reserved).
