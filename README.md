# strangler-dotnet

[![CI](https://github.com/Gribok4E/strangler-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/Gribok4E/strangler-dotnet/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

A small, complete example of the **strangler fig pattern** on .NET 10: one module moves out of a legacy application step by step, with no big rewrite and with a way back at every step.

- **`Legacy.App`** is the starting point. It is written in a legacy style on purpose: fat controllers, stored procedures and inline SQL on SQL Server, shared static helpers. It has two modules, customers and invoices, and it keeps running the whole time.
- **`Invoices.Service`** is the invoices module built again: minimal API, EF Core, validation, problem details. It works on the same database.
- **`Gateway`** is a YARP reverse proxy in front of both. Each route has a switch with three modes: `Legacy`, `Shadow` and `New`. The switch is a JSON file that is read again when it changes, so a rollback needs no deployment and no restart.
- **Parity tests** send the same requests to both implementations and compare status, headers and body. The differences the team accepts are listed in one file.

## The migration, step by step

### Step 0. Before

Clients call the legacy application directly. Invoice logic lives in controllers and stored procedures.

```mermaid
flowchart LR
    C[Clients] --> L[Legacy.App<br/>customers + invoices]
    L --> D[(SQL Server<br/>Billing)]
```

### Step 1. Put the gateway in front

Clients now call the gateway. Every route goes to legacy, so nothing changes for them. From here on, each later step is a change of one line in `config/strangler.json`.

```mermaid
flowchart LR
    C[Clients] --> G[Gateway]
    G -->|all routes| L[Legacy.App]
    L --> D[(SQL Server)]
```

### Step 2. Build the new service and prove it with parity tests

`Invoices.Service` is written against the same tables. The parity suite runs every request against both implementations on one real SQL Server and fails on any difference that is not in the accepted list. It gets no production traffic yet.

### Step 3. Shadow the reads

`invoices-read` switches to `Shadow`. Clients still get the legacy answer. The gateway repeats each `GET` on the new service in the background, compares the two responses and logs every difference. This finds what the tests did not think of, with real traffic and no risk.

```mermaid
flowchart LR
    C[Clients] --> G[Gateway]
    G -->|answer| L[Legacy.App]
    G -.->|copy of each GET,<br/>compare, log| N[Invoices.Service]
    L --> D[(SQL Server)]
    N --> D
```

Only `GET` is copied. A copied write would run twice on the shared database.

### Step 4. Move the reads, a share at a time

`invoices-read` switches to `New` with `NewPercent` 10, then 50, then 100. A client that sends the header `X-Client-Id` always lands on the same side. Rollback is `"Mode": "Legacy"`.

```mermaid
flowchart LR
    C[Clients] --> G[Gateway]
    G -->|GET /api/invoices, NewPercent %| N[Invoices.Service]
    G -->|the rest| L[Legacy.App]
    L --> D[(SQL Server)]
    N --> D
```

### Step 5. Move the writes

`invoices-write` switches to `New` the same way. Both applications may write invoices at the same time during the rollout. That is safe because invoice numbers come from one database sequence and status changes are one conditional `UPDATE` on both sides.

### Step 6. After

All invoice traffic goes to the new service. Legacy still serves customers and still contains the old invoice code, which nobody calls.

```mermaid
flowchart LR
    C[Clients] --> G[Gateway]
    G -->|/api/invoices| N[Invoices.Service]
    G -->|everything else| L[Legacy.App<br/>customers]
    L --> D[(SQL Server)]
    N --> D
```

### How to roll back

Set the route back to `"Mode": "Legacy"` in `config/strangler.json` and save the file. The gateway reads it again and the next request goes to legacy. No restart, no deployment, no dropped requests. With Docker Compose the change is picked up in about 5 to 10 seconds, because a mounted file is polled.

The rollback is safe for data, because both applications use the same tables: an invoice written by the new service is a normal row for legacy.

A file that is not valid is rejected: broken JSON, a file that is not a JSON object (`[]`, `null`), a key written twice, a key or a mode with a typo, a route that is not an object, percent out of range, unknown route or cluster. A file that disappears is rejected too. The gateway logs the reason and keeps the last valid switches until the file is valid again:

```
Strangler configuration reload rejected, the last valid switches stay active: The switch file could not be read: 'b' is an invalid start of a property name. Expected a '"'. LineNumber: 0 | BytePositionInLine: 2.
```

### What a team would do next

1. Watch the new service at 100% for an agreed time, for example two weeks.
2. Delete the invoice controller and the invoice stored procedures from legacy, then point the proxy routes straight at the new cluster and delete their switches.
3. Give each application its own database login with rights only on its own tables.
4. Split the database: the invoice tables move to a database owned by the new service. `Customers` is the last shared table. Replace the join on it with a copy of the customer name and tax rate that is kept up to date by events or by an API call.
5. Pick the next module and repeat.

## Quick start

You need Docker.

```bash
git clone https://github.com/Gribok4E/strangler-dotnet.git
cd strangler-dotnet
docker compose up --build --wait
```

This starts SQL Server, creates and seeds the `Billing` database, and starts the three applications. Only the gateway is published, on <http://127.0.0.1:8082>. SQL Server is on `127.0.0.1,14332` (user `sa`, password from `.env`, default `Strangler_dev_1`).

The SQL Server image exists only for amd64. On Apple Silicon it runs under emulation, which Docker Desktop does by default.

```bash
curl -i http://127.0.0.1:8082/api/invoices/1
```

```
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Served-By: legacy

{"id":1,"number":"INV-000001","customerId":1,"customerName":"Northwind Bikes","status":"Open","issuedOn":"2026-01-15","dueOn":"2026-02-14","taxRate":20.00,"subtotal":348.00,"tax":69.60,"total":417.60,"createdAt":"2026-01-15T08:00:00Z","paidAt":null,"lines":[{"lineNo":1,"description":"Workshop service plan","quantity":2,"unitPrice":149.50,"lineTotal":299.00},{"lineNo":2,"description":"Brake pads","quantity":4,"unitPrice":12.25,"lineTotal":49.00}]}
```

The header `X-Served-By` says which side answered.

Stop and delete all data:

```bash
docker compose down --volumes
```

## Try the migration

Open `config/strangler.json`. Change a mode, save, wait about 10 seconds, call again.

```json
{
  "Strangler": {
    "Routes": {
      "invoices-read": { "Mode": "Shadow", "NewPercent": 100, "NewCluster": "invoices" },
      "invoices-write": { "Mode": "Legacy", "NewPercent": 100, "NewCluster": "invoices" }
    }
  }
}
```

With `invoices-read` in `Shadow`:

```bash
curl -s http://127.0.0.1:8082/api/invoices/1 > /dev/null
curl -s http://127.0.0.1:8082/api/invoices/999 > /dev/null
curl -s "http://127.0.0.1:8082/api/invoices?status=bogus" > /dev/null
docker compose logs gateway
curl -s http://127.0.0.1:8082/_strangler/status
```

The gateway log shows the switch and the two accepted differences. The first request matched, so it is only counted.

```
Route invoices-read switched from Legacy to Shadow
Accepted shadow difference (error-body) on GET /api/invoices/999 [invoices-read]: Header Content-Type, Body $.error, Body $.type, Body $.title, Body $.status, Body $.traceId
Accepted shadow difference (invalid-list-filter) on GET /api/invoices?status=bogus [invoices-read]: Status status, Header Content-Type, Body $
```

```json
{"routes":{"invoices-read":{"mode":"Shadow","newPercent":100,"newCluster":"invoices"},"invoices-write":{"mode":"Legacy","newPercent":100,"newCluster":"invoices"}},"shadow":{"matched":1,"acceptedDifferences":2,"mismatched":0,"failed":0,"skipped":0,"dropped":0}}
```

A difference that is not accepted is a warning, one line per difference, with the JSON path and both values:

```
Shadow difference on GET /api/invoices/1 [invoices-read]: Body $.total legacy=417.60 new=417.61
```

Then set `invoices-read` to `"Mode": "New", "NewPercent": 30` and send a client id:

```bash
curl -s -o /dev/null -D - -H "X-Client-Id: erin" http://127.0.0.1:8082/api/invoices/1 | grep -i x-served-by
```

`erin` is served by `new` and `alice` by `legacy`, every time. Without the header each request is picked at random.

## The gateway switch

| Mode | Who answers | What else happens |
| --- | --- | --- |
| `Legacy` | Legacy | Nothing. A route with no switch is also `Legacy`. |
| `Shadow` | Legacy | Each `GET` is repeated on the new service in the background and compared. Other methods are not copied. |
| `New` | New service for `NewPercent` % of requests, legacy for the rest | Nothing. |

Shadow mode never slows down or breaks a client request:

- The comparison runs after the response, from a bounded queue (`Shadow:QueueCapacity`). When the queue is full, comparisons are dropped and counted. The queue holds at most `QueueCapacity` times `MaxBodyBytes` of response bodies, and the gateway does not start when that is over 256 MiB.
- The call to the new service has a time limit (`Shadow:TimeoutSeconds`). A failed or slow call is one warning line and a counter.
- Responses larger than `Shadow:MaxBodyBytes` reach the client but are not compared.

`GET /_strangler/status` shows the active switches and the shadow counters since start: `matched`, `acceptedDifferences`, `mismatched`, `failed`, `skipped`, `dropped`.

The two invoice routes match `GET` and `POST`. Any other method on `/api/invoices` falls through to the catch-all route and is answered by legacy (`405`).

In `New` mode there is no automatic fallback to legacy. When the new service is down, the client gets `502` until the route is switched back, and the gateway logs one warning line per failed call. A silent fallback would hide the failure, and it is not safe for writes.

## Parity tests and accepted differences

The parity suite (`tests/Strangler.IntegrationTests/Parity`) starts one SQL Server container, runs the scripts from `db/`, starts both applications on it and compares their answers with the same comparer the gateway uses in shadow mode.

What is compared:

- **Status code.**
- **Headers that matter:** `Content-Type` and `Location`. All others are ignored.
- **Body:** JSON is compared by value. Property order and number formatting (`10.5` and `10.50`) do not count. Property names, array order, types, nulls and text count. Anything else is compared byte by byte.

When each side writes its own row (a create or a status change), the fields `id`, `number`, `createdAt`, `paidAt` and the `Location` header cannot be equal and are skipped. The written row is then read back through **both** applications and must be equal with nothing skipped.

Accepted differences are listed in one place, [`src/Gateway/Comparison/KnownDifferences.cs`](src/Gateway/Comparison/KnownDifferences.cs). Each has an id, a reason and a rule that says when it applies. A parity test that expects one must name its id, so a rule cannot hide a new difference.

| Id | Legacy | New service | Why it is accepted |
| --- | --- | --- | --- |
| `error-body` | `{"error": "text"}` or no body, for a `4xx` | RFC 9457 problem details | Same status code. Clients must read the status, not the error text. |
| `invalid-list-filter` | `200` when `customerId` is not a positive whole number or `status` is not a known name. A text value is ignored; `customerId=0` finds nothing. | `400` | A broken filter returns wrong data without an error. |
| `create-unknown-customer` | `500` when the customer of a new invoice does not exist | `400` with an error for `customerId` | The legacy answer is a bug. |
| `create-due-date-overflow` | `500` when `issuedOn` plus `dueDays` is after the year 9999 | `400` with an error for `issuedOn` | The legacy answer is a bug. |

Each rule is as narrow as its reason. For example `invalid-list-filter` reads the query string and applies only when a filter really cannot be read, so a `400` for a valid list request is still a mismatch. When a query parameter is written twice, both sides read the first value. The two `create-` rules can show only in the parity tests, because shadow mode copies `GET` only.

Things the suite pins on purpose, because they are easy to get wrong in a rewrite:

- **Rounding.** SQL Server `ROUND` rounds half away from zero. `Math.Round` in .NET rounds half to even by default. An invoice with a subtotal of 0.25 and 10% tax is 0.03 in the stored procedure; the default in C# gives 0.02.
- **Date and time format.** `2026-02-10T09:30:00Z`, with seconds and `Z`.
- **Status codes in the database.** The table stores `O`, `P`, `C`; the API says `Open`, `Paid`, `Cancelled`.
- **JSON reading.** Both sides accept numbers written as text (`"quantity": "2"`), because the legacy application does.

## API

All paths are the same on legacy, on the new service and through the gateway.

| Method and path | Answer |
| --- | --- |
| `GET /api/invoices?customerId=&status=` | `200` list without lines, newest first, at most 500 rows. `status` is `Open`, `Paid` or `Cancelled`, in any letter case. An empty filter is no filter. |
| `GET /api/invoices/{id}` | `200` invoice with lines, `404` |
| `POST /api/invoices` | `201` invoice with a `Location` header, `400`, `415` |
| `POST /api/invoices/{id}/pay` | `200` invoice, `404`, `409` when the invoice is not open |
| `POST /api/invoices/{id}/cancel` | `200` invoice, `404`, `409` when the invoice is not open |
| `GET /api/customers`, `GET /api/customers/{id}`, `POST /api/customers` | Legacy only. |
| `GET /_strangler/status`, `GET /health/live` | Gateway only. |

Create an invoice:

```bash
curl -i -X POST http://127.0.0.1:8082/api/invoices \
  -H "Content-Type: application/json" \
  -d '{"customerId":1,"issuedOn":"2026-03-01","dueDays":30,"lines":[{"description":"Tune-up","quantity":1,"unitPrice":0.25}]}'
```

### Limits

| Field | Limit |
| --- | --- |
| `customerId` | Required. The customer must exist. |
| `issuedOn` | `yyyy-MM-dd`. Default: today (UTC). `issuedOn` plus `dueDays` must not be after 9999-12-31. |
| `dueDays` | 0 to 365. Default: 30. |
| `lines` | 1 to 100 lines. |
| `lines[].description` | Required, 200 characters at most after trimming. |
| `lines[].quantity` | 1 to 10000. |
| `lines[].unitPrice` | 0 to 1000000, 2 decimals at most. |

### Errors

| Status | When | Legacy body | New service body |
| --- | --- | --- | --- |
| `400` | Input is not valid or cannot be read | `{"error":"..."}`, first problem only | Problem details with `errors` for every field. No `errors` when the body cannot be read as JSON. |
| `404` | Invoice or route does not exist | `{"error":"Invoice not found"}` or empty | Problem details |
| `405` | Method is not supported | Empty | Problem details |
| `409` | Pay or cancel on an invoice that is not open | `{"error":"..."}` | Problem details |
| `415` | Body is not `application/json` or `text/json`, or has no content type | Empty | Problem details |
| `500` | Unknown customer or date overflow on create (legacy only), or an unexpected error | `{"error":"Unexpected error"}` | Problem details |
| `503` | In mode `New`, the cluster of the route is not loaded in the proxy | Empty | Empty |
| `502` | Gateway cannot reach the side that should answer | Empty | Empty |
| `503` | New service cannot reach the database (connection, timeout or transient error) | n/a | Problem details, title `Database is not available` |

## Configuration

Gateway:

| Setting | Default | Meaning |
| --- | --- | --- |
| `Strangler:SwitchFile` | empty | Path of the JSON file with the switches. It is read again on change. Its values win over all other sources. `appsettings.Development.json` and Docker Compose set it to `config/strangler.json`. |
| `Strangler:Routes:{routeId}:Mode` | `Legacy` | `Legacy`, `Shadow` or `New`. `{routeId}` must be a route in `ReverseProxy:Routes`. |
| `Strangler:Routes:{routeId}:NewPercent` | `100` | 0 to 100. Used in mode `New`. |
| `Strangler:Routes:{routeId}:NewCluster` | empty | Cluster of the new service. Required for `Shadow` and `New`. |
| `Strangler:StickyHeader` | `X-Client-Id` | Request header that keeps a client on one side during a percentage rollout. |
| `Shadow:QueueCapacity` | `100` | 1 to 10000 waiting comparisons. `QueueCapacity` times `MaxBodyBytes` must not be over 268435456 (256 MiB). |
| `Shadow:Concurrency` | `4` | 1 to 32 comparisons at the same time. |
| `Shadow:TimeoutSeconds` | `5` | 1 to 60. |
| `Shadow:MaxBodyBytes` | `1048576` | 1024 to 10485760. |
| `Shadow:LogValues` | `true` | `false` logs where responses differ but not the values. |
| `ReverseProxy` | see `appsettings.json` | Standard YARP routes and clusters. |

A value that is not valid stops the start. The same value in a reload is rejected and logged.

Legacy and the new service need one setting, `ConnectionStrings:Billing`. Docker Compose reads `MSSQL_SA_PASSWORD` from `.env` (see `.env.example`).

## Tests

```bash
dotnet test --project tests/Strangler.UnitTests
dotnet test --project tests/Strangler.IntegrationTests
```

The integration project needs Docker. It contains:

- **New service tests** on real SQL Server through Testcontainers: every endpoint, limits, the largest allowed invoice, two payments at the same time, database down.
- **Legacy tests** for the customers module and the legacy behaviours the migration depends on.
- **The parity suite.**
- **Gateway tests** against two stub servers: every mode, percentage rollout with and without a client id, shadow difference logging, accepted differences, slow and dead new service, full queue, size limit, rollback by reload, rejected reloads, the switch file, start-up validation.
- **One full walk** through the gateway with the real applications and the real database: legacy, shadow, new for reads, new for writes, rollback.

Run without Docker Compose for the applications (SQL Server still comes from Compose):

```bash
docker compose up --wait sqlserver db-init
export ConnectionStrings__Billing="Server=127.0.0.1,14332;Database=Billing;User Id=sa;Password=Strangler_dev_1;TrustServerCertificate=True"
dotnet run --project src/Legacy.App
dotnet run --project src/Invoices.Service
dotnet run --project src/Gateway
```

Run each `dotnet run` in its own terminal, with the variable set. The gateway is then on <http://localhost:5100>, legacy on 5101 and the new service on 5102.

## Design notes

- **The switch is data, not code.** Routes, clusters and modes are configuration. Moving the next module needs a new route and a new switch, and no change in the gateway code.
- **A switch value is never guessed.** The switch file is parsed strictly. A typo in a value (`"NewPercent": "1O"`) or in a key (`"NewPercnt": 10`) is an error, not a silent default of 100.
- **One comparer for tests and for production traffic.** The parity suite and shadow mode share `ResponseComparer` and the accepted list, so they cannot disagree about what "the same" means.
- **Logic moved out of the database.** Totals, tax and the status rules are C# in the new service and are unit tested. The stored procedures stay only as long as legacy needs them.
- **The legacy schema is the contract while the database is shared.** The new service maps the existing tables and has no migrations. The scripts in `db/` own the schema.
- **Expected failures are one warning line.** Database down in the new service is a `503` with a fixed text; the reason goes only to the log. Any other SQL error is a bug and stays a `500` with an error log. An upstream that is down is one warning line in the gateway.
- **Text from requests and responses cannot forge log lines.** Paths, JSON paths and values lose their control characters before they are logged.
- **Legacy is left as it is.** It has static state, synchronous data access, hand-built JSON and a `500` for an unknown customer. Fixing it is not the point; replacing it safely is.

## Known limits

- The applications connect as `sa` and trust the server certificate. That is for the local demo only.
- There is no authentication. `/_strangler/status` is open on the gateway.
- Shadow mode compares `GET` only, and the copy carries only the `Accept` header of the client. It also assumes that the route has no path transform, and it always calls the first destination of the new cluster.
- The shadow copy runs a moment after the legacy call. A write between the two shows up as a false mismatch.
- The SQL Server image tag is written in `docker-compose.yml` and in the test fixture. Update both together.
- While the database is down, the readiness probe of the new service logs one error line per probe.
- The workflows pin actions by version tag, not by commit.
- Shadow difference logs contain response values. Set `Shadow:LogValues` to `false` when responses hold personal data.
- Shadow counters live in memory and start at zero with the gateway. There are no metrics or traces.
- A rollback by file takes up to about 10 seconds in Docker, because mounted files are polled every 4 seconds.
- The percentage rollout is per request or per `X-Client-Id`. It does not know tenants or users.
- Legacy also reads the list filters from a form body on a `GET`. The new service reads the query string only.
- `HEAD` is not routed to the new service. Legacy answers it with `405`.
- Legacy takes an invoice number from the sequence before it checks the customer, so a failed create leaves a gap in the numbers.
- The list endpoint has no paging. It returns at most 500 rows on both sides, because that is what the legacy contract does.
- Images are built for amd64 and arm64, but SQL Server itself is amd64 only.

## License

[MIT](LICENSE)
