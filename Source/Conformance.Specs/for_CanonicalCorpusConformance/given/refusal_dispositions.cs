// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
namespace Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance.given;

public static class refusal_dispositions
{
    public static readonly refusal_fingerprint InvalidGeneration = new("STAGE-ESM-019", null, "sem1:25bdf5d2a8f97601c41d6bc30d4da1d2fd4123e1ebf894d79f96b9103b85caf4");

    const string ImplementationBodyCode = "STAGE-IMPL-003";
    const int BodyExecutionIssue = 891;

    // Each entry allows only the exact vector/surface/fingerprint combinations listed here.
    static readonly (string[] Vectors, conformance_surface Surface, refusal_fingerprint[] Fingerprints)[] _allowedByDesign =
    [
        (["GenerationFixturesCorpus.V21"], conformance_surface.Renderer, [InvalidGeneration]),
        ([
            "EsmGoldenVectors.V8", "EsmGoldenVectors.V9", "EsmGoldenVectors.V10",
            "EsmGoldenVectors.V11", "EsmGoldenVectors.V12", "EsmGoldenVectors.V13",
            "EsmGoldenVectors.V14", "EsmGoldenVectors.V15", "EsmGoldenVectors.V16",
            "EsmGoldenVectors.V17", "EsmGoldenVectors.V18", "EsmGoldenVectors.V19",
            "EsmGoldenVectors.V20", "EsmGoldenVectors.V21", "EsmGoldenVectors.V22",
            "EsmGoldenVectors.V23", "EsmGoldenVectors.V24"
        ], conformance_surface.Renderer,
        [
            new("STAGE-ESM-030", null, "sem1:000000000000000000000000000000000000000000000000000000000000232c"),
            new("STAGE-ESM-030", null, "sem1:0000000000000000000000000000000000000000000000000000000000002333")
        ]),

        // Decision 0101 leaves projection identity unsupported in these two specification fixtures.
        (["SourcelessGivensCorpus.V2"], conformance_surface.Host,
        [
            new("STAGE-ESM-051", "specification", "sem1:1b08d1d0a5daf55b4f519cac1d4d0953dae08ecde03c4aee8b73035756482fa3"),
            new("STAGE-ESM-051", "specification", "sem1:3c7c890ec6ca1640d84591e6964b246ed36aba952e7d5b5ad49946bce3cc8d53")
        ]),
        (["SourcelessGivensCorpus.V2"], conformance_surface.Renderer,
        [
            new("STAGE-ESM-051", null, "sem1:1b08d1d0a5daf55b4f519cac1d4d0953dae08ecde03c4aee8b73035756482fa3"),
            new("STAGE-ESM-051", null, "sem1:3c7c890ec6ca1640d84591e6964b246ed36aba952e7d5b5ad49946bce3cc8d53")
        ]),

        // Both v68 fixtures declare events in a state-change slice without a command to render.
        (["EsmGoldenVectors.V68"], conformance_surface.Renderer, [new("STAGE-ESM-004", null, "sem1:764f553313baac364ffe0f9b11cde4f8afe19ac8a161cc5a9d729bd99748d2dd")]),
        (["ProjectionTemplatesCorpus.V68"], conformance_surface.Renderer, [new("STAGE-ESM-004", null, "sem1:24cd1234aea7987e1c715a7ec4c46217bcdabddd2f80fca08563b52ed13ecf0b")]),

        // The v74, v77 and v78 goldens declare their rehearsals and roles next to a state-change slice with events and no command to render; the rehearsals and roles themselves render.
        (["EsmGoldenVectors.V74", "EsmGoldenVectors.V77", "EsmGoldenVectors.V78"], conformance_surface.Renderer, [new("STAGE-ESM-004", null, "sem1:7dae35fd65f84df0ac482e014bd645e8710b93bc1eb2ac8afeef809a02e16bf1")]),

        // The v75 golden protects command reads by stream and from a reducer. Stage renders the strict protected-read shape only, so it
        // refuses these reads per owner rather than render a read that ignores its stream or reducer.
        (["EsmGoldenVectors.V75"], conformance_surface.Host,
        [
            new("STAGE-ESM-016", "slice", "sem1:7ef424b24199e2cec2c175909001b1a5d7997f1416a355637a87d6a843fd43c9"),
            new("STAGE-ESM-016", "slice", "sem1:9f6f10ca6ab9e26b28db078fbec67e353b010a22863e0fc336948175fd58df98")
        ]),
        (["EsmGoldenVectors.V75"], conformance_surface.Renderer,
        [
            new("STAGE-ESM-016", null, "sem1:42d81fa191fc59ebdb5e558a0c7a90ec49c2e9b4ba66cf0ae8bf6c48005d54c3"),
            new("STAGE-ESM-016", null, "sem1:7f8e5779abda4eae7b2326ebda3e3ed4a77f282adc5d828dea5add3200037125"),
            new("STAGE-ESM-016", null, "sem1:a55be00486eb54c6479044e7fc77e39aa352a828ed12d92c572f4854720069df")
        ]),

        // These goldens carry a command that reads caller identity details, which Stage does not resolve per request.
        (["EsmGoldenVectors.V81", "EsmGoldenVectors.V82", "EsmGoldenVectors.V83"], conformance_surface.Host, [new("STAGE-ESM-016", "slice", "sem1:06d12c4ffa5e8c0420191f6639e954808e0ee467ca6c073c9b1d8ba620e54cc8")]),
        (["EsmGoldenVectors.V81", "EsmGoldenVectors.V82", "EsmGoldenVectors.V83"], conformance_surface.Renderer, [new("STAGE-ESM-016", null, "sem1:db44e0966eb7889c99761c9a217a37fa185c7fb3751b7b35fdf8dae62e2fd803")]),

        // A generate rule has an implementation body the interpreter never runs: the Host refuses the command by design (Stage#510).
        (["GenerationFixturesCorpus.V21", "GenerationFixturesCorpus.V21R2"], conformance_surface.Host, [new("STAGE-ESM-028", "command", "sem1:cb7e91a776653c53ea020a87d6d589bb82d105ed85303402d8081ebf9d62a964")]),

        // ESM v29 add/subtract by a product whose factors are not both properties of the event: Chronicle's projection engine adds one event property.
        (["EsmGoldenVectors.V29"], conformance_surface.Renderer, [new("STAGE-ESM-050", null, "sem1:569083a6f62ce80edfc569cac4c7b0cfa3985680155539e45d7e1cfc180f5016")]),

        // Original and replacement ESM v36 vectors, and the v76 golden that gives the same lifecycles identities, retain trigger, join or schedule shapes Stage does not render.
        (["EsmGoldenVectors.V36", "EsmGoldenVectors.LifecycleV36R2", "EsmGoldenVectors.V76"], conformance_surface.Host,
        [
            new("STAGE-LIFECYCLE-001", "stateMachine", "InvoiceLifecycle"),
            new("STAGE-LIFECYCLE-001", "workflow", "Collect")
        ]),
        (["EsmGoldenVectors.V36", "EsmGoldenVectors.LifecycleV36R2", "EsmGoldenVectors.V76"], conformance_surface.Renderer,
        [
            new("STAGE-LIFECYCLE-001", null, "sem1:794a5bafee338368be5f0b67d053de2b81c2115a1463a2799bf22dba3b49ad3e"),
            new("STAGE-LIFECYCLE-005", null, "sem1:4246ca3950d9cce211aa48c9a35bc184f7ef159d8dc6128f308089fede488641"),
            new("STAGE-LIFECYCLE-005", null, "sem1:ee97df3ed08e2fc14644ae7176bdb233f06845f0dc6840ba87b8cd18f846c8cc"),
            new("STAGE-LIFECYCLE-007", null, "sem1:91bc058911cb56b682cc5aace9ada874135c6c5b1009e2c4071799888e00cc79"),
            new("STAGE-LIFECYCLE-007", null, "sem1:c4cfb1847cac799d437fa88ac07e50fde073349508ad45d8f8e4efea3b91fab8"),
            new("STAGE-LIFECYCLE-010", null, "sem1:4246ca3950d9cce211aa48c9a35bc184f7ef159d8dc6128f308089fede488641"),
            new("STAGE-LIFECYCLE-010", null, "sem1:6eedf03be37c31d125f3bca83eabbea66769799ad5f92d7762ed0cbdad9a7a18"),
            new("STAGE-LIFECYCLE-010", null, "sem1:8f61f2cb89029cdefbf5db865032bdd0117f6690d611ffe4365f222dbe1e48bf"),
            new("STAGE-LIFECYCLE-010", null, "sem1:c67a5cbe0e68c119102ba3d234999e0140bfa8374e8fb90fbd0cfce93f6b04a2"),
            new("STAGE-LIFECYCLE-010", null, "sem1:ee97df3ed08e2fc14644ae7176bdb233f06845f0dc6840ba87b8cd18f846c8cc")
        ])
    ];

    public static IReadOnlyList<string> Problems(string vector, conformance_surface surface, expected_conformance_cell expected, conformance_observation actual)
    {
        var problems = new List<string>();
        void Add(string problem) => problems.Add($"{vector} / {surface}: {problem}");
        if (!string.Equals(expected.Outcome, actual.Outcome, StringComparison.Ordinal))
        {
            Add($"changed-outcome(expected {expected.Outcome}, actual {actual.Outcome})");
        }

        foreach (var record in expected.Refusals.Where(_ => expected.Outcome != "refused"))
        {
            Add($"records-on-unrefused-cell({record.Fingerprint})");
        }

        // The corpus explicitly expects these refusals; they must not acquire tracking records.
        if (expected.Outcome == "expected-refusal" && actual.Outcome == "expected-refusal")
        {
            return problems;
        }

        foreach (var fingerprint in actual.Refusals.Where(item => string.IsNullOrWhiteSpace(item.Artifact) || item.Artifact == "none"))
        {
            Add($"refusal-without-artifact({fingerprint.Code})");
        }

        foreach (var record in expected.Refusals.Where(item => string.IsNullOrWhiteSpace(item.Fingerprint.Artifact) || item.Fingerprint.Artifact == "*"))
        {
            Add($"code-only-record({record.Fingerprint.Code})");
        }

        foreach (var group in expected.Refusals.GroupBy(record => record.Fingerprint).Where(group => group.Count() > 1))
        {
            Add($"duplicate-record({group.Key})");
        }

        var recorded = expected.Refusals.Select(record => record.Fingerprint).ToHashSet();
        foreach (var fingerprint in actual.Refusals.Except(recorded))
        {
            Add($"unrecorded-refusal({fingerprint})");
        }

        foreach (var fingerprint in recorded.Except(actual.Refusals))
        {
            Add($"stale-record({fingerprint})");
        }

        foreach (var record in expected.Refusals)
        {
            var fingerprint = record.Fingerprint;
            CheckCompileDisposition(record, Add);
            if (record.Issue is not > 0 && string.IsNullOrWhiteSpace(record.ByDesign))
            {
                Add($"missing-disposition({fingerprint})");
            }

            if (record.Issue is not null && record.ByDesign is not null)
            {
                Add($"conflicting-disposition({fingerprint})");
            }

            if (record.ByDesign is not null && (string.IsNullOrWhiteSpace(record.ByDesign) || !IsAllowedByDesign(vector, surface, fingerprint)))
            {
                Add($"unauthorized-by-design({fingerprint})");
            }

            if (record.Issue == 500 && fingerprint.Code != "STAGE-ESM-011")
            {
                Add($"issue-500-only-tracks-STAGE-ESM-011({fingerprint})");
            }

            // #513 is closed out as a tracking issue: bodies are tracked by #891 (execution) and #316 (rendering).
            if (record.Issue == 513)
            {
                Add($"issue-513-is-not-a-tracking-issue({fingerprint})");
            }

            // Implementation bodies are refused per artifact until Stage#891 executes them; no other issue tracks that code.
            if (fingerprint.Code == ImplementationBodyCode && record.Issue is { } issue && issue != BodyExecutionIssue)
            {
                Add($"issue-{issue}-tracks-STAGE-IMPL-003({fingerprint})");
            }
        }

        return problems;
    }

    static void CheckCompileDisposition(refusal_record record, Action<string> add)
    {
        if (record.Fingerprint.Kind == "compile" && (record.Issue is not > 0 || record.ByDesign is not null))
        {
            add($"compile-record-needs-issue({record.Fingerprint})");
        }
    }

    static bool IsAllowedByDesign(string vector, conformance_surface surface, refusal_fingerprint fingerprint) =>
        _allowedByDesign.Any(entry => entry.Surface == surface && entry.Vectors.Contains(vector, StringComparer.Ordinal) && entry.Fingerprints.Contains(fingerprint));
}
#endif
