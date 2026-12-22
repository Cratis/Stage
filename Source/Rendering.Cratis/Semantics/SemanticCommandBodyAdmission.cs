// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics.Validation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Admits the render-only, synchronous, typed command payload ABI.</summary>
internal static class SemanticCommandBodyAdmission
{
    static readonly Dictionary<string, string> _ambientTokens = new(StringComparer.Ordinal)
    {
        ["Tenant"] = SemanticContextRuntimeTokens.TenantId,
        ["Identity"] = SemanticContextRuntimeTokens.Identity,
        ["CausedBy"] = SemanticContextRuntimeTokens.CausedBy,
        ["Causation"] = SemanticContextRuntimeTokens.Causation,
        ["Occurred"] = SemanticContextRuntimeTokens.DateTime
    };

    /// <summary>Gets the STAGE-ESM-015 refusal of a handler that needs a composite command snapshot, a shape refusal rather than an authorization one.</summary>
    /// <param name="command">The command.</param>
    /// <param name="context">The indexed application.</param>
    /// <returns>The refusal admission emits, or null when the command has no handler with a composite snapshot.</returns>
    internal static ArtifactRenderDiagnostic? CompositeSnapshotRefusal(SemanticCommand command, SemanticApplicationContext context) =>
        command.Handler is not null && SemanticCommandHandlerShape.HasCompositeSnapshot(command) ? CompositeSnapshot(command, context) : null;

    internal static bool IsCSharp(SemanticCommand command, SemanticApplicationContext context) =>
        SemanticCommandHandlerAdmission.Classify(command, context.Request).Kind == SemanticCommandHandlerAdmission.HandlerKind.CSharp;

    internal static SemanticImplementationRequirement? Verify(SemanticCommand command, SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (command.Handler is null) return null;
        var classification = SemanticCommandHandlerAdmission.Classify(command, context.Request);
        var pending = SemanticCommandHandlerAdmission.DegradablePendingRequirement(command, context, classification);
        var admitted = pending is not null ? HasPendingEnvelope(command, pending, diagnostics) : HasVerifiedBody(command, context, classification, diagnostics);
        if (!admitted || !HasSupportedShape(command, context, diagnostics)) return null;

        if (classification.Kind == SemanticCommandHandlerAdmission.HandlerKind.CSharp) Analyze(command, context, diagnostics);
        return pending;
    }

    internal static void WarnOnMissingBody(SemanticCommand command, SemanticImplementationRequirement requirement, SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var warning = new ArtifactRenderDiagnostic(
            ArtifactRenderDegradationCodes.UnsupportedConstruct,
            ArtifactRenderDiagnosticSeverity.Warning,
            $"Command handler for '{command.Name}' (requirement {requirement.RequirementId}) has no body. Its rendered body throws until a C# body is supplied.",
            command.Id);
        diagnostics.Add(warning);
        context.Degradations.Add(new(warning, "Add a csharp body to render it with the Cratis target."));
    }

    internal static RenderedFile RenderDescriptor(SemanticTypedContextDescriptor descriptor, SemanticApplicationContext context)
    {
        if (!IsCommandDescriptorProbe(descriptor, context))
        {
            // This probe checks every validation member; only members the body reads enter the emitted type catalog.
            using var spelling = SemanticValidationContextRuntime.IsValidationRole(descriptor.Role) ? QualifiedSpelling.Begin() : null;
            return SemanticTypedContextRenderer.Render(descriptor, context);
        }

        var command = context.Commands[descriptor.OperationId!.Value];
        var name = $"HandlerContextProbe_{SemanticCommandHandlerRendering.Suffix(command)}";
        var builder = context.CodeBuilder().Namespace(context.TypedContextsNamespace).OpenBlock($"internal static class {name}");
        SemanticCommandHandlerRendering.RenderContext(builder, command, context);
        builder.EndBlock();
        return new(Path.Combine(context.TypedContextsFolder, $"{name}.cs"), builder.ToString());
    }

    internal static IEnumerable<SemanticSpecification> WithoutBodySpecifications(IEnumerable<SemanticSpecification> specifications, SemanticApplicationContext context, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var specification in specifications)
        {
            if (ReachesUnsupportedBody(specification, context))
            {
                diagnostics.Add(new("STAGE-ESM-011", ArtifactRenderDiagnosticSeverity.Error, $"Specification '{specification.Name}' cannot render: only verified C# command handler bodies can execute in generated command scenarios.", specification.Id));
                continue;
            }
            yield return specification;
        }
    }

    internal static IEnumerable<SemanticSpecification> WithoutResultV2Specifications(
        IEnumerable<SemanticSpecification> specifications, SemanticApplicationContext context, ICollection<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var specification in specifications)
        {
            if (ReachesBody(specification, context) && SemanticCommandEventEntries.IsResultV2(context.Commands[specification.When!.Command]))
            {
                diagnostics.Add(new("STAGE-ESM-011", ArtifactRenderDiagnosticSeverity.Error, $"Specification '{specification.Name}' cannot render: result v2 specifications are not rendered yet (Cratis/Stage#1438).", specification.Id));
                continue;
            }
            yield return specification;
        }
    }

    /// <summary>Builds the closed compilation unit shared by admission and result-v1 worker execution.</summary>
    /// <param name="command">The command whose handler is compiled.</param>
    /// <param name="context">Semantic application and generated type context.</param>
    /// <param name="className">The class that holds the rendered handler members.</param>
    /// <returns>The complete C# source.</returns>
    internal static string HandlerSource(SemanticCommand command, SemanticApplicationContext context, string className)
    {
        var builder = new CSharpCodeBuilder();
        SemanticCommandHandlerRendering.Render(builder, command, context, probe: true);
        var located = context.DeclaringSlice(command.Id);
        var ownNamespace = SliceNaming.Namespace(context.RootNamespace, located.Path);
        var events = SemanticCommandEventEntries.For(command).Select(produced => context.Events[produced.EventContract]).DistinctBy(@event => @event.Id);
        var eventTypes = SemanticBodyDeclarations.Events(context, events);
        var imports = SemanticBodyDeclarations.EventNamespaces(context, events);
        return SemanticBodyCompilation.ImplicitUsings + string.Join(Environment.NewLine, imports.Select(@namespace => $"using {@namespace};")) + SemanticValidationContextRuntime.AnalysisDeclarations(context) + string.Join(Environment.NewLine, eventTypes) +
            $"namespace {ownNamespace} {{ internal class {className} {{ {builder} }} }}";
    }

    static bool IsCommandDescriptorProbe(SemanticTypedContextDescriptor descriptor, SemanticApplicationContext context) =>
        descriptor.Role == SemanticImplementationRole.CommandHandler && descriptor.OperationId is { } owner &&
        context.Commands.TryGetValue(owner, out var command) && IsCSharp(command, context);

    static bool ReachesUnsupportedBody(SemanticSpecification specification, SemanticApplicationContext context) =>
        ReachesBody(specification, context) && !IsCSharp(context.Commands[specification.When!.Command], context);

    static bool ReachesBody(SemanticSpecification specification, SemanticApplicationContext context) =>
        specification.When is { } action && context.Commands.TryGetValue(action.Command, out var command) && command.Handler is not null;

    static bool HasPendingEnvelope(SemanticCommand command, SemanticImplementationRequirement requirement, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (SemanticInlineCodeRendering.CommandEnvelope(requirement, command)) return true;
        diagnostics.Add(Error("STAGE-ESM-019", "The command handler envelope has an invalid role, version or capability.", command));
        return false;
    }

    static bool HasSupportedShape(SemanticCommand command, SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (!SemanticCommandHandlerShape.HasUnconditionalOutputs(command))
        {
            diagnostics.Add(Error("STAGE-ESM-019", "Command handlers require unconditional, declared event outputs.", command, context));
            return false;
        }
        var descriptors = context.Request.TypedContextDescriptors.Where(descriptor => descriptor.RequirementId == command.Handler!.RequirementId && descriptor.OperationId == command.Id).ToArray();
        if (descriptors.Length != 1 || !Matches(descriptors[0], command))
        {
            diagnostics.Add(Error("STAGE-ESM-021", "The command handler needs its wrapper-ready Command snapshot descriptor from this compilation.", command));
            return false;
        }
        if (SemanticCommandHandlerShape.HasCompositeSnapshot(command))
        {
            diagnostics.Add(CompositeSnapshot(command, context));
            return false;
        }
        return true;
    }

    static bool HasVerifiedBody(
        SemanticCommand command,
        SemanticApplicationContext context,
        SemanticCommandHandlerAdmission.Classification classification,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        var degrades = SemanticCommandHandlerAdmission.CanDegrade(command, context, classification);
        if (classification.Kind == SemanticCommandHandlerAdmission.HandlerKind.Pending ||
            (classification.Kind == SemanticCommandHandlerAdmission.HandlerKind.Foreign && !degrades))
        {
            return false;
        }
        if (classification.Kind != SemanticCommandHandlerAdmission.HandlerKind.CSharp && !degrades)
        {
            diagnostics.Add(Error("STAGE-ESM-019", classification.Reason ?? "Invalid command handler attachment.", command, context));
            return false;
        }
        var inline = SemanticInlineCodeRendering.CommandBody(command, context);
        diagnostics.AddRange(inline.Diagnostics);
        if (inline.Degraded)
        {
            var warning = inline.Diagnostics.Single(diagnostic => diagnostic.Code == ArtifactRenderDegradationCodes.InlineMismatch);
            context.Degradations.Add(new(warning, "Add a csharp body to render it with the Cratis target."));
        }
        return !inline.Refused;
    }

    static bool Matches(SemanticTypedContextDescriptor descriptor, SemanticCommand command)
    {
        if (!IsHandlerDescriptor(descriptor) || !MatchesResult(descriptor, command)) return false;
        var members = descriptor.Members;
        if (members.Any(member => member is not { Source: not null, Type: not null })) return false;
        var commands = members.Where(member => member.Name == "Command").ToArray();
        if (commands.Length != 1) return false;
        return MatchesCommandSnapshot(commands[0], command) &&
            HasOnlyKnownAmbientMembers(members.Where(other => other.Name != "Command" && !IsProvidedMember(other)));
    }

    static bool MatchesResult(SemanticTypedContextDescriptor descriptor, SemanticCommand command) =>
        SemanticCommandEventEntries.IsResultV2(command)
            ? descriptor.Result is { ResultVersion: 2 } result && !result.Entries.IsDefault && result.Entries.Select(entry => entry.EventContract)
                .SequenceEqual(SemanticCommandEventEntries.For(command).Select(entry => entry.EventContract))
            : descriptor.Result is null;

    // The compiler can describe a declared provide value, but Stage's generated handler context does not expose it.
    static bool IsProvidedMember(SemanticTypedContextMember member) =>
        member.Source is { } source && string.Equals(source.Kind, SemanticContextSourceKinds.Provided, StringComparison.Ordinal) && string.Equals(source.Path, member.Name, StringComparison.Ordinal) && member.IsNullable && !member.IsDerived;

    static bool MatchesCommandSnapshot(SemanticTypedContextMember member, SemanticCommand command) =>
        MatchesCommandMember(member, command) && MatchesSnapshotShape(member.Type, command) &&
        member.Type.Properties.SequenceEqual(command.Properties.Select(property => new SemanticContextProperty(property.Name, property.Id, property.Type)));

    // The compiler passes the Command snapshot plus a fixed ambient set; each ambient member is a non-derived runtime context value.
    static bool HasOnlyKnownAmbientMembers(IEnumerable<SemanticTypedContextMember> ambient)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return ambient.All(member => IsKnownAmbientMember(member) && seen.Add(member.Name));
    }

    static bool IsKnownAmbientMember(SemanticTypedContextMember member)
    {
        return member.Name is not null && _ambientTokens.TryGetValue(member.Name, out var token) && IsAmbientMember(member, token);
    }

    static bool IsAmbientMember(SemanticTypedContextMember member, string token) =>
        !member.IsNullable && !member.IsDerived && IsAmbientRuntimeType(member.Type, token) && IsFixedAmbientSource(member);

    static bool IsAmbientRuntimeType(SemanticContextType type, string token) =>
        type.Kind == SemanticContextTypeKinds.Runtime && type.RuntimeToken == token && type.ModelType is null && type.Shape is null && type.Properties.IsEmpty;

    static bool IsFixedAmbientSource(SemanticTypedContextMember member) =>
        member.Source.Kind == SemanticContextSourceKinds.ContextContract && member.Source.SemanticId is null && member.Source.Path == member.Name;

    static bool IsHandlerDescriptor(SemanticTypedContextDescriptor descriptor) =>
        descriptor.IsWrapperReady && descriptor.Role == SemanticImplementationRole.CommandHandler && descriptor.ContextVersion == 1 && !descriptor.Members.IsDefault;

    static bool MatchesCommandMember(SemanticTypedContextMember member, SemanticCommand command) =>
        !member.IsNullable && !member.IsDerived && member.Name == "Command" &&
        member.Source.Kind == SemanticContextSourceKinds.Command && member.Source.SemanticId == command.Id && member.Source.Path == "Command";

    static bool MatchesSnapshotShape(SemanticContextType type, SemanticCommand command) =>
        type.Kind == SemanticContextTypeKinds.Shape && type.Shape == command.Id && type.ModelType is null && type.RuntimeToken is null;

    static void Analyze(SemanticCommand command, SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var source = HandlerSource(command, context, "HandlerProbe");
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview));
        var compilation = SemanticBodyCompilation.Create("CommandBodyProbe", tree, context.TargetFramework);
        var model = compilation.GetSemanticModel(tree);
        var method = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == SemanticCommandHandlerRendering.Method(command, context));
        var unavailable = method.DescendantNodes().OfType<ExpressionSyntax>().Any(expression =>
            UnavailableAccess(expression, model, SemanticCommandHandlerRendering.ContextType(command, context)));
        if (unavailable)
        {
            diagnostics.Add(Error("STAGE-ESM-015", "The command handler may access only the immutable Command snapshot; ambient context is unavailable.", command, context));
            return;
        }
        var dynamicBody = method.DescendantNodes().OfType<ExpressionSyntax>().Any(expression => model.GetTypeInfo(expression).Type?.TypeKind == TypeKind.Dynamic);
        if (dynamicBody)
        {
            diagnostics.Add(Error("STAGE-ESM-019", "Dynamic values are not part of the typed command handler ABI.", command, context));
            return;
        }
        var failures = compilation.GetDiagnostics().Where(SemanticBodyCompilation.IsFailure).ToArray();
        if (failures.Length > 0)
        {
            diagnostics.Add(Error("STAGE-ESM-019", $"The command handler does not satisfy its typed event return contract: {string.Join("; ", failures.Select(diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)))}", command, context));
        }
    }

    static bool UnavailableAccess(ExpressionSyntax expression, SemanticModel model, string contextType) => expression switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText != "Command" && IsContext(access.Expression, model, contextType),
        ElementAccessExpressionSyntax access => IsContext(access.Expression, model, contextType),
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText != "Command" && ConditionalReceiverIsContext(binding, model, contextType),
        ElementBindingExpressionSyntax binding => ConditionalReceiverIsContext(binding, model, contextType),
        _ => false
    };

    static bool IsContext(ExpressionSyntax expression, SemanticModel model, string contextType) => model.GetTypeInfo(expression).Type?.Name == contextType;

    static bool ConditionalReceiverIsContext(ExpressionSyntax binding, SemanticModel model, string contextType) =>
        binding.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault(access => access.WhenNotNull.Span.Contains(binding.Span)) is { } conditional &&
        IsContext(conditional.Expression, model, contextType);

    static ArtifactRenderDiagnostic CompositeSnapshot(SemanticCommand command, SemanticApplicationContext context) =>
        Error("STAGE-ESM-015", "Composite command snapshots are not available to command handlers.", command, context);

    static ArtifactRenderDiagnostic Error(string code, string message, SemanticCommand command, SemanticApplicationContext? context = null) =>
        new(code, ArtifactRenderDiagnosticSeverity.Error, context is null ? message : $"{message} {SemanticCommandHandlerShape.Describe(command, context)}".ReplaceLineEndings(" "), command.Id);
}
