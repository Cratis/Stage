# Rehearsals

A payments application that tries a partner integration against the partner's test system inside the production
deployment. `application.play` declares one rehearsal, `Staging`. It grants the `Preview` audience, suspends
`Payments/Settlement`, and gives the `PartnerApi` system another address and another key.

`Staging` also says who may use it:

- `available for Rehearsers or Testers`: only callers who hold one of these audiences in production can select it.
- `authorize RehearsalUsers`: those callers must also satisfy the `RehearsalUsers` policy.
- `overrides narrow for Testers`, with its own `authorize RehearsalUsers`: while in `Staging`, testers who satisfy the
  policy may switch parts and audiences off for their own requests, never on.

Who may use a rehearsal needs Screenplay 7.24 or later (ESM v77) to compile the model, and Arc 25.60 or later in the
rendered application, which is the Arc release Stage pins.

```bash
screenplay --warnaserror Samples/Rehearsals
cratis render Samples/Rehearsals --target cratis --name Partners --destination ./Partners -y
```

The rendered application gets:

| File | What it holds |
| --- | --- |
| `GeneratedRehearsals/Registration.cs` | `WithRehearsal("Staging", ...)` with the description, the availability gate, `Authorize("RehearsalUsers")`, `AllowsOverrides(AvailabilityOverridePermission.Narrow, ...)`, `Grants("Preview")` and `Suspends("Payments/Settlement")` |
| `GeneratedPolicies/RehearsalUsersPolicy.cs` | The `RehearsalUsers` policy as an Arc authorization policy, which the rehearsal and its overrides authorize with |
| `Program.cs` | The registration on the Arc builder |
| `appsettings.json` | `rehearsals:Staging:systems:PartnerApi:baseUrl`, the rehearsal value over `systems:PartnerApi:baseUrl` |
| `README.md` | The secret to supply: `PartnerSandboxKey` as `rehearsals:Staging:systems:PartnerApi:apiKey` |

Merging a rehearsal's events into production is off. Copy `Customizations/Rehearsals.cs` into the rendered application to
allow it for `Staging`; change its namespace if you rendered with another `--name`.

See [Rehearsals rendering](../../Documentation/reference/rehearsals-rendering.md).
