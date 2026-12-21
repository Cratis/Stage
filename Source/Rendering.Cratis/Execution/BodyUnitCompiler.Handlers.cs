// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Cratis.Stage.Rendering.Cratis.Execution;

public static partial class BodyUnitCompiler
{
    internal static BodyUnitEntry CompileHandler(SemanticApplicationContext context, SemanticImplementationRequirement requirement, string cacheDirectory, (Action Emitting, Func<SemanticApplicationContext, SemanticCommand, BodyUnitSources.HandlerSources> Render) compilation)
    {
        try
        {
            var (command, refusal) = BodyUnitAdmission.AdmitHandler(context, requirement);
            if (refusal is not null) return refusal;
            var unit = compilation.Render(context, command!);
            return BuildHandler(new(context, requirement, command!), unit, cacheDirectory, compilation.Emitting);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            return BodyUnitAdmission.Refuse(requirement, "STAGE-ESM-021", "Command handler compilation or pinned references are unavailable.");
        }
    }

    static BodyUnitEntry CompileHandler(SemanticApplicationContext context, SemanticImplementationRequirement requirement, string cacheDirectory, Action emitting) =>
        CompileHandler(context, requirement, cacheDirectory, (emitting, BodyUnitSources.RenderHandler));

    static BodyUnitEntry BuildHandler(HandlerBuild build, BodyUnitSources.HandlerSources unit, string cacheDirectory, Action emitting)
    {
        var (context, requirement, command) = build;

        // The worker compiles with the very references render admission analyzed the handler against.
        var references = PureTransitionAdmission.AnalysisReferences(context.TargetFramework);
        var hash = Hash(context, "retained-handler-v2:" + command.Id, new([unit.Source, unit.Path, unit.EntryType, unit.EntryMethod, "retained-handler-v2"], references, nameof(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview)));
        var tree = CSharpSyntaxTree.ParseText(unit.Source, new CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview), context.WorkerTree(0, unit.Path));
        var compilation = CSharpCompilation.Create($"BodyUnit_{hash}", [tree], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, generalDiagnosticOption: ReportDiagnostic.Error, deterministic: true, nullableContextOptions: NullableContextOptions.Enable));
        var descriptor = context.Request.TypedContextDescriptors.Single(item => item.RequirementId == requirement.RequirementId && item.OperationId == command.Id);
        var verdict = PureTransitionAdmission.AnalyzeRenderedHandler(compilation, unit.EntryMethod, descriptor, context);
        if (!verdict.Accepted) return BodyUnitAdmission.Refuse(requirement, verdict.Code!, verdict.Reason!, verdict.WorkerDiagnostic);
        var cached = BodyUnitCache.Read(cacheDirectory, hash);
        if (cached is not null) return cached;

        using var stream = new MemoryStream();
        emitting();
        var emitted = compilation.Emit(stream);
        if (!emitted.Success) return BodyUnitAdmission.Refuse(requirement, "STAGE-ESM-021", "Rendered handler compilation failed: " + emitted.Diagnostics.First(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        var pe = stream.ToArray();
        var stateMembers = StateProperties(context).ToImmutableDictionary(member => HandlerMemberKey(member.Type, member.Property), member => member.Property.Id.ToString());
        var entry = new BodyUnitEntry(requirement.RequirementId, requirement.Role.ToString(), true, UnitHash: hash, PeSha256: Convert.ToHexString(SHA256.HashData(pe)), EntryType: unit.EntryType, EntryMethod: unit.EntryMethod, WrapperType: unit.SnapshotType)
        {
            BodySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(BodyOf(context, requirement, command)))),
            PropertyNames = HandlerProperties(context, command),
            StateMembers = stateMembers,
            EnumValues = EnumValues(context),
            EventTypes = [.. command.Produces.Select(produced => context.Events[produced.EventContract])
                .Select(@event => SliceType(context, @event.Id, @event.Name)).Distinct(StringComparer.Ordinal)],
            ProducedEvents = HandlerProducedEvents(context, command, stateMembers)
        };
        BodyUnitCache.Write(cacheDirectory, entry, pe);
        return entry;
    }

    static ImmutableArray<BodyProducedEvent> HandlerProducedEvents(SemanticApplicationContext context, SemanticCommand command, ImmutableDictionary<string, string> stateMembers) =>
        [.. command.Produces.Select(produced => context.Events[produced.EventContract]).Select(@event =>
        {
            var eventType = SliceType(context, @event.Id, @event.Name);
            return new BodyProducedEvent(eventType, [.. @event.Properties.Select(property => stateMembers[HandlerMemberKey(eventType, property)])]);
        })];

    static string HandlerMemberKey(string type, SemanticProperty property) => $"{type}.{Identifiers.ToPascalCase(property.Name)}";

    static string BodyOf(SemanticApplicationContext context, SemanticImplementationRequirement requirement, SemanticCommand command)
    {
        var diagnostics = ImmutableArray.CreateBuilder<ArtifactRenderDiagnostic>();
        return SemanticImplementationAdmission.TryGetVerifiedBody(context.Request, requirement.RequirementId, command.Id, diagnostics, out var body) ? body! : throw new InvalidOperationException("The verified handler body is unavailable.");
    }

    // The command's own members are matched to snapshot constructor parameters by name, the rest map composite and event members.
    static ImmutableDictionary<string, string> HandlerProperties(SemanticApplicationContext context, SemanticCommand command) =>
        StateProperties(context).Select(member => member.Property).Concat(command.Properties).DistinctBy(property => property.Id)
            .ToImmutableDictionary(property => property.Id.ToString(), property => Identifiers.ToPascalCase(property.Name));

    sealed record HandlerBuild(SemanticApplicationContext Context, SemanticImplementationRequirement Requirement, SemanticCommand Command);
}
