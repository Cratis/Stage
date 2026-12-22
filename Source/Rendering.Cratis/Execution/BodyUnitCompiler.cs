// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Validation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Cratis.Stage.Rendering.Cratis.Execution;

/// <summary>Compiles admitted rendered body units. Call only in the isolated worker.</summary>
public static partial class BodyUnitCompiler
{
    /// <summary>Compiles one immutable model revision and returns explicit verdicts for all requirements.</summary>
    /// <remarks>Run uses the new-application convention so admission matches a fresh Cratis render, not a legacy classic profile.</remarks>
    /// <param name="loaded">The resolved immutable semantic model.</param>
    /// <param name="cacheDirectory">The compiled unit cache.</param>
    /// <param name="profileVersion">The scaffold profile version selecting the target framework, or null for the default version 3.</param>
    /// <returns>The admission and compilation manifest.</returns>
    public static BodyUnitManifest Compile(LoadedSemanticModel loaded, string cacheDirectory, string? profileVersion = null) => Compile(loaded, cacheDirectory, static () => { }, profileVersion);

    internal static BodyUnitManifest CompileMounted(LoadedSemanticModel loaded, string cacheDirectory, string? profileVersion = null, Action? emitting = null)
    {
        var cache = BodyWorkerCacheDirectory.Prepare(cacheDirectory);
        return Compile(CreateContext(loaded, profileVersion, cache), loaded, cache, emitting ?? (static () => { }));
    }

    internal static BodyUnitManifest Compile(LoadedSemanticModel loaded, string cacheDirectory, Action emitting, string? profileVersion = null)
    {
        var cache = BodyWorkerCacheDirectory.Prepare(cacheDirectory);
        return Compile(CreateContext(loaded, profileVersion), loaded, cache, emitting);
    }

    internal static SemanticApplicationContext CreateContext(LoadedSemanticModel loaded, string? profileVersion = null, string? cacheDirectory = null)
    {
        var name = Identifiers.ToPascalCase(loaded.Model.Application.Name);
        var options = new CratisRenderingOptions(name, name);
        var profile = CratisRendering.WithReducerConvention(
            CratisRenderProfileVersions.CreateProfile(name, options, profileVersion),
            ReducerConventionInput.Create(loaded.Model.Application.Name, ReducerConvention.Classic with { SelfDefault = true, ModelBoundProjections = true }));
        var sources = WorkerSourceMapping.TryCreate(loaded, cacheDirectory, ref profile);
        var request = new ArtifactRenderRequest(loaded.Model, loaded.Plan, profile, new(ArtifactRenderScopeKind.Application, loaded.Model.Application.Id))
        {
            ImplementationRequirements = loaded.ImplementationRequirements,
            TypedContextDescriptors = loaded.TypedContextDescriptors,
            ImplementationContents = loaded.ImplementationContents,
            AttachmentDiagnostics = loaded.AttachmentDiagnostics
        };
        return new(request, options) { WorkerSources = sources };
    }

    static BodyUnitManifest Compile(SemanticApplicationContext context, LoadedSemanticModel loaded, string cache, Action emitting) =>
        new(loaded.Model.Revision.ToString(), [.. loaded.ImplementationRequirements.Select(requirement => CompileUnit(context, requirement, cache, emitting))]);

    static BodyUnitEntry CompileUnit(SemanticApplicationContext context, SemanticImplementationRequirement requirement, string cacheDirectory, Action emitting)
    {
        if (requirement.Role == SemanticImplementationRole.ReducerTransition) return CompileReducer(context, requirement, cacheDirectory, emitting);
        if (requirement.Role == SemanticImplementationRole.CommandHandler) return CompileHandler(context, requirement, cacheDirectory, emitting);
        if (requirement.Role == SemanticImplementationRole.WorkflowCompute) return CompileCompute(context, requirement, cacheDirectory, emitting);
        var (descriptor, body, refusal) = BodyUnitAdmission.Admit(context, requirement);
        if (refusal is not null) return refusal;
        try
        {
            var sources = BodyUnitSources.Render(context, descriptor!, body!);
            var build = new UnitBuild(sources, References(context), Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp14, (hash, peSha) => new BodyUnitEntry(requirement.RequirementId, requirement.Role.ToString(), true, UnitHash: hash, PeSha256: peSha, EntryType: SemanticValidationContextRuntime.RulesType(context, descriptor!.OperationId!.Value), EntryMethod: SemanticValidationContextRuntime.Method(context, descriptor!), WrapperType: $"{context.TypedContextsNamespace}.{SemanticValidationContextRuntime.Wrapper(context, descriptor!)}")
            {
                BodySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body!))),
                PropertyNames = PropertyNames(context),
                PropertyPaths = PropertyPaths(context, descriptor!),
                EnumValues = EnumValues(context)
            });
            return Build(new(context, requirement, descriptor!, cacheDirectory, emitting), build);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            return BodyUnitAdmission.Refuse(requirement, "STAGE-ESM-021", "Rendered compilation declarations or pinned references are unavailable.");
        }
    }

    static MetadataReference[] References(SemanticApplicationContext context)
    {
        // Only emission gets Chronicle metadata; BodyUnitAdmission still uses the renderer's unchanged analysis references.
        return [.. PureTransitionAdmission.AnalysisReferences(context.TargetFramework), SemanticGenerationBodyAdmission.FundamentalsReference, SemanticGenerationBodyAdmission.ChronicleReference];
    }

    static BodyUnitEntry Build(UnitScope scope, UnitBuild build)
    {
        var hash = Hash(scope.Context, scope.Descriptor, new(build.Sources, build.References, build.Language.ToString()));
        var cached = BodyUnitCache.Read(scope.CacheDirectory, hash);
        if (cached is not null) return cached;
        var compilation = CSharpCompilation.Create(
            $"BodyUnit_{hash}",
            build.Sources.Select((source, index) => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(build.Language), scope.Context.WorkerTree(index))),
            build.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, deterministic: true, nullableContextOptions: NullableContextOptions.Enable));
        return EmitUnit(scope, build, hash, compilation);
    }

    static BodyUnitEntry EmitUnit(UnitScope scope, UnitBuild build, string hash, CSharpCompilation compilation)
    {
        using var stream = new MemoryStream();
        scope.Emitting();
        var emitted = compilation.Emit(stream);
        if (!emitted.Success)
        {
            var error = emitted.Diagnostics.First(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            return BodyUnitAdmission.Refuse(scope.Requirement, "STAGE-ESM-021", "Rendered declaration compilation failed", scope.Context.CompilerDiagnostic(error, "Rendered declaration compilation failed"));
        }
        var pe = stream.ToArray();
        var entry = build.Entry(hash, Convert.ToHexString(SHA256.HashData(pe)));
        BodyUnitCache.Write(scope.CacheDirectory, entry, pe);
        return entry;
    }

    static string Hash(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, HashInput input) =>
        Hash(context, JsonSerializer.Serialize(descriptor), input);

    static string Hash(SemanticApplicationContext context, string descriptorIdentity, HashInput input)
    {
        var (sources, references, language) = input;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(SemanticModelSerializer.Serialize(context.Request.Model));
        Add(JsonSerializer.Serialize(context.Request.ImplementationRequirements));
        Add(descriptorIdentity);
        Add(typeof(BodyUnitCompiler).Module.ModuleVersionId.ToString());
        Add(typeof(SemanticApplication).Assembly.FullName!);
        Add(typeof(CSharpCompilation).Assembly.FullName!);
        Add($"{BodyWorkerMessages.ProtocolVersion}:{PureTransitionAdmission.ReferencePackVersionFor(context.TargetFramework)}:{context.TargetFramework}:{language}:Release:NullableEnable:Deterministic");
        foreach (var source in sources) Add(source);
        foreach (var reference in references.Where(reference => File.Exists(reference.Display))) hash.AppendData(SHA256.HashData(File.ReadAllBytes(reference.Display!)));
        return Convert.ToHexString(hash.GetHashAndReset());

        void Add(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }
    }

    static ImmutableDictionary<string, string> PropertyNames(SemanticApplicationContext context) => context.Commands.Values.SelectMany(command => command.Properties)
        .Concat(context.Application.Types.SelectMany(type => type.Properties)).DistinctBy(property => property.Id)
        .ToImmutableDictionary(property => property.Id.ToString(), context.MemberNames.Property);

    static ImmutableDictionary<string, string> PropertyPaths(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor) =>
        descriptor.OperationId is { } operation && context.Commands.TryGetValue(operation, out var command)
            ? command.Properties.ToImmutableDictionary(property => property.Name, context.MemberNames.WireProperty, StringComparer.Ordinal)
            : [];
}
