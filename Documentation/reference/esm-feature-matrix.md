---
title: ESM versions and features Stage supports
description: Look up which ESM versions and features Stage runs in the sandbox, which it renders, and which it refuses, with the diagnostic code for each.
---

ESM is the canonical Screenplay executable event-model schema. Each model declares a language and semantic
version pair, such as `37.0/37.0`. Stage audits those pairs one by one. Use this page to see what a model of a
given pair can do in the sandbox (`cratis run`), what the generated-application renderer accepts, and what is
refused. The sandbox runs the model; see [How the Stage renders a model](stage-rendering.md) and
[Cratis renderer compatibility](renderer-compatibility.md) for rendering.

## Audited ESM pairs

Stage admits a model whose language and semantic versions are the same audited pair.

| ESM version | Standing |
| --- | --- |
| 1 to 34 | Audited |
| 35 | Refused |
| 36, 37, 38 | Audited |
| 39 | Refused |
| 40, 41 | Audited |
| 43 to 49 | Audited |
| 53, 54 | Audited |
| 32.x minor versions (for example 32.1) | Admitted with a warning that Stage has not audited the pair |
| Any other version, including 33.x, 34.x, 42, 50 to 52 and 55 or later | Refused |
| Language and semantic versions that differ | Refused |

ESM 37 is the command clock, 38 adds graphs, 40 adds graph queries, 43 adds set-once projection mappings and ordered children, 44 to 47 add policies that decide from recorded state and row narrowing, 48 and 49 add agents and the caller's identifier, 53 adds provided values, audiences and availability gates, and 54 adds graph queries that collect nested rows. The models of 37, 38, 40, 41, 43 to 49, 53 and 54 are
admitted, but Stage checks each member they populate against its audit ledger. A member that is not audited is
handled as described in the next section.

## What the sandbox runs and what it refuses

The sandbox refuses a whole model only when it cannot tell what the model means. Everything else is refused for
the single command, trigger, reaction or specification that needs it, and the rest of the model runs.

| Feature | Sandbox | Renderer | Diagnostic |
| --- | --- | --- | --- |
| Application triggers and the reactions they start | Refused individually, not executed; the rest of the model runs | Refused | `STAGE-ESM-024` |
| `now`, `today` and `date of` in scalar command conditions and property validation rules, with default UTC, a fixed application time zone or a literal command calendar | Runs using the supplied operation instant and fixed calendar | Renders using the captured command receipt instant and fixed calendar | — |
| Configurable or context calendars, concept clock rules and reaction-where clock conditions | The commands or reactions that use them are refused; other commands run | Refused | `STAGE-ESM-016` |
| Specification with a canonical offset-bearing `given clock` for an admitted command | Runs using that instant, not an options clock | Renders using that instant | — |
| Specification that sets a time zone or advances the clock | Specifications in that slice are refused | Refused | `STAGE-ESM-016` |
| Configurable application time zone, context members and declared read model property order | Commands and queries run, with properties ordered canonically; specifications in the affected scope are refused | The model is refused | `STAGE-ESM-016` |
| Graph queries (ESM 40) | Run against Neo4j | Refused | `STAGE-ESM-068` |
| Graph queries that collect nested rows (ESM 54) | Read as Chronicle graph views through Arc's graph session | Refused | `STAGE-ESM-068` |
| Screen `available` (ESM 53) | Publishes screen part keys; backend availability registration is required | Publishes exact-name marker parts and a client navigation/route guard; server enforcement stays on commands and queries | — |
| Free screens and their adoptions (ESM 56) | Rendered as Scene screens bound to the query the adopting slice provides; an unprovided need is refused | Rendered by the slice that adopts the screen; refused with the same reason when a need is unprovided | `STAGE-SCENE-*` finding, Screenplay `PLAY1155` |
| Specification event tag expectations (ESM 55) | The specification is refused | The specification is refused | `STAGE-ESM-016` |
| Form field `choose from query` | Picker in the semantic sandbox; plain input in the legacy `eventmodel` sandbox | Picker | `STAGE-SCENE-REFERENCE-002` for an unusable choice; `STAGE-SCENE-FORM-004` in the legacy sandbox |
| Unaudited ESM pair or unknown version | The whole model is refused | The whole model is refused | `STAGE-ESM-016` |
| Any other unaudited member, including security-relevant ones | The whole model is refused | The whole model is refused | `STAGE-ESM-016` |

The fixed-calendar subset requires no declared context members. A literal command calendar overrides the fixed application time zone; otherwise the calendar defaults to UTC. Zone identifiers must be valid IANA names: an invalid name never falls back to UTC. `today` projects the captured instant into the calendar and offsets that date by whole days. `now` offsets are signed whole minutes, hours or elapsed 24-hour days; `date of now + 1 day` applies the elapsed offset before projecting the date. `date of` also projects required scalar DateTime command properties, including concepts, into the calendar. Conditions admit required scalar Date/DateTime properties and matching concepts; property validation rules also admit optional scalar properties and use only `==`, `!=`, `<`, `<=`, `>` and `>=`. Configurable/context calendars, collection properties and non-command clock owners remain refused. A command specification must supply its occurrence with an offset-bearing `given clock`, even for an explicit command calendar without clock operands; an expected contract error can test a missing occurrence.

### Application triggers

Nothing in Stage can raise an application trigger yet, so Stage does not execute triggers or the reactions that
they start (`STAGE-ESM-024`). Each is listed as refused with that code; the rest of the model runs. Execution is
tracked in [Cratis/Stage#957](https://github.com/Cratis/Stage/issues/957).

### The command clock

Stage runs the fixed-calendar command subset above (ESM 37). Unsupported clock owners or configurable/context
calendars remain refused individually with `STAGE-ESM-016`; other commands run. Specifications cannot run with unsupported clock members in their
scope: a clock member in a slice refuses every specification in that slice. The renderer renders the same
fixed-calendar command subset and refuses a model with any other clock member.

Configurable application time zones and context members are application-wide, so every specification is refused while they
are present. A declared read model property order refuses the specifications in that read model's slice.

### Unaudited members

Only the clock members above are refused per command or specification scope. A member Stage has not audited anywhere
else, and any member of an unaudited or unknown version, still refuses the whole model with `STAGE-ESM-016`.
This includes members that affect security, such as authorization. Stage fails closed rather than run a model
whose meaning it cannot check.

### Form pickers

In the semantic sandbox and rendered apps, `choose from query <Query> show <member>` overrides reference
inference, even for a command identifier. The picker displays the `show` member and submits the row's key.
If the query cannot supply choices, for example because it requires an argument, Stage keeps the plain input
and reports the warning `STAGE-SCENE-REFERENCE-002`. The legacy `eventmodel` sandbox keeps the plain input
and reports `STAGE-SCENE-FORM-004`.

## Set-once mappings and ordered children (ESM 43)

A `set once` projection mapping renders as Chronicle's `SetOnce`: the property keeps the first value it receives and later events leave it alone. A children collection renders its ordering: `insert last` is Chronicle's default, `insert first` renders `Prepend()`, and `sort by` renders `OrderBy` or `OrderByDescending` on the child property. The specification runner runs both and agrees with Screenplay's reference runner. A set-once mapping from the event source identity, or into a collection, is refused as an unsupported mapping.

A projection that sets a property once from who caused the event (`set once openedBy = $causedBy.name`) is still refused, because Screenplay does not yet admit event context other than the event source identity and the occurred time in these scopes (Cratis/Stage#1083).
