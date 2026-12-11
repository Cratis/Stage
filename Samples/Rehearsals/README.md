# Rehearsals

A payments application that tries a partner integration against the partner's test system inside the production
deployment. `application.play` declares one rehearsal, `Staging`, which grants the `Preview` audience, suspends
`Payments/Settlement`, and gives the `PartnerApi` system another address and another key.

This sample needs Screenplay with ESM v74 ([Cratis/Screenplay#1459](https://github.com/Cratis/Screenplay/issues/1459)).
Until Stage compiles with that release, Stage's own compiler refuses the `rehearsal` declaration.

```bash
screenplay --warnaserror Samples/Rehearsals
cratis render Samples/Rehearsals --target cratis --name Partners --destination ./Partners -y
```

The rendered application gets:

| File | What it holds |
| --- | --- |
| `GeneratedRehearsals/Registration.cs` | `WithRehearsal("Staging", ...)` with the description, `Grants("Preview")` and `Suspends("Payments/Settlement")` |
| `Program.cs` | The registration on the Arc builder |
| `appsettings.json` | `rehearsals:Staging:systems:PartnerApi:baseUrl`, the rehearsal value over `systems:PartnerApi:baseUrl` |
| `README.md` | The secret to supply: `PartnerSandboxKey` as `rehearsals:Staging:systems:PartnerApi:apiKey` |

Merging a rehearsal's events into production is off. Copy `Customizations/Rehearsals.cs` into the rendered application to
allow it for `Staging`; change its namespace if you rendered with another `--name`.

See [Rehearsals rendering](../../Documentation/reference/rehearsals-rendering.md).
