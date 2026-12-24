---
title: URLs of a running Stage
description: Cratis Stage serves its API, Scalar reference, and Chronicle Workbench on port 9090. Find legacy command and query routes and response envelopes.
---

A play session serves everything a caller needs on **one port**: the model's own API, the Scalar reference and
the Chronicle Workbench, all on `9090`. Everything below assumes it was published as itself:

```bash
docker run --rm -p 127.0.0.1:9090:9090 -v "$PWD":/eventmodel cratis/stage:latest
```

The semantic engine is the default. Its admitted API surface and in-process read-model browser are described
under [Semantic execution](../docker/index.md#opt-in-to-semantic-execution). The legacy EventModel surface below
remains available with `Stage__Runtime__Engine=eventmodel` (or `--engine=eventmodel` on the Host executable).
That engine is deprecated, logs one warning at startup, and will be removed in Stage v6.

Nothing needs to be discovered by hand — start at the Scalar reference and click.

> **Two modes.** Everything on this page describes the **sandbox** (the default). A host started in
> [published mode](published-applications.md) serves only the frontend, the model's `/api` operations, Arc's
> `/.cratis/*` operations and a handful of `/stage/*` documents, marked **yes** in the Published column below. The
> tooling routes, marked **not mapped**, are never mapped there, and a request under `/scalar`, `/openapi`,
> `/workbench`, `/read-models`, `/stage/read-models`, `/stage/load`, `/stage/semantic`, `/stage/lifecycles`,
> `/stage/invocations` or `/stage/extensions` answers `404`.

| Route                                                         | Sandbox | Published                                         |
| ------------------------------------------------------------- | ------- | ------------------------------------------------- |
| Frontend and `/api/...` model operations                      | yes     | yes                                               |
| `/.cratis/*` Arc operations                                   | yes     | yes                                               |
| `/assets/*` (files from the model's `assets` folder, for example a layout's `logo image`) | yes | rendered applications copy them through `.frontend/public/assets/` into the built static web root |
| `/stage/status` (`?wait=<seconds>` holds the request while the session is `loading`), `/stage/scene`, `/stage/routes`, `/stage/locales`, `/stage/strings/{locale}` | yes | yes |
| `/stage/model-references`                                     | no      | yes                                               |
| `/scalar`, `/openapi`                                         | yes     | not mapped                                        |
| `/workbench`                                                  | yes     | not mapped                                        |
| `/read-models`, `/stage/read-models`                          | yes     | not mapped                                        |
| `/stage/load`, `/stage/semantic/*` (admission, specification runs) | yes | not mapped                                      |
| `/stage/semantic/journeys/replay` (replay recorded journeys, `POST`) | yes | not mapped                                    |
| `/stage/packages`                                             | yes     | yes (runtime metadata)                            |
| `/stage/packages/files/**` (files of the approved [custom packages](custom-packages.md)) | yes, when a package set is configured | yes, when a package set is configured |
| `/stage/lifecycles` (see [State machines and workflows](state-machines-and-workflows.md)) | yes | not mapped |
| `/stage/invocations` (see [Durable ability invocations](ability-invocations.md)) | yes | not mapped |
| `/stage/extensions`, `/stage/extensions/*` (see [extension packages](../extensions/packages.md), [execution tiers](../extensions/execution-tiers.md) and [inbound traffic](../extensions/inbound-traffic.md)) | yes, when extensions are loaded | not mapped |
| `/stage/sandbox/acting-user` (see [Sandbox acting-user selection](#sandbox-acting-user-selection)) | yes, with development users enabled | not mapped |

## Session language

To open a live Stage session in a specific language, add `?locale=fr-CA` to the session URL, before any `#` screen fragment. Stage matches the tag against `/stage/locales` without regard to case. If the tag is missing, invalid, or not offered, Stage starts in the first locale on that list: the model's default.

Each `$strings` key resolves independently: Stage tries the selected locale, its parent cultures, and then the default locale. If none supplies the key, the screen shows the original `$strings` reference.

To measure translation coverage, pass the ordered locale list and the dictionaries from `/stage/strings/{locale}` to `resolveStageDictionaryKey(locales, catalogs, locale, key)` from `@cratis/stage.runtime`. The result contains the stored text and the locale that supplied it, or the key itself with no locale. For each offered locale, count the keys whose source locale differs from that locale, including keys without any source.

## Model assets

Place model-owned images and other static files in `assets/` beside the model sources.
The sandbox serves them at `/assets/<path>`. An application render includes the same
binary bytes at `.frontend/public/assets/<path>` (under `Source/{ProjectName}/` with
service layout). Vite serves that public directory in development and copies it to
`wwwroot/assets/` on build; the URL remains `/assets/<path>`. This does not add a
model-folder file server to published hosts.

Rendering does not follow links or include hidden entries, `.play` sources or unsafe
file names. Files over 5 MiB, exceeding the 25 MiB total, or colliding by case are
omitted with warning `STAGE-ASSET-001`. Root-level `index-<hash>.js`, `index-<hash>.css` and hashed-bundle
source-map names are reserved for Vite and omitted with `STAGE-ASSET-002`. A file or folder
that cannot be read is omitted with `STAGE-ASSET-003`; rendering continues.

## Start here

| URL                                     | What it is                                                                                                                                                |
| --------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `http://localhost:9090/scalar/v1`       | **The API reference.** A Scalar UI over the model's operations, with a request builder that executes them. `http://localhost:9090/scalar` redirects here. |
| `http://localhost:9090/openapi/v1.json` | The OpenAPI document behind it. Framework infrastructure operations and Stage's own `/stage` and `/workbench` endpoints are stripped, so it describes **only** the model's own commands and queries. |
| `http://localhost:9090/workbench`       | **The Chronicle Workbench** — event stores, event types, observers and read models for the session.                                                       |

The Scalar page is the authoritative list of what a session exposes: it is generated from the endpoints Arc
actually mapped for the model that was loaded. Reached through a path-prefixed reverse proxy that sends the
`X-Forwarded-*` headers, both it and the OpenAPI document's `servers` entry report the public address — see
[Behind a reverse proxy](../docker/index.md#behind-a-reverse-proxy).

## Command endpoints

Every command in the model becomes a `POST`, at a route built from where the command sits in the model —
module, feature, any sub-feature, **slice**, then the command name, each normalized using Arc's route conventions.
The canonical route always includes the command name, even when it is the only command:

```text
POST /api/<module>/<feature>[/<sub-feature>]/<slice>/<command>
POST /api/<module>/<feature>[/<sub-feature>]/<slice>/<command>/validate
```

For an `Invoicing` module with an `InvoiceManagement` feature holding a `RegisterInvoice` slice and command,
and an `Adjustments` sub-feature holding an `ApplyDiscount` slice and command:

```bash
curl -X POST http://localhost:9090/api/invoicing/invoice-management/register-invoice/register-invoice \
    -H "Content-Type: application/json" \
    -d '{"invoiceNumber":"INV-1042","customerId":"11111111-1111-1111-1111-111111111111"}'

curl -X POST http://localhost:9090/api/invoicing/invoice-management/adjustments/apply-discount/apply-discount \
    -H "Content-Type: application/json" \
    -d '{"invoiceId":"…","percentage":10,"reason":"Loyal customer","requiresReview":false}'
```

The **`/validate`** variant next to every command takes the same body and runs the command through the pipeline
without executing it — that is what a client's form validation calls. For semantic commands, this dry run
enforces admitted modeled validation and authorization without committing facts. The legacy EventModel path
does not enforce those modeled rules or policies.

For produced event mappings, `$context.tenant` is the portable tenant ID translated from the command's Arc tenant, and
`$context.causedBy.subject`, `.name`, and `.userName` resolve from the caller's identity (`subject` uses the
same ID as `$context.identity.id`). An anonymous caller has no ID, so identity-sourced event properties receive
empty strings. Arc's named `Default` and unresolved `NotSet` tenants both map to the zero-GUID string.
A request without a tenant header uses this default identity, matching reducers in Chronicle's default namespace.
Chronicle's explicit `NotSet` namespace remains an empty portable tenant; it is not Arc's no-header request case.
Named tenants keep their exact values and casing. Empty named tenants and zero-GUID names are rejected as ambiguous.
Tenant mappings remain text; use a string-backed tenant concept.

Stage reports a rejected Chronicle append as an unsuccessful command, not as a successful response with no
read-model changes. Constraint rejections return validation results with the constraint name and message;
schema or other append failures return an error result. A produced property sourced from an unsupported
`$context` path also fails the command instead of appending a partial event.

The body is the command's modeled payload, and the reply is Arc's standard `CommandResult` envelope:

```json
{
    "response": {
        "invoiceNumber": "INV-1042",
        "customerId": "11111111-1111-1111-1111-111111111111"
    },
    "correlationId": "a870543c-f442-4ee9-913e-25cecb7b9c7a",
    "isSuccess": true,
    "isAuthorized": true,
    "isValid": true,
    "hasExceptions": false,
    "validationResults": [],
    "exceptionMessages": []
}
```

## Query endpoints

Every read model in the model gets two queries by convention — one for a single instance and one for all of them
— named `Get<ReadModel>ById` and `All<ReadModels>`, kebab-cased into the route:

```text
GET /api/<module>/<feature>[/<sub-feature>]/<slice>/get-<read-model>-by-id?id=<id>
GET /api/<module>/<feature>[/<sub-feature>]/<slice>/all-<read-models>
```

For the `InvoiceList` slice and its `InvoiceListReadModel`:

```bash
curl "http://localhost:9090/api/invoicing/invoice-management/invoice-list/all-invoice-list-read-models"
curl "http://localhost:9090/api/invoicing/invoice-management/invoice-list/get-invoice-list-read-model-by-id?id=$ID"
```

Both queries read the documents the modeled projection built in the session's Chronicle, using the first 500
instances of the read model. `All<ReadModels>` returns that window. `Get<ReadModel>ById` searches the same window
for an instance whose identity matches `id` (compared case-insensitively) and returns `data: null` when none does,
including an instance that exists beyond the first 500.

Snapshot queries return one-shot results. A live (`observable`) query declared in the model returns
a subject that replays the current result and emits again whenever a committed command or
outside fact changes it: a plain GET can answer 202 before the first emission,
`?waitForFirstResult=true` waits for a 200 result, and `Accept: text/event-stream` subscribes
to SSE updates. Conventional `All<ReadModels>` and `Get<ReadModel>ById` queries stay one-shot.
Generated React routes use the wait flag and subscribe over SSE.

Every query the model declares is also served under its own name, so `query AllWorkItems => WorkItemSummary[]`
answers at `.../all-work-items`. A query that shares a conventional name takes that name's place. A query the model
narrows with `by` only returns what its argument names. Given this declaration:

```screenplay
query CommentsForWorkItem => observable CommentView[]
  by workItemId WorkItemId
```

the query only returns instances whose `workItemId` matches the argument:

```text
GET /api/<module>/<feature>[/<sub-feature>]/<slice>/comments-for-work-item?workItemId=<id>
```

The match compares the read-model property with the argument case-insensitively, and falls back to the instance
identity when the read model does not carry the property. A missing or empty argument returns an empty result, never
the whole read model. `All<ReadModels>` keeps returning every instance, but when a caller supplies a modeled `by`
parameter such as `?workItemId=<id>`, it applies the same narrowing.

Each answers with Arc's `QueryResult` envelope. On success, `isAuthorized` is `true` and `data` holds the
instances — an array for `All<ReadModels>`, a single object for `Get<ReadModel>ById`. Each instance carries its
identity as `id` next to the properties the projection wrote:

```json
{
    "data": [
        {
            "id": "8f14e45f-ceea-467a-9c2b-1b7f2ec2a1c1",
            "name": "Test item"
        }
    ],
    "isAuthorized": true
}
```

**Pass the `id` a previous response returned, URL-encoded — do not assume it is a GUID.** Stage reads the identity
from the kernel document and normalizes it to text:

| Kernel identity                   | Returned `id`                                                                                          |
| --------------------------------- | ------------------------------------------------------------------------------------------------------ |
| String                            | The string, unchanged (it can be empty)                                                                |
| Number                            | Invariant text, so `42.0` is `42`                                                                      |
| Boolean                           | `True` or `False`                                                                                      |
| Composite object of scalar values | The values joined with `_`, ordered by property name, so `{"region":"west","number":42}` is `42_west` |

When a document has a lowercase `id`, only that field binds the identity; a modeled property named `Id` or `ID` stays
an ordinary property. A document without a lowercase `id` falls back to a legacy uppercase `Id`.

A document Stage cannot read fails the **whole** query with `InvalidStageReadModelDocument` rather than being
silently dropped from the result. That covers a document that is not a JSON object or is not valid JSON, a missing
or `null` identity, and an identity that is an array or a composite containing a `null` or array value.
Arc returns it as an error result (`hasExceptions`, HTTP 500).

**Modeled query authorization is not enforced yet.** Stage does not yet receive Screenplay's executable query authorization, so a modeled `authorize` on a query is not
evaluated: a session's queries allow anonymous access and answer anyone who can reach the port. The session is a
disposable sandbox holding only the events it appended, but treat it as unprotected — bind its published ports to
loopback or reach it only through an authenticated proxy. Filters in Arc's query pipeline can still reject a
query; a rejected query answers `403` with `isAuthorized: false` and no data, without reading Chronicle.

Every query endpoint also accepts the HTTP `QUERY` method, carrying its arguments in a JSON body instead of the
query string — useful when arguments are too large or too structured for a URL. The alternate method has the same
outcomes as `GET`: the same data, the same errors, and the same pipeline rejections. Set
`Cratis:Arc:GeneratedApis:EnableQueryHttpMethod` to `false` to disable `QUERY` on both canonical paths and
compatibility aliases without disabling `GET`. Canonical query names are always included.
OpenAPI describes the `GET` operation; Arc keeps the alternate `QUERY` transport out of API description while
mapping it at the same canonical path when enabled.

### Which route a screen calls

The scene served at `/stage/scene` attaches a `route` to every element that reads data. An element declared as
`data AllWorkItems` gets the route of `AllWorkItems` and nothing else, even when another query such as
`WorkItemById` returns the same read model. An element that names only a read model gets that read model's
`All<ReadModels>` route. `/stage/routes` maps each query and command by its own name.

One fallback is defined: an unkeyed collection binding (`data AllWorkItems` with no `by`) whose query has no endpoint
of its own reads its read model's `All<ReadModels>`, which answers the same rows. A keyed binding such as
`data CommentsForWorkItem by workItemId` is never widened to the unfiltered collection.

When a name otherwise matches no endpoint, or several distinct ones (the same query name in two slices, for
example), Stage attaches no route rather than guessing. The element then carries `routeStatus` (`unresolved` or `ambiguous`) and a
`routeDiagnostic` naming the candidates. `/stage/routes` leaves an ambiguous name out and lists it under
`diagnostics`.

## Legacy compatibility and admission

Legacy aliases preserve **actual historical routes**, not guessed command-suffix routes:

- A feature/sub-feature with **one command** historically mapped `POST /api/<module>/<feature>[/<sub-feature>]`
  and its `/validate` variant. For the singleton `RegisterInvoice` example, the aliases are
  `/api/invoicing/invoice-management` and `/api/invoicing/invoice-management/validate`.
- With multiple commands at the old feature location, Arc included each command name. Unique old command-name
  routes and their validation routes remain aliases.
- Conventional query aliases omit the slice, for both `GET` and `QUERY`, when uniquely owned.

An alias is registered only if its **HTTP method and normalized path** uniquely identify an operation across the
complete generated Stage command/query surface. Aliases execute the same Arc handler with the same metadata
semantics, not a redirect. They are excluded from OpenAPI and introspection advertises only canonical routes.

For example, `Orders / Checkout / PlaceOrder / DoIt` and `Orders / Checkout / CancelOrder / DoIt` remain distinct
commands and have stable canonical routes:

```text
POST /api/orders/checkout/place-order/do-it
POST /api/orders/checkout/cancel-order/do-it
```

The ambiguous legacy `POST /api/orders/checkout/do-it` and `/api/orders/checkout/do-it/validate` are **not registered**;
both return **404**, never the first or last declared command. Changing declaration order does not change ownership.

A canonical collision is different: Stage refuses to start with **`AmbiguousStageHttpSurface`**. Diagnostics identify
the HTTP method, normalized path, operation kinds, slice IDs, and qualified artifacts. This admission also rejects
case/kebab/sanitization collisions, omitted collection/type identity collisions, cross-depth execute/validation
collisions, and a canonical route that would take over another operation's legacy URL—even an ambiguous legacy URL.
The entire modeled surface is admitted before providers, dynamic CLR types, modeled endpoint mapping, or Chronicle
connection; a rejected model does not publish a partial modeled surface. This is an HTTP-host boundary, not a
compiler restriction on equal command names in different slices. No collection segments, hashes, or order-based
suffixes are invented to resolve conflicts.

## Discovering the surface programmatically

Two endpoints list what the session exposes, for tooling that would rather not parse OpenAPI:

| URL                                      | What it returns                                                                     |
| ---------------------------------------- | ----------------------------------------------------------------------------------- |
| `http://localhost:9090/.cratis/commands` | Every command: name, namespace, type, and its payload schema.                       |
| `http://localhost:9090/.cratis/queries`  | Every query: name, fully qualified name, read model type, and its arguments schema. |

The `route` fields use the same host-owned generated-API options as endpoint mapping: canonical paths include
the slice and do **not** include an extra `/stage` segment. Command CLR names and fully qualified query identities
are unchanged. Compatibility aliases do not add extra introspection entries.

## Framework endpoints

Arc's own infrastructure is served under `/.cratis` on the same port. It is deliberately absent from the OpenAPI
document, but it is there:

| URL                                                                                          | Purpose                                                                                  |
| -------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------- |
| `/.cratis/me`                                                                                | The current identity; answers `401` when the sandbox caller is anonymous.                |
| `/.cratis/users`, `/.cratis/tenants`                                                         | Development identity endpoints — the users and tenants a client can switch between.      |
| `/.cratis/identity-details/schema`                                                           | The schema of the identity details the app provides.                                     |
| `/.cratis/queries/ws`                                                                        | WebSocket transport for observable queries (a plain `GET` fails — it needs the upgrade). |
| `/.cratis/queries/sse`, `/.cratis/queries/sse/subscribe`, `/.cratis/queries/sse/unsubscribe` | Server-Sent Events transport for observable queries.                                     |
| `/.cratis/queries/health`                                                                    | Observable query health. Answers `202` until it has produced its first result.           |

These observable transports serve the model's live queries; snapshot queries and the
conventional `All`/`ById` queries remain one-shot.

The **`X-Correlation-Id`** request header is honored on every call, to correlate the call with what it caused. No header
selects a separate set of the model's data: a Stage host runs [one scope](../docker/index.md#one-scope).

## Sandbox acting-user selection

The live Stage browser uses `/stage/sandbox/acting-user` only in a development sandbox with
`Stage:Sandbox:Users=true` and at least one modeled user. It is unavailable in Production and published mode.
Like the modeled-user identity headers, it requires a loopback connection and local Host unless
`Stage:Sandbox:UsersAllowRemote=true`. See [Development users](../docker/index.md#development-users) for setup and security limits.

| Method | Result |
| --- | --- |
| `GET` | `{ "enabled": true, "users": [{ "name": "kari", "displayName": "Kari Nordmann", "personas": ["SchemaSteward"] }], "current": "kari" }`; `current` is `null` without a valid selection. No roles or claims are accepted from the browser. |
| `PUT` | JSON `{ "name": "kari" }` selects that modeled name; `{ "name": null }` clears it. Returns `204` and sets or deletes the name-only session cookie. |

PUT requires a same-origin Origin header, and any Sec-Fetch-Site header must be `same-origin`. A rejected origin returns
`403`, non-JSON content returns `415`, and an unknown name or malformed body returns `400`, without changing the cookie.
Requests outside the sandbox access boundary return `404`. These routes are Stage-only and absent from OpenAPI.
The browser reloads only after a successful mutation; a failed switch leaves the current caller in place.

## The Chronicle Workbench

The session's event store is a real Chronicle event store, and the Workbench is the window into it —
event types, event streams, observers, projections and read models:

```text
http://localhost:9090/workbench
```

It is served on the **model's own port**, alongside everything else, so publishing `9090` is all a session needs.
Nothing has to be signed into: a play session's kernel runs with authentication turned off, because it is
embedded in the container with its only client and is thrown away with it.

**Find the session by its generated name.** Each session gets a Docker-style event store name (`brave-mendel`,
`nifty-turing`, …), printed in the host's startup log and shown in the Workbench.

Reached through a path-prefixed reverse proxy, the Workbench follows the prefix like the rest of the session —
the Stage tells the page where it is being served from, so a session proxied at
`https://studio.example.com/api/play/<session>/` has its Workbench at `…/api/play/<session>/workbench`.

:::note
The kernel's own port, `35000`, still serves the Workbench directly and carries the gRPC the Stage host uses to
talk to it. Publishing it is optional — everything a caller needs is on `9090`.

Reaching `35000` directly is **HTTPS only**: the port multiplexes HTTP/1.1 and HTTP/2 through ALPN, which
requires TLS, so `http://localhost:35000` returns nothing at all (`ERR_EMPTY_RESPONSE` in a browser,
`curl: (52) Empty reply from server`). The certificate is self-signed, so accept the browser warning once (and
use `curl -k` from the command line).
:::

## What the endpoints do today

Runtime behavior depends on the selected engine. The default **semantic engine** enforces admitted modeled
command validation and authorization, including authenticated-caller checks, roles, claims, and logical policy combinations,
before producing facts. Invalid or denied commands return validation or authorization failures in Arc's
`CommandResult` without appending facts. `/stage/semantic/admission` reports supported and unsupported artifacts;
unsupported rules or policies are refused rather than ignored, and so is an extension package that is not allowed, not signed or
not the one the lock pins (see [extension packages](../extensions/packages.md)). `/stage/extensions` lists the loaded extension packages and
the ones refused, and `/extension-assets/{id}/{path}` serves a package's frontend. Described command handlers still require a target
implementation. Sandbox persona identities are for playing the model, not a production security boundary.

The legacy HTTP surface above and the separate verification and rendering paths retain these limits:

- A **legacy EventModel command** accepts its payload, evaluates its modeled `produces` mappings, appends the resulting facts to
  Chronicle, and echoes the payload as the response. This legacy path does not enforce modeled command validation
  rules or authorization policies and must not be treated as a production security boundary.
- A **legacy EventModel query** reads the first 500 projected documents of its read model from Chronicle and returns
  them, or the one matching `id`. Modeled query authorization is not yet enforced; only Arc query-pipeline filters can reject
  a query. A document Stage cannot read fails the whole query with `InvalidStageReadModelDocument`.
- The **specification runner** checks modeled facts and expectations, but that verification is model-level. It is
  not a substitute for executing every slice through the runtime or a rendered application.
- The separate **legacy syntax-based renderer** writes reviewable backend source. It preserves role-only alternatives and
  authenticated-only authorization exactly on each generated query method. Unsupported authorization raises
  `STAGE-AUTH-001` and faults the render operation. Because output is currently written directly, a failed target
  is unsafe and incomplete: stale files, including a prior copy of a blocked artifact, can remain physically
  present. The advisory `.stage-render-failed` marker does not disable or delete them. Frontend/UI rendering and
  other model constructs remain incomplete.

Use a session to explore routes, payloads, appended facts, and schemas. Use the specification runner for modeled
expectations, and review/build the renderer output when evaluating generated application behavior.
