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
| 35 | Audited |
| 36, 37, 38 | Audited |
| 39 | Refused |
| 40, 41 | Audited |
| 43 to 49 | Audited |
| 51 | Accepted for specifications only; live execution and rendering are refused |
| 53 to 85 | Audited |
| 87 to 89 | Audited; a model that also uses `Time` (v86) is refused |
| 32.x minor versions (for example 32.1) | Admitted with a warning that Stage has not audited the pair |
| Other unaudited pairs, including 33.x, 34.x, 42, 50, 52, 86 and 90 or later | Refused |
| Language and semantic versions that differ | Refused |

Stage refuses new ESM versions until it audits them; see [the declared range](stage-rendering.md#a-newer-esm-inside-the-declared-range).

The Cratis renderer supports ESM v35 C# handlers with result contract v2 (`may produce`). The semantic runtime still refuses them per command with `STAGE-IMPL-002`.

The Cratis renderer degrades a clean pending described handler to a throwing body with `STAGE-DEGRADE-002`. This applies in Refuse and Stub modes. Strict acceptance rejects the plan. Reaction-invoked described handlers stay refused.

The semantic runtime and specification executor run C# handler bodies with result contract v1, inline or from a file, when every `produces` is unconditional. They refuse described handlers, non-C# handlers, `may produce` and conditional productions. A body can run more than once per request, so it must be pure.

ESM 37 is the command clock, 38 adds graphs, 40 adds graph queries, 43 adds set-once projection mappings and ordered children, 44 to 47 add policies that decide from recorded state and row narrowing, 48 and 49 add agents and the caller's identifier, 53 adds provided values, audiences and availability gates, and 54 adds graph queries that collect nested rows. Stage checks each populated member of 37, 38, 40, 41, 43 to 49 and 53 to 67 against its audit ledger. Matching query filters (ESM 61) remain gated with `STAGE-ESM-016` even though their version pair is audited. Query tones (ESM 63) render in the generated backend: a snapshot or live collection query returns each row with `{Field}` (the words) and `{Field}Tone` (success, warning or danger), both null when no case matches, from the first matching case. A fixed `time zone` becomes Arc's operation zone for the clock cases and overrides a tenant's calendar; without one Arc's application zone applies. Stage refuses (`STAGE-ESM-016`) a tone it cannot render: a configurable zone, a Date compared with anything but `today`, or member names that collide with the read model. The Stage table binds the tone: a table over such a query shows the words with a status icon and tints the row from the tone field. Generated live query tone specifications with a literal calendar can pin the clock; a scenario time zone does not override the literal calendar.

With ESM v72, a query can declare `calendar "Europe/Oslo"` or
`calendar from $context.timeZone` (or another declared time-zone context member). A literal calendar overrides
both application and scenario zones. A context calendar requires the named trusted request value: Stage rejects a
missing or invalid value instead of falling back. Without a query calendar, the application calendar rules are unchanged.
The Stage runtime and specification executor apply the query clock to tones (v63) and fixed row filters (v71).
Generated queries apply it to clock-based tones and to snapshot and observable collection filters using
`today` or `now`. Observable filters on Chronicle-backed read models re-evaluate on row changes and at the
next clock boundary even if Chronicle emits nothing. Declaring a context zone does not change the
application calendar for a fixed filter without its own query calendar. Generated specifications for projected
observable collections with a fixed filter can pin the clock and supply a context zone, using either seeded
rows or projected event history. Projected observable collections with a literal-calendar clock tone also
support seeded specifications that assert the derived words and tone. The renderer still refuses `now`
comparisons in tones and seeded specifications for context-calendar tone-only live queries. These cases
run in the semantic executor.

With [ESM v79](schemas/esm-v79.schema.json), performed and graph queries carry stable operation IDs.
An agent allowlist can reference either query by ID. A graph query and an ordinary query in the same
slice cannot share a name (`PLAY1232`). `PLAY0982` remains retired. Stage reads the declarations without
changing which queries it runs or renders. Models below v79 need no migration.

With [ESM v80](schemas/esm-v80.schema.json), an application declares groups (a name and a description) and a
policy can require a group. A group condition holds when the caller's `groups` claim contains the exact group
name, so Stage renders it as a match of the `groups` claim, the same way it renders a claim with a literal
value. A group reference to an undeclared local name is an error (`PLAY1233` to `PLAY1236`); a `prefix:name` group
owned by another system is never reported. Models below v80 need no migration.

With [ESM v81](schemas/esm-v81.schema.json), an application can declare an `identity` block of caller details, each
with one source: a token claim, a keyed read-model query, or code. A command can read a detail in a produced-event
mapping (`$identity.<detail>`). The sandbox and renderer resolve non-role claim sources from the current caller.
Generated specifications run these commands directly with the `given caller` claims. Rendered reaction invocations
that reach them remain refused (`STAGE-ESM-016`).
See [Claim-sourced event properties](stage-rendering.md#claim-sourced-event-properties) for claim handling.
A model that only declares the block is admitted; the block is carried but not rendered. Models below v81 need no migration.

With [ESM v82](schemas/esm-v82.schema.json), a root projection `from` handler can be update-only (`updateOnly: true`): it
changes an existing matching row and never creates one or backfills later. Stage renders it as Chronicle's `UpdateOnly()`
or `updateOnly: true` on a model-bound `FromEvent` attribute. Stage still refuses update-only child or nested handlers,
handlers with a parent key, and events shared with a join or join removal (`STAGE-ESM-093`). Chronicle also disallows
update-only `FromDerivatives`, `FromEventProperty`, and graph handlers; Screenplay 7.57.0 cannot express those shapes.

Stage's executor honors update-only handlers. Stage refuses to generate a read-model or query specification if its
events reach an update-only handler of the projection under test (`STAGE-ESM-011`), because Chronicle's `ReadModelScenario`
[does not honor update-only handlers](https://github.com/Cratis/Chronicle/issues/7004). Render Around mode still generates
the application and the other supported specifications. Models below v82 need no migration.

With [ESM v83](schemas/esm-v83.schema.json), a read-model query can take its argument or a composite key part from
`$identity.id` or `$identity.userName` rather than from request input. Stage renders a caller-sourced argument without
exposing it as an endpoint parameter and denies the query when the authenticated caller or the value is missing.
Lookups by composite key parts remain refused (`STAGE-ESM-047`). Specification fixtures can supply the caller and
expect denial, including for graph queries whose policies read recorded state. Graph query rendering remains refused (`STAGE-ESM-068`). Models below
v83 need no migration.

With [ESM v84](schemas/esm-v84.schema.json), `opens: "screen-dialog"` opens a target screen over the active screen.
At open, each `parameters[].from` binding supplies the query key identified by `parameters[].argument`. Dialogs can
nest: `close dialog` dismisses only the innermost dialog and returns no result. The pinned Scene renderer cannot
preserve this contract, so Stage refuses all screen-dialog openers in the rendered scope (`STAGE-ESM-094`), including
those without parameters. Page navigation and dialog templates keep their existing behavior. Models below v84 need no migration.

[ESM v85](schemas/esm-v85.schema.json) adds the optional `givenIdentity` specification fixture. Stage supplies it as the
Chronicle audit identity for the action under test, independently of `given caller` and the scenario clock. Context mappings
that Stage does not support are still refused (for example `STAGE-ESM-013` for reaction mappings from `$context.causedBy.name`).
Specifications without the fixture render as before, and models below v85 need no migration.

[ESM v86](schemas/esm-v86.schema.json) adds the `Time` primitive for time-of-day values.
Stage refuses the whole model with `STAGE-ESM-016`, including on legacy paths: MongoDB storage in
[Arc](https://github.com/Cratis/Arc/issues/4365) and [Chronicle](https://github.com/Cratis/Chronicle/issues/7102)
keeps only milliseconds, not all seven fractional digits. Declaring or importing a type named `Time` does not use
this primitive. [Stage #1533](https://github.com/Cratis/Stage/issues/1533) tracks rendering support.

[ESM v87](schemas/esm-v87.schema.json) lets a policy condition compare a recorded property with `$identity.userName`.
A caller without a usable user name cannot satisfy that policy. Use `$identity.id` for a stable account identifier:
a user name can change or be reused. The deprecated `eventmodel` engine cannot evaluate these policies.

With [ESM v88](schemas/esm-v88.schema.json), a command's `produces when` can test whether an optional input was supplied:

```screenplay
command AddNote
  id String identifier
  note String optional
  produces when note != null
    NoteRecorded
      for id
      note = note
event NoteRecorded
  note String
```

- A left-out input and an explicit `null` both count as not supplied. `""`, `0`, `false` and an empty list are supplied values.
- Within a production whose condition proves the input supplied, the input can fill a required event property. `and` keeps that
  proof; `or` does not, even when both sides test the same input.
- The input must be a direct, optional property of the command. In every other position, such as `require`, Screenplay refuses
  the comparison.
- The Cratis renderer still refuses an optional event property filled from an optional input. Make the event property
  required and test the input, as above.
- When rendering from syntax instead of the compiled model, Stage refuses a production that fills a required event property
  from a tested number, Boolean, date, identifier or enum input (`STAGE-CRATIS-PRESENCE-001`). See
  [Legacy presence tests](renderer-compatibility.md#legacy-presence-tests).

[ESM v89](schemas/esm-v89.schema.json) lets a keyed stream declare a fixed `prefix` for its stored ids. The sandbox,
Host and generated Cratis commands and specifications preserve it. The declarative planner refuses prefixed streams
(`STAGE-DECL-014`) because render model v1 cannot carry the prefix. See [stream id prefixes](event-source-routing.md#stream-id-prefixes).

Updating Stage does not repair a compiled model or generated code that already exists. If a command or query has several
`authorize` lines that map the same policy input, compile the model from source again and regenerate the application.

A specification may leave out an optional command input. That counts as not supplied, in the sandbox and in generated
specifications. A specification that leaves out a required input is refused. Models below v88 need no migration.

## What the sandbox runs and what it refuses

The sandbox refuses the whole model when its ESM pair is refused or the sandbox cannot tell what the model means.
Other refusals apply to the single command, trigger, reaction or specification, and the rest of the model runs.

| Feature | Sandbox | Renderer | Diagnostic |
| --- | --- | --- | --- |
| `Time` primitive (ESM v86) | The model is refused | The model is refused, including on the legacy syntax path | `STAGE-ESM-016` |
| `$identity.userName` in a policy condition (ESM v87) | Runs for commands, queries and snapshot narrowing | Renders for commands, keyed queries and snapshot narrowing | Legacy `eventmodel` is refused |
| Observable query with `narrow` (ESM v47) | The query is refused; the rest of the model runs | The model is refused. A snapshot query with a supported `narrow` policy renders | `STAGE-ESM-016` |
| Specification asserting results of a query narrowed by a policy using `$identity.userName` | Applies snapshot row narrowing when the query shape can be asserted; an unfiltered list cannot | Refuses the specification because generated specifications do not apply row narrowing | `STAGE-ESM-011` |
| `given caller` with an explicit unusable `userName`, when an evaluated policy uses `$identity.userName` | Specification is refused, unlike in Screenplay | No specification is generated | `userName` needs an authenticated caller and a non-blank value |
| Presence tests in `produces when` (ESM v88) | Runs | Renders; an optional event property filled from an optional input stays refused | `STAGE-ESM-006`; `STAGE-CRATIS-PRESENCE-001` on the legacy syntax path |
| Stream id `prefix` (ESM v89) | Runs | Renders with the Cratis renderer; declarative rendering is refused | `STAGE-DECL-014` (declarative) |
| `scenario` in a feature (authoring preview) | The model is refused | The model is refused | `PLAY0268` from the compiler; `STAGE-ESM-016` on the legacy syntax path |
| Application triggers and the reactions they start | Refused individually, not executed; the rest of the model runs | Refused | `STAGE-ESM-024` |
| `now`, `today` and `date of` in scalar command conditions and property validation rules | Runs using the supplied operation instant, with UTC, an application time zone or a literal command calendar | Renders using the captured command receipt instant and the command calendar | — |
| Clock expressions in command `produces` mappings (ESM 62) | Run from the command receipt; a reaction uses the triggering event’s `Occurred` | Render from the command receipt into required event properties | `STAGE-ESM-039` (reaction invocation); optional event properties remain refused |
| Configurable application time zone | Uses the declared default; no deployment override | Refused | `STAGE-ESM-016` (renderer) |
| Context calendars | The sandbox reads the member's zone from host configuration; specifications use `given time zone`. Missing or invalid zones reject the affected command | Reads the member's zone from `Calendar:Context:<member>` or a host-supplied `ICommandCalendarZones`; missing or invalid zones reject the affected command | Typed code-body calendar context is not generated |
| Specification with a canonical offset-bearing `given clock` for an admitted command | Runs using that instant, not an options clock | Renders using that instant | — |
| View specification with `given clock` and given events | Sets the occurrence time of every given event to the authored instant | Sets the same occurrence time in generated read-model specifications. For a query, the specification must assert a single snapshot query with no authorization policy, calendar, or query-time clock dependency, and use the read-model projection | Live and Arc query scenarios do not seed events through the read-model fold |
| Specification with `given time zone` | Supplies a context calendar's zone or pins the application-tier zone; a literal command calendar still wins | Supplies the selected member's zone in a direct command specification for a context-calendar command | `STAGE-ESM-016` (other generated uses) |
| Specification that advances the clock | Specifications in that slice are refused | Refused | `STAGE-ESM-016` |
| Declared calendar context members | Commands can read a declared time-zone member | Commands can read a declared time-zone member | — |
| Declared read model property order | Commands and queries without unsupported constructs run, with properties ordered canonically; specifications in the affected scope are refused | The model is refused | `STAGE-ESM-016` |
| Graph queries (ESM 40) | Run against Neo4j | Refused | `STAGE-ESM-068` |
| Graph queries that collect nested rows (ESM 54) | Read as Chronicle graph views through Arc's graph session | Refused | `STAGE-ESM-068` |
| Screen `available` (ESM 53) | Publishes screen part keys; backend availability registration is required | Publishes exact-name marker parts and a client navigation/route guard; server enforcement stays on commands and queries | — |
| Free screens and their adoptions (ESM 56) | Rendered as Scene screens bound to the query the adopting slice provides; an unprovided need is refused | Rendered by the slice that adopts the screen; refused with the same reason when a need is unprovided | `STAGE-SCENE-*` finding, Screenplay `PLAY1155` |
| Reaction ability invocations (ESM 51) | Specifications use given answers and check `then invokes`; live execution is refused until durable invocation and answer recovery are available | Refused | `STAGE-ESM-016` (live runtime and renderer) |
| Specification event tag expectations (ESM 55) | Direct specs compare tags in order, keeping duplicates. `no tags` requires an empty list; omission leaves tags unchecked. Unordered event matching includes the tag assertion. | Refused: pinned Arc capture omits string tags, and Chronicle de-duplicates them before persistence. | `STAGE-ESM-095` (generated specs; part of [#944](https://github.com/Cratis/Stage/issues/944)) |
| Form field `choose from query` | Picker in the semantic sandbox; plain input in the legacy `eventmodel` sandbox | Picker | `STAGE-SCENE-REFERENCE-002` for an unusable choice; `STAGE-SCENE-FORM-004` in the legacy sandbox |
| Authored protected-read refusal messages (ESM 64) | A missing instance refuses the command with the authored message; without one, the default is `<View> does not exist.` | Rendered as a validation error; `$strings` keys resolve through the app's strings catalog | `STAGE-ESM-018` if the key is absent from the default locale |
| Screen title bindings (ESM 65) | The heading and current breadcrumb show the loaded item’s value; the authored title is used until a value is available and in navigation menus. A title beside a template is drawn on one heading above or inside it, and takes precedence over a heading in a slot; a screen placed in a slot shows its own loaded title there and leaves the page's heading, breadcrumb and rows as they are | Same as the hosted app; no extra query, except that a titled screen placed in a non-routed slot reads its title's query | No backend behavior |
| Fixed screen data filters (ESM 66) | Cratis Stage attaches fixed arguments to screen data sources | Applied alongside `by`; fixed values take precedence over runtime arguments | `STAGE-ESM-016` if a fixed filter cannot be applied |
| Query collection membership filters (ESM 67) | Exact scalar or child-member match; an omitted, null or empty optional Arc query argument leaves rows unfiltered | Refused: Chronicle exposes no server-side membership predicate; filtering after `GetInstances` would fetch all rows | `STAGE-ESM-016` (renderer) |
| Caller-sourced read-model query arguments (ESM 83) | Screenplay takes the key from the authenticated caller, not request input | Rendered as an authenticated caller key; no client parameter | — |
| Unaudited ESM pair or unknown version | The whole model is refused | The whole model is refused | `STAGE-ESM-016` |
| Any other unaudited member, including security-relevant ones | The whole model is refused | The whole model is refused | `STAGE-ESM-016` |

For a context calendar, the sandbox uses the zone for that member from [host configuration](../docker/index.md); a specification uses its `given time zone`. A generated application reads the member from [its own host configuration](../docker/index.md) or a custom scoped provider. None of these paths falls back to the application zone for a context calendar. For other command calendars, Stage uses a literal command calendar first, then the specification's `given time zone` when present, then the declared application time zone. If none is set, it uses UTC. Zone identifiers must be valid IANA names: an invalid name never falls back to UTC. `today` projects the captured instant into the calendar and offsets that date by whole days. `now` offsets are signed whole minutes, hours or elapsed 24-hour days; `date of now + 1 day` applies the elapsed offset before projecting the date. `date of` also projects required scalar DateTime command properties, including concepts, into the calendar. Conditions admit required scalar Date/DateTime properties and matching concepts; property validation rules also admit optional scalar properties and use only `==`, `!=`, `<`, `<=`, `>` and `>=`. Collection properties and non-command clock owners remain refused. Screenplay 7.4.0 rejects concept clock rules and reaction `where` clock conditions before the model reaches Stage. A command specification must supply its occurrence with an offset-bearing `given clock`, even for an explicit command calendar without clock operands; an expected contract error can test a missing occurrence.

### Application triggers

Nothing in Stage can raise an application trigger yet, so Stage does not execute triggers or the reactions that
they start (`STAGE-ESM-024`). Each is listed as refused with that code; the rest of the model runs. Execution is
tracked in [Cratis/Stage#957](https://github.com/Cratis/Stage/issues/957).

### The command clock

Stage runs the command clock subset above (ESM 37). Unsupported clock owners remain refused individually
with `STAGE-ESM-016`; other commands run. An unsupported clock member in a slice refuses every specification
in that slice. The renderer supports fixed application time zones and literal or context command calendars;
`given time zone` renders only in direct command specifications for context-calendar commands. In ESM 62 and later,
`produces` mappings can assign `now`, `today` or `date of now` with the same offsets and receipt instant
used by the command clock. The Cratis renderer still refuses optional event properties, including
clock-mapped `Date?` and `DateTime?` targets (Chronicle analyzer `CHR0012`); use a required target.
A property mapped from an identity detail is the exception: it may be optional.
Rendered reactions cannot invoke these commands because Arc starts a new receipt rather than using
the triggering event’s occurrence.

A declared read model property order refuses the specifications in that read model's slice.

### Unaudited members

Unsupported command clock members and unsupported identity sources in command event mappings are refused on their owner. A member Stage has not audited anywhere
else, and any member of an unaudited or unknown version, still refuses the whole model with `STAGE-ESM-016`.
This includes members that affect security, such as authorization. Stage fails closed rather than run a model
whose meaning it cannot check.

### Form pickers

In the semantic sandbox and rendered apps, `choose from query <Query> show <member>` overrides reference
inference, even for a command identifier. The picker displays the `show` member and submits the row's key.
If the query cannot supply choices, for example because it requires an argument, Stage keeps the plain input
and reports the warning `STAGE-SCENE-REFERENCE-002`. The legacy `eventmodel` sandbox keeps the plain input
and reports `STAGE-SCENE-FORM-004`.

## Clearing projection properties in specifications

The semantic runner (`cratis run --verify`) runs `clear` on an optional top-level property in a root `from`
block, for both single and composite read-model keys. Assert `null` to check that the property has no value.
Clear mappings in children, joins and `every` blocks remain unsupported. See the
[specification runner](../docker/spec-runner.md) for projection admission and refusals.

## Set-once mappings and ordered children (ESM 43)

A `set once` projection mapping renders as Chronicle's `SetOnce`: the property keeps the first value it receives and later events leave it alone. A children collection renders its ordering: `insert last` is Chronicle's default, `insert first` renders `Prepend()`, and `sort by` renders `OrderBy` or `OrderByDescending` on the child property. The specification runner runs both and agrees with Screenplay's reference runner. A set-once mapping from the event source identity, or into a collection, is refused as an unsupported mapping.

A projection that sets a property once from who caused the event (`set once openedBy = $causedBy.name`) is still refused, because Screenplay does not yet admit event context other than the event source identity and the occurred time in these scopes (Cratis/Stage#1083).
