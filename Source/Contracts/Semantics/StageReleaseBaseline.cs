// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Syntax;
using Cratis.Screenplay.Workspaces;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>
/// Assesses admitted release revisions through Screenplay's resolved-schema equality check, without writing sidecars.
/// </summary>
public static class StageReleaseBaseline
{
    /// <summary>
    /// Checks the whole authoring workspace, including unsaved source and historical event revisions.
    /// </summary>
    /// <param name="workspace">The candidate with authoritative identity provenance.</param>
    /// <param name="baseline">The read-only baseline outcome.</param>
    /// <returns>The nonblocking assessment for the workspace's semantic revision.</returns>
    public static ReleaseBaselineAssessment Check(ScreenplayWorkspace workspace, ReleaseBaselineRead baseline)
    {
        var revision = workspace.Compilation.Value?.Model.Revision ?? default;
        if (ReadOutcome(baseline, workspace.IdentityCatalog.Application, revision) is { } outcome) return outcome;
        if (!workspace.Compilation.Success)
        {
            return CheckAdmissibleWorkspace(workspace, baseline);
        }

        if (!HasAuthoritativeIdentities(workspace.Compilation.Value!)) return Unavailable(revision, "Release baseline checks require authoritative document and event contract assignments.");

        var result = ReleaseBaseline.Check(workspace, baseline);
        if (result.Failure is not null) return new(ReleaseBaselineAssessmentStatus.Unavailable, revision, [], result.Reason ?? result.Failure);
        var entries = baseline.Document!.Entries.ToDictionary(entry => (entry.Event, entry.Revision));
        var violations = result.Violations.Select(violation =>
        {
            var entry = entries[(violation.Event, violation.Revision)];
            return new StageReleaseBaselineViolation(violation.Kind, EventContractId.Parse(violation.Event), violation.Revision, entry.EventType, entry.LastAddress, entry.AdmittedIn, violation.Path);
        });

        return new(ReleaseBaselineAssessmentStatus.Checked, revision, [.. violations]);
    }

    /// <summary>
    /// Reconstructs the exact source workspace from a compilation, requiring semantic-revision parity.
    /// </summary>
    /// <param name="compilation">The model and its original documents, identity catalog, and attachment contents.</param>
    /// <param name="baseline">The read-only baseline outcome.</param>
    /// <returns>The assessment, or unavailable when authoritative provenance or parity cannot be established.</returns>
    public static ReleaseBaselineAssessment Check(SemanticCompilation compilation, ReleaseBaselineRead baseline)
    {
        var revision = compilation.Model.Revision;
        var documents = compilation.Documents;
        if (ReadOutcome(baseline, documents.IdentityCatalog.Application, revision) is { } outcome) return outcome;
        if (!HasAuthoritativeIdentities(compilation)) return Unavailable(revision, "Release baseline checks require authoritative document and event contract assignments.");
        try
        {
            var workspace = ScreenplayWorkspace.Create(
                documents.IdentityCatalog.Application,
                compilation.Model.Application.Name,
                [.. documents.Documents.Select(document => WorkspaceDocument.Create(document.Id, document.StableKey, PortablePlayPath.Parse(document.DisplayPath), Encoding.UTF8.GetBytes(document.Text)))],
                documents.IdentityCatalog,
                documents.AttachmentContents,
                []);
            if (workspace.Compilation.Value?.Model.Revision == revision) return Check(workspace, baseline);

            var admissible = new SemanticModelCompiler().CompileAdmissible(compilation.Model.Application.Name, documents);
            return !admissible.Exclusions.IsEmpty && admissible.Compilation.Value is { } compiled && compiled.Model.Revision == revision
                ? CheckAdmissible(workspace, compiled, baseline, admissible.Exclusions)
                : Unavailable(revision, "The reconstructed workspace does not match the compilation's semantic revision.");
        }
        catch (Exception exception) when (exception is InvalidScreenplayWorkspace or InvalidWorkspaceDocument or InvalidPortablePlayPath or InvalidSemanticContract)
        {
            return Unavailable(revision, exception.Message);
        }
    }

    static ReleaseBaselineAssessment CheckAdmissibleWorkspace(ScreenplayWorkspace workspace, ReleaseBaselineRead baseline)
    {
        const string noModel = "Release baseline checks require an executable model.";
        if (workspace.AttachmentDiagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)) return Unavailable(default, noModel);
        try
        {
            var documents = SemanticDocumentSet.Create(
                [.. workspace.Documents.Select(document => SemanticSourceDocument.Create(document.Id, document.StableKey, document.Path.Value, document.Text))],
                workspace.IdentityCatalog,
                workspace.AttachmentContents);
            var admissible = new SemanticModelCompiler().CompileAdmissible(workspace.ApplicationName, documents);
            return !admissible.Exclusions.IsEmpty && admissible.Compilation.Value is { } compiled
                ? CheckAdmissible(workspace, compiled, baseline, admissible.Exclusions)
                : Unavailable(default, noModel);
        }
        catch (InvalidSemanticContract)
        {
            return Unavailable(default, noModel);
        }
    }

    static ReleaseBaselineAssessment CheckAdmissible(ScreenplayWorkspace workspace, SemanticCompilation compilation, ReleaseBaselineRead baseline, ImmutableArray<SemanticExclusion> exclusions)
    {
        var revision = compilation.Model.Revision;
        if (!HasAuthoritativeIdentities(compilation)) return Unavailable(revision, "Release baseline checks require authoritative document and event contract assignments.");

        var excludedSlices = ExcludedSliceMembers.Slices(exclusions);
        var excludedRevisions = WorkspaceSyntaxIndex.Create(workspace).Entries
            .Where(entry => entry.Node is EventSyntax && entry.Address?.Kind == SemanticKind.EventContract &&
                ExcludedSliceMembers.Contains(excludedSlices, workspace.IdentityCatalog, entry.Address))
            .ToLookup(entry => ((EventSyntax)entry.Node).Generation);
        var application = compilation.Model.Application;
        var contracts = Events(application).ToDictionary(contract => contract.ContractId);
        var violations = baseline.Document!.Entries.OrderBy(entry => entry.Event, StringComparer.Ordinal).ThenBy(entry => entry.Revision)
            .Select(entry => CompareAdmissibleRevision(entry, application, contracts, excludedRevisions[entry.Revision]))
            .OfType<StageReleaseBaselineViolation>();
        return new(ReleaseBaselineAssessmentStatus.Checked, revision, [.. violations]);
    }

    static StageReleaseBaselineViolation? CompareAdmissibleRevision(
        ReleaseBaselineEntry entry,
        SemanticApplication application,
        Dictionary<EventContractId, SemanticEventContract> contracts,
        IEnumerable<WorkspaceSyntaxEntry> excludedRevisions)
    {
        var id = EventContractId.Parse(entry.Event);
        var generation = new EventContractRevision(entry.Revision);
        if (contracts.TryGetValue(id, out var contract) && contract.FindRevision(id, generation) is { } current)
        {
            var schema = ReleaseSchemaCanonical.Resolve(application, contract.StoredName ?? contract.Name, current.Properties);
            return entry.EventType == schema.EventType && entry.SchemaHash == ReleaseSchemaCanonical.Hash(schema)
                ? null
                : new("BaselinedRevisionChanged", id, entry.Revision, entry.EventType, entry.LastAddress, entry.AdmittedIn, SchemaDifference(entry.Schema, schema));
        }

        return excludedRevisions.Any(declaration => IsExcludedRevision(declaration, id, entry))
            ? null
            : new("BaselinedRevisionMissing", id, entry.Revision, entry.EventType, entry.LastAddress, entry.AdmittedIn, null);
    }

    static bool IsExcludedRevision(WorkspaceSyntaxEntry declaration, EventContractId id, ReleaseBaselineEntry entry) =>
        declaration.EventContractId is { } assigned
            ? assigned == id

            // Pruning may remove the catalog assignment. Defer a verdict only if that exact released declaration is still in the source.
            : ModelNotesAddress.From(declaration.Address!).Parts.SequenceEqual(entry.LastAddress.Parts);

    static string? SchemaDifference(ReleaseSchema before, ReleaseSchema after)
    {
        using var previous = JsonDocument.Parse(ReleaseSchemaCanonical.Serialize(before));
        using var current = JsonDocument.Parse(ReleaseSchemaCanonical.Serialize(after));
        return Difference(previous.RootElement, current.RootElement, "$");
    }

    static string? Difference(JsonElement before, JsonElement after, string path)
    {
        if (before.ValueKind != after.ValueKind) return path;
        return before.ValueKind switch
        {
            JsonValueKind.Object => ObjectDifference(before, after, path),
            JsonValueKind.Array => ArrayDifference(before, after, path),
            _ => before.GetRawText() == after.GetRawText() ? null : path
        };
    }

    static string? ObjectDifference(JsonElement before, JsonElement after, string path)
    {
        foreach (var property in before.EnumerateObject())
        {
            if (!after.TryGetProperty(property.Name, out var value)) return $"{path}.{property.Name}";
            if (Difference(property.Value, value, $"{path}.{property.Name}") is { } change) return change;
        }

        return after.EnumerateObject().Where(property => !before.TryGetProperty(property.Name, out _)).Select(property => $"{path}.{property.Name}").FirstOrDefault();
    }

    static string? ArrayDifference(JsonElement before, JsonElement after, string path)
    {
        var length = Math.Min(before.GetArrayLength(), after.GetArrayLength());
        for (var index = 0; index < length; index++)
        {
            if (Difference(before[index], after[index], $"{path}[{index}]") is { } change) return change;
        }

        return before.GetArrayLength() == after.GetArrayLength() ? null : $"{path}[{length}]";
    }

    static ReleaseBaselineAssessment? ReadOutcome(ReleaseBaselineRead baseline, ApplicationIdentity application, SemanticRevision revision) => baseline switch
    {
        { Status: "absent" } => new(ReleaseBaselineAssessmentStatus.Absent, revision, []),
        { Status: "unreadable" } => new(ReleaseBaselineAssessmentStatus.Unreadable, revision, [], baseline.Reason),
        { Status: "valid", Document: { } document } when document.ApplicationIdentity == application.ToString() => null,
        _ => new(ReleaseBaselineAssessmentStatus.Unreadable, revision, [], baseline.Reason ?? "Unsupported release baseline or another application's identity.")
    };

    static bool HasAuthoritativeIdentities(SemanticCompilation compilation)
    {
        var catalog = compilation.Documents.IdentityCatalog;

        // An explicitly supplied catalog may retain LegacyBootstrap origins after persistence.
        // Require its actual assignments before reconstruction, never Resolve* fallbacks.
        return compilation.Documents.Documents.All(document => catalog.Documents.Any(assignment =>
                assignment.Id == document.Id && assignment.Key == document.StableKey)) &&
            Events(compilation.Model.Application).All(contract => catalog.EventContracts.Any(assignment => assignment.Id == contract.ContractId && assignment.Revision == contract.Revision));
    }

    static IEnumerable<SemanticEventContract> Events(SemanticApplication application) =>
        application.Modules.SelectMany(module => module.Features).SelectMany(Slices).SelectMany(slice => slice.Events);

    static IEnumerable<SemanticSlice> Slices(SemanticFeature feature) => feature.Slices.Concat(feature.Features.SelectMany(Slices));

    static ReleaseBaselineAssessment Unavailable(SemanticRevision revision, string reason) => new(ReleaseBaselineAssessmentStatus.Unavailable, revision, [], reason);
}
