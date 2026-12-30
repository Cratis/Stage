---
title: Named sinks
description: How Stage carries Screenplay sink declarations into Chronicle when running or rendering a model, what the manifest lists, and how named-sink reads work.
---

A Screenplay model can name the sinks its read models and graphs are stored in. `sink Reporting for readmodels` and `sink People for graphs` declare a sink at the application root, and a `sink <Name>` directive in a read model or a graph chooses one. A read model or graph that names no sink uses the default sink of its kind, so a model without sinks behaves exactly as it always has. The model never names an engine: whoever runs the application maps each name to storage, through Chronicle's [named sinks configuration](/chronicle/hosting/configuration/sinks/).

```text
sink Reporting for readmodels
sink People for graphs

module Organization
  feature Chart
    slice StateView Directory
      readmodel Listing
        sink Reporting
        id   PersonId key
        name PersonName
```

## How sinks are carried

Sinks are realization metadata, like `passive`: they sit outside the portable executable model, so adding, changing or removing a `sink` directive leaves the model's ESM bytes and revision unchanged. Stage carries them in `ApplicationRealization.Sinks` (`RealizedSinks`): the declared sinks with their kinds, the sink of each read model that names one, and the sink of each graph that names one.

For rendering, the sinks travel in their own hashed profile input, `cratis-realization:sinks`, so changing a `sink` directive changes the render input hash even though the revision stays the same. A model without sinks adds no input, and its render input hash is the one it always had. Source-backed planning adds the input itself; a programmatic caller uses `CratisRendering.WithRealization(profile, compilation)` or `CratisRendering.WithSinks(profile, compilation)` from the same compilation. A malformed, duplicate, noncanonical or inconsistent input fails profile admission: one that names a read model or graph the model does not declare, a sink the model does not declare, or a sink of the wrong kind.

## Running a model

The semantic engine answers commands and queries over read models in process, so a read model's sink does not change how Stage answers it, and Stage registers no read model with a sink.

Graphs are projected only by the kernel's graph sink. `SemanticGraphMirrors` registers each graph's read model with the kernel and sets the sink name from the model, so a graph that names `People` is registered with `SinkDefinition.Name = "People"`. `Stage__Graph__SinkType` still chooses the sink type, Neo4j by default. The kernel Stage runs against must configure every named graph sink, or it refuses the registration; see [Graph rendering](graph-rendering.md) for the graph sink itself.

## The published package

The package's `manifest.json` lists the declared sinks with their kinds, in declaration order, and an empty list when the model declares none:

```json
"sinks": [
  { "name": "Reporting", "kind": "readmodels" },
  { "name": "People", "kind": "graphs" }
]
```

A runtime that deploys the package uses the list to check that the deployment maps every name before the kernel refuses a registration. The property is additive: the schema version stays `1`, and a manifest written before sinks existed reads as having none. See [Published applications](published-applications.md#manifestjson).

## Rendering

A read model or graph that names a sink renders Chronicle's `[Sink("<Name>")]` attribute: on the read model's record, and on every node and edge record of the graph, since Chronicle requires all elements of one graph to name the same sink. Screenplay refuses a sink on a passive read model (`PLAY0935`), as Chronicle's `CHR0069` refuses `[Sink]` with `[Passive]`.

The rendered `docker-compose.yml` configures the development kernel with one configuration per declared sink, so the rendered application runs without further setup:

| Sink kind | Kernel configuration |
| --- | --- |
| `readmodels` | `Type: MongoDB` on the development image's own MongoDB, `mongodb://localhost:27017` |
| `graphs` | `Type: Neo4j` on the development Neo4j server, `bolt://neo4j:7687`, user `neo4j`, `DatabaseMode: Single`, with the password read from `NEO4J_PASSWORD` as the graph scaffold does |

The variables are `Cratis__Chronicle__Sinks__Configurations__<Name>__*` on the `chronicle` service. The kernel's default sinks are left as they are. A deployment replaces these with its own storage for each name.

The application's `appsettings.json` maps each `readmodels` sink to the same development MongoDB, so the application reads a read model where the kernel writes it, out of the box:

```json
"MongoDB": {
  "Server": "mongodb://localhost:27017",
  "Database": "Organization",
  "Sinks": {
    "Reporting": {
      "Server": "mongodb://localhost:27017"
    }
  }
}
```

The Chronicle client finds a read model's or graph's sink from its `[Sink]` attribute, so its own configuration does not change. A model without `readmodels` sinks gets no `Sinks` section, and `graphs` sinks are never listed there: Arc's MongoDB support only reads read models.

### A query over a read model in a named sink

A rendered query reads its read model through Arc's MongoDB support (`WithMongoDB`). The Arc release Stage pins reads a read model marked `[Sink("<Name>")]` from the server configured for that sink, `Cratis:MongoDB:Sinks:<Name>:Server` (or `ServerFile`, a file holding the connection string, such as a mounted secret). Sink names are case-insensitive. The database name is the one the default connection uses, on the sink's server. Observable queries read the same way. So a query over a read model in a named sink renders like any other query.

A deployment that stores a sink on another server sets that server for the application too, for instance with the environment variable `Cratis__MongoDB__Sinks__Reporting__ServerFile`, next to the kernel's `Cratis__Chronicle__Sinks__Configurations__Reporting__*`.

Graph queries are not rendered at all yet (`STAGE-ESM-068`, see [Graph rendering](graph-rendering.md)): Arc does not read a named Neo4j sink per graph, so a query over a graph is refused whatever sink the graph names.

| Code | Meaning |
| --- | --- |
| `STAGE-ESM-069` | Retired for named sinks. Stage refused a query over a read model in a named sink while its pinned Arc read every rendered query from the application's own database. It is no longer emitted for that since Stage pinned an Arc that reads named sinks, and the number is not reused for it. The same number also names the [secret read model property](compliance-rendering.md) warning, which is still emitted. |

## External service sinks

A sink can name an external HTTP or gRPC service instead of an engine. The external service is the storage: nothing is materialized in Chronicle, and the read model is in the shape the service expects. The model declares the service with its write operations and a sink that names the service and the operations it uses, and a read model chooses the sink as it chooses any other; see Screenplay's [sinks reference](/screenplay/) for the syntax.

```text
service CustomersApi http
  allow writes
  operation PutCustomer    upsert PUT    /customers/{key}
  operation DeleteCustomer remove DELETE /customers/{key}
  operation GetCustomer    read   GET    /customers/{key}

sink Customers for readmodels
  external CustomersApi
    upsert PutCustomer
    remove DeleteCustomer
    read   GetCustomer
    replay allowed
```

`replay` is optional. Three terms are easy to confuse, and Stage carries all three:

| Term | Meaning |
| --- | --- |
| **Idempotent operation** | A write operation (`upsert` or `remove`) whose repetition leaves the same result. The model states it with an `idempotent` or `not idempotent` line under the operation; when an HTTP operation says nothing, its verb decides (`GET`, `PUT` and `DELETE` are idempotent, `POST` and `PATCH` are not). A gRPC write operation has no verb, so the model must state it. A read is inherently safe and states nothing. |
| **Idempotency key** | The mechanism: every write carries a stable key (an `Idempotency-Key` header for HTTP, metadata for gRPC) that a service can use to ignore a repeat. Stating `idempotent` says the service honors it, or that the write is naturally repeatable. |
| **Replay policy** | `replay allowed` or `replay none` on the sink. It can only narrow what the operations allow. Left out, the sink replays when every write operation it uses is effectively idempotent, and does not otherwise. |

Screenplay checks the combination (`PLAY1290` to `PLAY1292`, see its [sinks reference](/screenplay/)); Stage renders what the model says and nothing it did not say.

The model says what a service does, never where it is or who may call it. Stage carries the services and the external sinks in the same hashed `cratis-realization:sinks` input, so changing a route, header, key field, operation or replay mode changes the render input hash even though the model's revision stays put. A model that declares no external service adds nothing to the input. A profile whose input names a service or operation the model does not declare, an operation of the wrong role, a service that does not allow writes, or an external sink that is not a read model sink fails profile admission.

### Rendering

A read model whose sink names an external service renders Chronicle's `[ExternalServiceSink]` attribute in place of `[Sink]`:

```csharp
[ExternalServiceSink("CustomersApi", "PutCustomer", Remove = "DeleteCustomer", Read = "GetCustomer", Replay = ExternalServiceReplay.Allowed)]
[ReadModel]
public record Listing(PersonId Id, PersonName Name);
```

`replay none` renders `Replay = ExternalServiceReplay.None`, which makes the observer that writes the read model non-replayable. A sink that states no replay renders no `Replay` value, so the Chronicle client derives it from the operations (`ExternalServiceReplay.Derived`); Stage never renders a replay value the model did not state. The rendered application also gets `GeneratedExternalServices/Registration.cs`, a hosted service that registers each service a chosen sink names, with its write operations, through the typed external service builder of the Chronicle .NET client, and keeps registering until the kernel accepts it.

The builder has one method per verb, so the verb and its idempotency default are one decision: `HttpPutUpsert`, `HttpPostUpsert`, `HttpPatchUpsert`, `HttpDeleteRemove`, `HttpPostRemove`, `HttpGetRead` and `HttpPostRead` for HTTP (preceded by `Http` and `AllowWrites`), `GrpcUpsert`, `GrpcRemove` and `GrpcRead` for gRPC. What the model states is rendered through the operation's configure callback, even when it equals the verb default, so the declaration says what the author said:

```csharp
service
    .Http(url)
    .AllowWrites()
    .HttpPutUpsert("PutCustomer", "/customers/{key}")
    .HttpPostUpsert("CreateCustomer", "/customers", operation => operation.Idempotent())
    .HttpDeleteRemove("DeleteCustomer", "/customers/{key}")
    .HttpGetRead("GetCustomer", "/customers/{key}", operation => operation.WithoutBody());
```

A gRPC write operation takes the choice as an explicit argument, since gRPC has no default:

```csharp
service
    .Grpc(url)
    .AllowWrites()
    .GrpcUpsert("PutBalance", "ledger.Balances/Put", "balanceId", ExternalServiceIdempotency.Idempotent, bodyField: "balance")
    .GrpcRemove("DeleteBalance", "ledger.Balances/Delete", "balanceId", ExternalServiceIdempotency.NotIdempotent)
```

Stage hashes the stated idempotency and the stated replay in the same sinks input; a profile written before they existed reads as stating neither, and its digest does not change. `Program.cs` adds it next to the other generated registrations. A service that no chosen sink names is not registered.

Where the service is comes from configuration. `appsettings.json` holds a development placeholder, `ExternalServices:<Name>:BaseUrl`, and the registration also reads `ExternalServices:<Name>:BearerToken` when it is set. Nothing writes a secret.

An external sink needs no kernel sink configuration and no `Cratis:MongoDB:Sinks` mapping, so the compose file and `appsettings.json` carry nothing for it.

### Queries over a read model in an external service

The service is the only copy of the state, and the kernel reads one instance back through the service's `read` operation. So a snapshot query of one instance by its key renders, through `IReadModels.GetInstanceById`. Any other query, a list, a filtered or a live one, is refused with `STAGE-ESM-098`.

### Running a model

The semantic engine still holds the read model in process. When the host starts, in the sandbox and in a published application, it registers each service a chosen sink names, with its write operations and the base URL from `Stage__ExternalServices__<Name>__BaseUrl` (a development placeholder when unset), with the kernel, and then registers each read model a flat projection produces together with that projection and the external service sink, so the kernel writes it to the service. The replay it registers is the effective replay the compiler computed: the stated one, otherwise allowed when every write operation is idempotent and not allowed when one is not. The Chronicle contract Stage pins does not carry per-operation idempotency yet, so the sandbox registers the operations without it; the registered replay is unaffected. A read model that a reducer folds, or a projection the mirror cannot express exactly, stays in process and is reported as `STAGE-SINK-002`. A kernel that refuses the services or the read models does not stop the host; the read models stay in process and the refusal is reported once as `STAGE-SINK-001`.

The published package's `manifest.json` lists each service with its protocol under `externalServices` and names the service of an external sink in `externalService`, so the deployment knows which base URLs to supply. Both properties are additive and absent when the model declares no external service.

| Code | Meaning |
| --- | --- |
| `STAGE-ESM-098` | A query over a read model stored in an external service that is not a snapshot lookup of one instance by its key. |
| `STAGE-SINK-001` | The kernel did not accept the external services or the read models stored in them (warning). |
| `STAGE-SINK-002` | A read model stored in an external service is held in process, because the kernel cannot write it exactly (warning). |
