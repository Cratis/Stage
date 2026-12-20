---
title: Agents allowlist suggestion
description: Opt in to a suggested starting agents block without changing the model or render plan.
---

Set `SuggestAgents` on the `CratisPlanOptions` you pass to `CratisRendering.PlanFrom` to get a starting point for an `agents` allowlist. The option defaults to `false`.

```csharp
var options = new CratisPlanOptions("Library", "Library", "Library") { SuggestAgents = true };
```

When the model has no `agents` block and has queries Stage can suggest, read the Information diagnostic `STAGE-AGENTS-001` in `CratisPlanResult.Diagnostics`. Stage never applies the block. The artifacts, underlying `ArtifactRenderPlan`, and its digest are unchanged. If the model already has an `agents` block, Stage leaves it alone and does not suggest another. A refused plan gets no suggestion. The suggestion covers every module of the application, not only the modules the plan selects.

The suggested block uses `tokens personal` and lists up to 20 queries, each with `scope read`. When there are more, the first line of the diagnostic says how many were left out, so everything from `agents` on can be pasted as is. It never lists commands and leaves out performed (code-backed) queries.

Review each entry before adding it to the model. Keep only the queries agents need and check their `authorize` clauses: any token holder can call an exposed query with no effective authorization. See Screenplay's [Agents](https://www.cratis.io/screenplay/agents/) reference for the allowlist syntax and authorization rules. An editor quick fix belongs in Screenplay tooling; Stage only reports the suggestion.
