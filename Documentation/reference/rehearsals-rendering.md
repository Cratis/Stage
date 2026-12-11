---
title: Rehearsals rendering
description: "How Stage renders the rehearsals of a model: the Arc registration with each preset, the rehearsal values of system settings, and the Chronicle merge setting."
---

A rehearsal is a stage inside the production deployment: an authorized caller selects it per request, and without one a request runs in production. It has its own configuration, its own availability preset on top of production, and its own data. Stage renders the first two into the generated application and registers the rehearsal with Arc, which resolves it per request and links it to Chronicle.

```text
audience Preview

system PartnerApi
  setting baseUrl = "https://api.partner.example"
  setting baseUrl in Staging = "https://sandbox.partner.example"
  setting apiKey from secret PartnerKey
  setting apiKey in Staging from secret PartnerSandboxKey

rehearsal Staging
  description "Against the partner's test system"
  grants Preview
  suspends Payments/Settlement
```

[`Samples/Rehearsals`](https://github.com/Cratis/Stage/tree/main/Samples/Rehearsals) is this model as a complete application.

Rendering rehearsals needs the Arc release that adds `WithRehearsal` (Cratis/Arc#4182) in the generated application, and the Screenplay release that adds ESM v74 (Cratis/Screenplay#1459) in Stage. Until Stage compiles with that Screenplay release, Stage's own compiler refuses a `rehearsal` declaration and `RealizedRehearsals.From` realizes no rehearsal; everything below is in place for when it does.

## What Stage generates

A model that declares a rehearsal gets the files below. A model that declares none gets none of them, and its scaffold and render profile keep the bytes they had.

| File | Generated |
| --- | --- |
| `GeneratedRehearsals/Registration.cs` | One `WithRehearsal(name, ...)` per rehearsal on Arc's builder, with its `Description`, `Grants` and `Suspends`. |
| `Program.cs` | `configureArcBuilder` passes the Arc builder through `GeneratedRehearsals.Registration.Register`. |
| `appsettings.json` | The literal rehearsal values of system settings, under `rehearsals:<Rehearsal>:systems:<System>:<setting>`. |
| `README.md` | A Rehearsals section with each preset, the secrets to supply, and how to allow merging. |

The registration for the model above:

```csharp
global::Cratis.Arc.Rehearsals.ArcBuilderRehearsalExtensions.WithRehearsal(arc, "Staging", rehearsal =>
{
    rehearsal.Description("Against the partner's test system");
    rehearsal.Grants("Preview");
    rehearsal.Suspends("Payments/Settlement");
    Configure("Staging", rehearsal);
});
```

Rehearsals are registered in ordinal order of their names, and the audiences and parts of a preset in ordinal order, so two models that declare the same rehearsals in another order render the same.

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

## What Stage refuses

The rehearsals travel in their own hashed render profile input, `cratis-realization:rehearsals`. A model without rehearsals adds no input, so its render input hash is the one it always had. Source-backed planning adds the input itself; a programmatic caller uses `CratisRendering.WithRealization(profile, compilation)`, or `CratisRendering.WithRehearsals(profile, rehearsals)` with a `RealizedRehearsals`. Stage refuses to render a profile, with `STAGE-CRATIS-001` and no artifacts, when that input:

- is malformed, duplicated, of another version or not in its canonical encoding
- names a rehearsal that does not match `^[A-Za-z][A-Za-z0-9-]{0,31}$`, is `Production` or `Main` in any casing, or repeats another name in any casing
- grants an audience the model does not declare, or suspends a path that names no module, feature or slice of the model
- gives a setting a value in a rehearsal that is not declared, or gives it both a literal and a secret
