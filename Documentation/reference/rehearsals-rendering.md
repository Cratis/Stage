---
title: Rehearsals rendering
description: "How Stage renders the rehearsals of a model: the Arc registration with who may select each and its preset, the rehearsal values of system settings, and the Chronicle merge setting."
---

A rehearsal is a stage inside the production deployment: an authorized caller selects it per request, and without one a request runs in production. It has its own configuration, its own availability preset on top of production, and its own data. Stage renders the first two into the generated application and registers the rehearsal with Arc, which resolves it per request and links it to Chronicle.

```text
audience Preview
audience Rehearsers
audience Testers

policy RehearsalUsers
  require role "Tester" or role "Developer"

system PartnerApi
  setting baseUrl = "https://api.partner.example"
  setting baseUrl in Staging = "https://sandbox.partner.example"
  setting apiKey from secret PartnerKey
  setting apiKey in Staging from secret PartnerSandboxKey

rehearsal Staging
  description "Against the partner's test system"
  available for Rehearsers or Testers
  authorize RehearsalUsers
  overrides narrow for Testers
    authorize RehearsalUsers
  grants Preview
  suspends Payments/Settlement
```

[`Samples/Rehearsals`](https://github.com/Cratis/Stage/tree/main/Samples/Rehearsals) is this model as a complete application.

Stage reads rehearsals from Screenplay 7.20 or later (ESM v74), and who may use them from Screenplay 7.24 or later (ESM v77). The generated application references Arc 25.60 or later, the first Arc release whose `WithRehearsal` takes availability gates, a policy and overrides. Stage pins both.

## What Stage generates

A model that declares a rehearsal gets the files below. A model that declares none gets none of them, and its scaffold and render profile keep the bytes they had.

| File | Generated |
| --- | --- |
| `GeneratedRehearsals/Registration.cs` | One `WithRehearsal(name, ...)` per rehearsal on Arc's builder, with its `Description`, availability gates, `Authorize`, `AllowsOverrides`, `Grants` and `Suspends`. |
| `GeneratedPolicies/<Policy>Policy.cs` | The policy a rehearsal or its overrides authorize with, as an Arc authorization policy, when no command or query already renders it. |
| `Program.cs` | `configureArcBuilder` passes the Arc builder through `GeneratedRehearsals.Registration.Register`. |
| `appsettings.json` | The literal rehearsal values of system settings, under `rehearsals:<Rehearsal>:systems:<System>:<setting>`. |
| `README.md` | A Rehearsals section with who may select each rehearsal and override availability in it, each preset, the secrets to supply, and how to allow merging. |

The registration for the model above:

```csharp
global::Cratis.Arc.Rehearsals.ArcBuilderRehearsalExtensions.WithRehearsal(arc, "Staging", rehearsal =>
{
    rehearsal.Description("Against the partner's test system");
    rehearsal.Available(Gate(global::Cratis.Arc.Availability.AvailabilityExpression.AnyOf(
        global::Cratis.Arc.Availability.AvailabilityExpression.For("Rehearsers"),
        global::Cratis.Arc.Availability.AvailabilityExpression.For("Testers"))));
    rehearsal.Authorize("RehearsalUsers");
    rehearsal.AllowsOverrides(global::Cratis.Arc.Switching.AvailabilityOverridePermission.Narrow, overrides =>
    {
        overrides.Available(Gate(global::Cratis.Arc.Availability.AvailabilityExpression.For("Testers")));
        overrides.Authorize("RehearsalUsers");
    });
    rehearsal.Grants("Preview");
    rehearsal.Suspends("Payments/Settlement");
    Configure("Staging", rehearsal);
});
```

Rehearsals are registered in ordinal order of their names, and the audiences and parts of a preset in ordinal order, so two models that declare the same rehearsals in another order render the same. The policy name is the one the generated `[Authorize(Policy = ...)]` of a command or query uses for the same policy, so a render with a domain placement prefixes it the same way.

## Who may use a rehearsal

Arc lets a caller select a rehearsal in two steps, as it does for a command or a query: availability first, then authorization. Outside Development:

- A rehearsal that declares neither `available` nor `authorize` cannot be selected. The README lists it as Development only.
- A rehearsal that declares only one of them is decided by that one. An `available` gate alone still needs an authenticated caller.
- A caller passes the availability gates with the audiences it holds in production: tenant, user and system grants. The rehearsal's own preset and rehearsal-level grants never count, so a rehearsal cannot make itself available.
- Availability overrides are possible only inside a rehearsal that declares `overrides`, for callers who pass its gates and satisfy its policy. Production always runs as declared.

| Model | Rendered |
| --- | --- |
| `available for <Audience>`, `available when ...`, `available with <Availability>` | `rehearsal.Available(Gate(...))`, one call per gate line, every one of which must hold. Each gate is the availability engine expression Stage renders for a module, feature or slice gate (see [Availability rendering](availability-rendering.md)). |
| `authorize <Policy>` | `rehearsal.Authorize("<Policy>")`: the Arc authorization policy a command or query that authorizes with the same policy uses. Stage renders the policy once, shared between them. |
| `overrides narrow for ...` or `overrides widen for ...` | `rehearsal.AllowsOverrides(AvailabilityOverridePermission.Narrow` or `.Widen, overrides => ...)` with the overrides' own gates and policy. |

`Gate` wraps the engine expression in a small `ModelGate` term the registration declares, because the model names audiences and availability blocks rather than declaring them as types. The availability engine evaluates it like any other gate. A rehearsal with an availability gate makes the application register the availability engine even when nothing else in the model is gated.

## The preset

A preset applies on top of production, after the gates and the grants the operator recorded and before any per-request overrides. `grants` adds an audience the model declares. `suspends` suspends a part by its `/`-separated module, feature and slice path, the path Arc's availability model lists as a `part:` entry. Nothing a caller overrides lifts a suspension. See [Availability rendering](availability-rendering.md) for the gates the preset applies to.

## Settings in a rehearsal

A setting with its own value in a rehearsal is read from `rehearsals:<Rehearsal>:systems:<System>:<setting>`, which overlays the production key `systems:<System>:<setting>`. A rehearsal without its own value for a setting always falls back to the production value.

| Model | Rendered |
| --- | --- |
| `setting <name> in <Rehearsal> = <literal>` | The literal in `appsettings.json` under `rehearsals:<Rehearsal>:systems:<System>:<name>`. |
| `setting <name> in <Rehearsal> from secret <Secret>` | Nothing is written. The README names the secret and the configuration its value must become. |
| A `rehearsals.<Rehearsal>.systems.<System>.<setting>` key in `.runtime/environment.json` | `target` is `application` and `configuration` is the same path in colon form. |

Stage does not render the production values of system settings yet. They come from configuration under `systems:<System>:<setting>`.

## Merging into production

Chronicle can merge a rehearsal's events into production, which deletes the rehearsal. Merging is off for every rehearsal, and the model cannot turn it on. The application allows it for a rehearsal by implementing the `Configure` hook of the generated registration in `Customizations/`:

```csharp
using Cratis.Arc.Rehearsals;

namespace Partners.GeneratedRehearsals;

public static partial class Registration
{
    static partial void Configure(string name, RehearsalBuilder rehearsal)
    {
        if (name == "Staging")
        {
            rehearsal.Chronicle(chronicle => chronicle.AllowMerge());
        }
    }
}
```

The namespace is the root namespace of the rendered application followed by `GeneratedRehearsals`.

## Restricting a rehearsal in the Configure hook

Outside Development, Arc refuses to select a rehearsal that has neither an availability gate nor an authorization policy. A rehearsal declared without `available` or `authorize` therefore works only in Development. Declare `available` or `authorize` in the model (see [Who may use a rehearsal](#who-may-use-a-rehearsal)). When that is not possible yet, the same `Configure` hook can restrict the rehearsal:

```csharp
static partial void Configure(string name, RehearsalBuilder rehearsal)
{
    if (name == "Staging")
    {
        rehearsal.Authorize("RehearsalUsers");
    }
}
```

`Configure` runs after the generated calls, so:

- `Authorize` replaces the policy the model declared, because a rehearsal has one policy. The application must register the policy with ASP.NET Core authorization.
- `Available` adds a gate. Every gate must hold, including the ones the model declared.

## What Stage refuses

The rehearsals travel in their own hashed render profile input, `cratis-realization:rehearsals`. A model without rehearsals adds no input, so its render input hash is the one it always had. Source-backed planning adds the input itself; a programmatic caller uses `CratisRendering.WithRealization(profile, compilation)`, or `CratisRendering.WithRehearsals(profile, rehearsals)` with a `RealizedRehearsals`. Stage refuses to render a profile, with `STAGE-CRATIS-001` and no artifacts, when that input:

- is malformed, duplicated, of another version or not in its canonical encoding
- names a rehearsal that does not match `^[A-Za-z][A-Za-z0-9-]{0,31}$`, is `Production` or `Main` in any casing, or repeats another name in any casing
- grants an audience the model does not declare, or suspends a path that names no module, feature or slice of the model
- gives a setting a value in a rehearsal that is not declared, or gives it both a literal and a secret

Who may use a rehearsal comes from the model itself. Stage refuses the model, with these diagnostics:

| Code | Refused |
| --- | --- |
| `STAGE-ESM-077` | A rehearsal gate or overrides gate with a condition the availability engine cannot evaluate, as for any other gate. |
| `STAGE-ESM-092` | A rehearsal or its overrides authorizes with a policy that cannot decide over the caller alone: it reads recorded state, is decided by an implementation, or compares a claim with a value of a command or query. A rehearsal has no command or query to supply that value. Name a policy over roles, claims with literal values or authentication instead. |
