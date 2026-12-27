// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static class CratisEsmSupport
{
    static readonly Lazy<string> _auditedVersions = new(DescribeAuditedVersions);

    internal static EsmSupport Descriptor { get; } = new(
        [.. EsmSchemaV30Support.LanguageVersions.Zip(EsmSchemaV30Support.SemanticVersions), (LanguageVersion.V31, SemanticVersion.V31), (LanguageVersion.V32, SemanticVersion.V32), (LanguageVersion.V33, SemanticVersion.V33), (LanguageVersion.V34, SemanticVersion.V34), (LanguageVersion.V35, SemanticVersion.V35), (LanguageVersion.V36, SemanticVersion.V36), (LanguageVersion.V37, SemanticVersion.V37), (LanguageVersion.V38, SemanticVersion.V38), (LanguageVersion.V40, SemanticVersion.V40), (LanguageVersion.V41, SemanticVersion.V41), (LanguageVersion.V43, SemanticVersion.V43), (LanguageVersion.V44, SemanticVersion.V44), (LanguageVersion.V45, SemanticVersion.V45), (LanguageVersion.V46, SemanticVersion.V46), (LanguageVersion.V47, SemanticVersion.V47), (LanguageVersion.V48, SemanticVersion.V48), (LanguageVersion.V49, SemanticVersion.V49), (LanguageVersion.V53, SemanticVersion.V53), (LanguageVersion.V54, SemanticVersion.V54), (LanguageVersion.V55, SemanticVersion.V55), (LanguageVersion.V56, SemanticVersion.V56), (LanguageVersion.V57, SemanticVersion.V57), (LanguageVersion.V58, SemanticVersion.V58), (LanguageVersion.V59, SemanticVersion.V59), (LanguageVersion.V60, SemanticVersion.V60), (LanguageVersion.V61, SemanticVersion.V61), (LanguageVersion.V62, SemanticVersion.V62), (LanguageVersion.V63, SemanticVersion.V63), (LanguageVersion.V64, SemanticVersion.V64), (LanguageVersion.V65, SemanticVersion.V65), (LanguageVersion.V66, SemanticVersion.V66), (LanguageVersion.V67, SemanticVersion.V67), (LanguageVersion.V68, SemanticVersion.V68), (LanguageVersion.V69, SemanticVersion.V69), (LanguageVersion.V70, SemanticVersion.V70), (LanguageVersion.V71, SemanticVersion.V71), (LanguageVersion.V72, SemanticVersion.V72), (LanguageVersion.V73, SemanticVersion.V73), (LanguageVersion.V74, SemanticVersion.V74), (LanguageVersion.V75, SemanticVersion.V75), (LanguageVersion.V76, SemanticVersion.V76), (LanguageVersion.V77, SemanticVersion.V77), (LanguageVersion.V78, SemanticVersion.V78), (LanguageVersion.V79, SemanticVersion.V79), (LanguageVersion.V80, SemanticVersion.V80), (LanguageVersion.V81, SemanticVersion.V81), (LanguageVersion.V82, SemanticVersion.V82), (LanguageVersion.V83, SemanticVersion.V83), (LanguageVersion.V84, SemanticVersion.V84), (LanguageVersion.V85, SemanticVersion.V85), (LanguageVersion.V87, SemanticVersion.V87), (LanguageVersion.V88, SemanticVersion.V88)],

        // Refuse new majors until audited. Keep this range to historical 32.x minors: the scan cannot detect changes in meaning.
        new(SemanticVersion.V32, 33))
    {
        // ESM v88 gives a comparison with null meaning in a command production (Screenplay decision 0219): it tests whether an optional input was supplied.
        // ESM v87 supports the caller's user name in a state policy. Both versions carry the Time primitive (v86), which the member scan refuses.
        // ESM v85 carries explicit audit identities for specification actions (Screenplay decision 0125).
        // ESM v84 carries screen-dialog navigation (Cratis/Stage#1406); the renderer refuses it (STAGE-ESM-094) rather than lose the open-time bindings or dialog stack.
        // ESM v83 carries caller-sourced query arguments and key parts (Cratis/Stage#1404); the renderer supports arguments and refuses composite key parts (STAGE-ESM-047).
        // ESM v82 carries update-only projection handlers (Cratis/Stage#1403); Chronicle has no no-backfill path yet, so the flag is refused (STAGE-ESM-093), never dropped or lowered to an upsert.
        // ESM v81 carries caller identity details (Cratis/Stage#1401); commands read non-role claims (Cratis/Stage#1423), other sources are refused (STAGE-ESM-016) and the declaration alone is ignored.
        // ESM v80 carries group declarations and group policy conditions, which render as matches of the caller's groups claim (Cratis/Stage#1400).
        // ESM v79 carries performed and graph query identities for agent exposure; it does not add graph query rendering.
        // ESM v78 carries the roles an application declares (Screenplay decision 0199), which render as Arc role declarations; the ledger gates their members separately from pair admission.
        // ESM v77 carries who may select a rehearsal and override availability in it (Cratis/Stage#1393), which render into the rehearsal's Arc registration; the ledger gates their members separately from pair admission.
        // ESM v76 gives workflows and their nodes semantic identities (Screenplay decision 0196), which the renderer does not need: it names them by name. Screenplay 7.24 writes v76 for every model with a workflow, so the pair is admitted and scanned.
        // ESM v75 carries stream-scoped, reducer-built and per-stream protected command reads. The renderer does not render them yet, so the ledger refuses those members per owner (STAGE-ESM-016) and admits the rest of a v75 model.
        // ESM v74 carries rehearsals (Cratis/Stage#1368), which render as Arc rehearsal registrations; the ledger gates their members separately from pair admission.
        // ESM v64-v67 add reads messages, screen title bindings, fixed screen data filters and query membership filters. The ledger gates their members separately from pair admission.
        // ESM v61-v63 add matching query filters, clock mappings and query tones. The ledger gates their members separately from pair admission.
        // ESM v60 carries a graph projection's declaring slice (Screenplay decision 0170), rendered as Arc declaration metadata alongside the unchanged graph records.
        // ESM v57 carries authenticated C# provided-value bodies (Cratis/Stage#1146, Screenplay decision 0167); native bodies remain refused.
        // ESM v56 carries free screens and their adoptions (Cratis/Stage#1150; Screenplay decision 0166). They are a stack-neutral UI contract that the backend target does not render.
        // ESM v55 carries exact event-tag expectations. Direct specs enforce them; generated specs refuse them (STAGE-ESM-095, part of Cratis/Stage#944).
        // ESM v54 carries graph queries that collect nested rows (Cratis/Stage#1144). The sandbox reads them as Chronicle graph views through Arc's graph session, and the renderer refuses them like every graph query (STAGE-ESM-068); its members are scanned so a member Stage has not classified is refused.
        // ESM v53 carries provided values (Cratis/Stage#1116) and audiences and availability gates, which STAGE-ESM-016 refuses per owner until they render; its members are scanned so a model using neither renders as before.
        // ESM v44-v49 are policies that decide from recorded state and row narrowing, which render; they are scanned because v42 screens are ignored and v43 set-once mappings and ordered children render as Chronicle projection behavior (Cratis/Stage#1056). ESM v37 is the command clock and v38 graphs, v40 graph queries, which the sandbox runs and the renderer does not render yet (STAGE-ESM-068). Clock members are refused by the ledger (STAGE-ESM-016), per owning command or specification at run time, except the default UTC time zone and UTC-now command conditions that SemanticCommandClockAdmission admits (Cratis/Stage#1043), so these pairs scan their members.
        // ESM v35 carries handler result contract v2 (Cratis/Stage#1438); the ledger scans its result and destination members.
        MemberScanned = [(LanguageVersion.V35, SemanticVersion.V35), (LanguageVersion.V37, SemanticVersion.V37), (LanguageVersion.V38, SemanticVersion.V38), (LanguageVersion.V40, SemanticVersion.V40), (LanguageVersion.V41, SemanticVersion.V41), (LanguageVersion.V43, SemanticVersion.V43), (LanguageVersion.V44, SemanticVersion.V44), (LanguageVersion.V45, SemanticVersion.V45), (LanguageVersion.V46, SemanticVersion.V46), (LanguageVersion.V47, SemanticVersion.V47), (LanguageVersion.V48, SemanticVersion.V48), (LanguageVersion.V49, SemanticVersion.V49), (LanguageVersion.V53, SemanticVersion.V53), (LanguageVersion.V54, SemanticVersion.V54), (LanguageVersion.V55, SemanticVersion.V55), (LanguageVersion.V56, SemanticVersion.V56), (LanguageVersion.V57, SemanticVersion.V57), (LanguageVersion.V58, SemanticVersion.V58), (LanguageVersion.V59, SemanticVersion.V59), (LanguageVersion.V60, SemanticVersion.V60), (LanguageVersion.V61, SemanticVersion.V61), (LanguageVersion.V62, SemanticVersion.V62), (LanguageVersion.V63, SemanticVersion.V63), (LanguageVersion.V64, SemanticVersion.V64), (LanguageVersion.V65, SemanticVersion.V65), (LanguageVersion.V66, SemanticVersion.V66), (LanguageVersion.V67, SemanticVersion.V67), (LanguageVersion.V68, SemanticVersion.V68), (LanguageVersion.V69, SemanticVersion.V69), (LanguageVersion.V70, SemanticVersion.V70), (LanguageVersion.V71, SemanticVersion.V71), (LanguageVersion.V72, SemanticVersion.V72), (LanguageVersion.V73, SemanticVersion.V73), (LanguageVersion.V74, SemanticVersion.V74), (LanguageVersion.V75, SemanticVersion.V75), (LanguageVersion.V76, SemanticVersion.V76), (LanguageVersion.V77, SemanticVersion.V77), (LanguageVersion.V78, SemanticVersion.V78), (LanguageVersion.V79, SemanticVersion.V79), (LanguageVersion.V80, SemanticVersion.V80), (LanguageVersion.V81, SemanticVersion.V81), (LanguageVersion.V82, SemanticVersion.V82), (LanguageVersion.V83, SemanticVersion.V83), (LanguageVersion.V84, SemanticVersion.V84), (LanguageVersion.V85, SemanticVersion.V85), (LanguageVersion.V87, SemanticVersion.V87), (LanguageVersion.V88, SemanticVersion.V88)]
    };

    internal static string UnauditedPair(LanguageVersion language, SemanticVersion semantics) =>
        $"ESM pair {language}/{semantics} is not an audited pair. Stage supports these audited ESM versions: {_auditedVersions.Value}. Upgrade Stage to a version that has audited it.{Reason(semantics)}";

    // Screenplay selects ESM v89 only for a model that declares a stream id prefix, so the refusal can name what the author wrote.
    static string Reason(SemanticVersion semantics) =>
        semantics == SemanticVersion.V89 ? " This model declares a stream id prefix, which Stage does not support yet (Cratis/Stage#1564)." : string.Empty;

    static string DescribeAuditedVersions()
    {
        var pairs = Descriptor.Audited.ToLookup(pair => pair.Language == new LanguageVersion(pair.Semantics.Major, pair.Semantics.Minor));
        var matching = pairs[true].Select(pair => pair.Semantics).Distinct().ToArray();
        var majors = matching.Where(version => version.Minor == 0).OrderBy(version => version.Major);

        // Consecutive majors have the same difference between their major number and their index.
        var ranges = majors
            .Select((version, index) => (Version: version, Range: version.Major - index))
            .GroupBy(entry => entry.Range, entry => entry.Version)
            .Select(range => range.ToArray())
            .Select(range => range.Length == 1 ? range[0].ToString() : $"{range[0]}-{range[^1]}");
        var minors = matching.Where(version => version.Minor != 0).Select(version => version.ToString());
        var mixed = pairs[false].Select(pair => $"{pair.Language}/{pair.Semantics}");
        return string.Join(", ", ranges.Concat(minors).Concat(mixed));
    }
}
