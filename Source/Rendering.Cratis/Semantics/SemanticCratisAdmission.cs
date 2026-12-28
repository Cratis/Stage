// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Strings;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;
using Cratis.Stage.Rendering.Cratis.Semantics.Validation;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Admits only the ESM subset the first direct Cratis planner renders exactly.
/// </summary>
internal static partial class SemanticCratisAdmission
{
    /// <summary>
    /// Evaluates target support for the selected semantic scope.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="slices">The selected slices.</param>
    /// <returns>Blocking diagnostics for unsupported semantics.</returns>
    public static ImmutableArray<ArtifactRenderDiagnostic> Evaluate(
        SemanticApplicationContext context,
        IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var diagnostics = new List<ArtifactRenderDiagnostic>();

        // Standalone admission callers still need the version gates; the planner has already run them.
        if (context.Request.ReceivedDocument is not null || !SemanticVersionFeatures.Supports(context.Request.Model))
        {
            var range = CratisEsmRangeAdmission.Evaluate(context.Request, context);
            diagnostics.AddRange(range.Diagnostics);
            if (!range.IsAdmitted) return [.. diagnostics];
        }

        diagnostics.AddRange(SemanticVersionFeatureAdmission.Verify(context, slices));
        Evaluate(context, slices, diagnostics);
        return [.. diagnostics];
    }

    internal static void Evaluate(
        SemanticApplicationContext context,
        IReadOnlyList<LocatedSemanticSlice> slices,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        // Keep the audited surface available in Release as well as in the Debug-only specifications.
        _ = SemanticSurfaceLedger.Entries;
        _ = SemanticDependencyIndex.OutOfIndex;
        PassesPreconditions(context, slices, diagnostics);
        foreach (var specification in slices.SelectMany(located => located.Slice.Specifications))
        {
            if (context.SpecificationsUsingUnimplementedReadModels.TryGetValue(specification.Id, out var readModel))
            {
                diagnostics.Add(Error("STAGE-ESM-011", $"Specification '{specification.Name}' needs unimplemented read model '{context.ReadModels[readModel].Name}'.", specification.Id));
            }
        }

        ValidatePassiveReadModels(context, slices, diagnostics);
        ValidateExternalSinks(context, slices, diagnostics);
        ValidatePolicyBindings(context, diagnostics);
        Collect(() => ValidateStrings(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => LocalizationCatalogs.Validate(context, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateMatchPatterns(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateTypes(context, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateCompliance(context, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateConstraints(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateEventTypeIdentities(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => SemanticProvidedValueRendering.Admit(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => SemanticAvailabilityRendering.Admit(context, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => RehearsalAccessRendering.Admit(context, diagnostics), context.Application.Id, diagnostics, context);

        var analysedBodies = 0;
        foreach (var located in slices)
        {
            Collect(() => analysedBodies += ValidateSlice(context, located, diagnostics), located.Slice.Id, diagnostics, context);
        }

        foreach (var located in slices.Where(located => located.Slice.Kind != SemanticSliceKind.Translate))
        {
            Collect(() => SemanticSpecificationAdmission.Validate(context, located.Slice, diagnostics), located.Slice.Id, diagnostics, context);
        }

        Collect(() => ValidateGeneratedTypeNames(context, slices, diagnostics), context.Application.Id, diagnostics, context);

        if (slices.Any(_ => !_.Slice.Reducers.IsEmpty))
        {
            diagnostics.Add(new(
                "STAGE-ESM-023",
                ArtifactRenderDiagnosticSeverity.Information,
                $"{analysedBodies} transition bodies analysed.",
                context.Request.Model.Application.Id));
        }
    }

    /// <summary>
    /// Checks referenced localized messages before generating any artifacts.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="slices">The selected slices.</param>
    /// <param name="diagnostics">The blocking diagnostics.</param>
    internal static void ValidateStrings(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (context.Strings is null)
        {
            return;
        }

        var messages = context.Application.Concepts.SelectMany(concept => concept.Validations.Select(rule => (rule.Message, concept.Id)))
            .Concat(slices.SelectMany(located => located.Slice.Commands.SelectMany(command =>
                command.Validations.Select(rule => (rule.Message, command.Id))
                    .Concat(command.Requirements.Select(requirement => (requirement.Message, command.Id)))
                    .Concat(command.Reads.IsDefaultOrEmpty ? [] : command.Reads.Select(read => (read.Message, command.Id))))));
        foreach (var (message, artifact) in messages.Where(_ => _.Message?.StartsWith("$strings.", StringComparison.Ordinal) == true))
        {
            ValidateStringKey(context.Strings, message!, artifact, diagnostics);
        }
    }

    /// <summary>
    /// Checks whether a semantic type refers to a supported, resolved type.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="type">The declared type.</param>
    /// <param name="owner">The owning event, when checking an event property whose failure must refuse the whole render.</param>
    /// <returns>Whether the declared type exists.</returns>
    /// <exception cref="UnsupportedSemanticRendering">The type reference kind is not handled.</exception>
    internal static bool TypeExists(SemanticApplicationContext context, SemanticTypeReference type, SemanticId? owner = null) => type.Kind switch
    {
        SemanticTypeReferenceKind.Primitive => type.Primitive != SemanticPrimitiveType.Unknown,
        SemanticTypeReferenceKind.Concept => context.Concepts.ContainsKey(type.Target),
        SemanticTypeReferenceKind.CompositeType => context.Types.ContainsKey(type.Target),
        SemanticTypeReferenceKind.Unknown => false,
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticTypeReferenceKind), type.Kind, owner)
    };

    internal static bool UsesOpaquePolicies(SemanticApplicationContext context, IEnumerable<LocatedSemanticSlice> slices) =>
        slices.SelectMany(located => located.Slice.Commands.Select(command => command.Authorization)
                .Concat(located.Slice.Queries.Select(query => query.Authorization)))
            .OfType<SemanticAuthorization>()
            .Any(authorization => OpaquePolicies(authorization, context.Application.Policies).Any());

    /// <summary>
    /// Enumerates every top-level type the rendered application declares for the selected slices, with namespaces relative
    /// to the root namespace — the inventory admission checks for collisions and the C# import resolver resolves against.
    /// </summary>
    /// <param name="context">The application being rendered.</param>
    /// <param name="slices">The selected slices.</param>
    /// <returns>The generated declarations.</returns>
    internal static IEnumerable<GeneratedTypeDeclaration> GeneratedDeclarations(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices) =>
        StructuralDeclarations(
            context,
            slices,
            SemanticPolicyContextRuntime.GeneratedTypes(context, slices).Concat(ValidationTypes(context, slices))
                .Concat(SemanticReducerTypedContexts.Declarations(context, slices)),
            (SemanticValidationContextRuntime.UsesCommandReceiptTime(context, slices), SemanticValidationContextRuntime.OperationReads(context, slices)));

    /// <summary>
    /// Enumerates the declarations whose names must be reserved before the typed-context wrappers are allocated. It
    /// omits the wrappers and never reads body analysis, so allocating the wrappers cannot depend on themselves; the
    /// receipt-time helper is reserved conservatively whether or not it is eventually emitted.
    /// </summary>
    /// <param name="context">The application being rendered.</param>
    /// <param name="slices">The selected slices.</param>
    /// <returns>The reserved declarations.</returns>
    internal static IEnumerable<GeneratedTypeDeclaration> NamingReservations(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices) =>
        StructuralDeclarations(context, slices, null, (true, default));

    internal static IEnumerable<GeneratedTypeDeclaration> GeneratedResponseDeclarations(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices) =>
        slices.SelectMany(located => located.Slice.Commands
            .Where(command => command.Response is SemanticRecordCommandResponse)
            .Select(command => new GeneratedTypeDeclaration(
                command.Id,
                "Response",
                string.Join('.', located.Path.Select(Identifiers.ToPascalCase)),
                context.ResponseType(command))));

    internal static IEnumerable<GeneratedTypeDeclaration> GeneratedSpecificationDeclarations(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices) =>
        slices.SelectMany(located => located.Slice.Specifications
            .Where(specification => !context.RefusedSpecifications.Contains(specification.Id) && !context.SpecificationsUsingUnimplementedReadModels.ContainsKey(specification.Id))
            .SelectMany(specification =>
            SemanticSpecificationArtifactRenderer.ClassNames(specification, context).Select(name => new GeneratedTypeDeclaration(
                specification.Id,
                "Specification",
                string.Join('.', located.Path.Select(Identifiers.ToPascalCase).Append(name)),
                name))));

    static IEnumerable<(string Namespace, string Name)> ValidationTypes(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var descriptors = SemanticValidationContextRuntime.Selected(context, slices).ToArray();
        if (descriptors.Length == 0) yield break;
        var ns = string.Join('.', context.Domain.Append("TypedContexts"));
        foreach (var owner in descriptors.Select(descriptor => descriptor.OperationId!.Value).Distinct())
        {
            yield return (SemanticValidationContextRuntime.OwnerRelativeNamespace(context, owner), context.ContextNames.ContextRules(owner));
        }
        foreach (var descriptor in descriptors) yield return (ns, context.ContextNames.ContextWrapper(descriptor));
    }

    static void PassesPreconditions(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, List<ArtifactRenderDiagnostic> diagnostics)
    {
        // These checks refuse target capabilities, not the model's indexed structure. Current event
        // shapes remain available after a migration refusal, so independent body/spec checks can run.
        Collect(() => diagnostics.AddRange(SemanticDateComparisonAdmission.Verify(context, slices)), context.Application.Id, diagnostics, context);
        Collect(() => ValidateEventRevisions(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateReservedNamespace(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateEventSourceRoutes(context, slices, diagnostics), context.Application.Id, diagnostics, context);
        Collect(() => ValidateWholeNumberLiterals(context, slices, diagnostics), context.Application.Id, diagnostics, context);
    }

    static void ValidatePolicyBindings(SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var conflict in SemanticPolicyNames.Conflicts(context))
        {
            foreach (var operation in conflict.Operations)
            {
                if (!diagnostics.Exists(diagnostic => diagnostic.Code == ConflictingPolicyBindings.Code && diagnostic.Artifact == operation))
                {
                    diagnostics.Add(Error(ConflictingPolicyBindings.Code, conflict.Message, operation));
                }
            }
        }
    }

    static void Collect(Action validate, SemanticId artifact, List<ArtifactRenderDiagnostic> diagnostics, SemanticApplicationContext context)
    {
        try
        {
            validate();
        }
        catch (UnsupportedSemanticRendering exception)
        {
            var diagnostic = Error(exception.Code, exception.Message, exception.Owner ?? artifact);
            diagnostics.Add(diagnostic);
            if (exception.OwnerScoped) context.OwnerScopedRefusals.Add(diagnostic);
        }
        catch (InvalidTypedContext exception)
        {
            var diagnostic = Error("STAGE-ESM-021", exception.Message, artifact);
            diagnostics.Add(diagnostic);
            if (context.AllowsSliceTypedContextOmission && IsSliceArtifact(context, artifact))
            {
                context.OwnerScopedRefusals.Add(diagnostic);
            }
        }
    }

    static bool IsSliceArtifact(SemanticApplicationContext context, SemanticId artifact) =>
        artifact != context.Application.Id && context.AllSlices.Any(located => located.Slice.Id == artifact);

    static void ValidateReservedNamespace(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, List<ArtifactRenderDiagnostic> diagnostics)
    {
        // TypedContexts is reserved for reducer and policy runtime tokens and wrappers. A modeled
        // namespace with the same root path can rebind TenantId or Identity in unrelated artifacts.
        if ((slices.Any(_ => !_.Slice.Reducers.IsEmpty) || UsesOpaquePolicies(context, slices) || SemanticValidationContextRuntime.Selected(context, slices).Any()) && DeclaresTypedContexts(context))
        {
            diagnostics.Add(Error("STAGE-ESM-022", "Generated namespace 'TypedContexts' shadows the reserved reducer and policy runtime namespace.", context.Request.Model.Application.Id));
        }
    }

    static bool DeclaresTypedContexts(SemanticApplicationContext context) =>
        context.NamespacePaths.Any(path => path == $"{context.RootNamespace}.TypedContexts" || path == context.TypedContextsNamespace);

    static void ValidateGeneratedTypeNames(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var declarations = GeneratedDeclarations(context, slices).ToList();
        if (UnimplementedOperationResponseRendering.IsRequired(context))
        {
            declarations.Add(new(context.Application.Id, "Exception mapper", "GeneratedPolicies", UnimplementedOperationResponseRendering.TypeName));
        }

        var collisions = GeneratedTypeNames.Collisions(slices.Select(located => (IEnumerable<string>)located.Path), declarations)
            .Concat(SemanticCaptureDeclarationCollisions.Find(slices, declarations)).Distinct();
        foreach (var (artifact, kind, name) in collisions)
        {
            var message = kind == "Namespace"
                ? $"Generated type '{name}' collides with a generated C# namespace."
                : $"{kind} '{name}' collides with another generated C# type in the same namespace.";
            diagnostics.Add(Error("STAGE-ESM-012", message, artifact));
        }
    }

    static int ValidateSlice(SemanticApplicationContext context, LocatedSemanticSlice located, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var @event in located.Slice.Events.Where(@event =>
            !GeneratedPascalCase.EventMembersAreUnique(@event.Name, @event.Properties.Select(property => property.Name))))
        {
            diagnostics.Add(Error("STAGE-ESM-012", $"Event '{@event.Name}' has property names that collide in generated C#.", @event.Id));
        }

        // Every slice kind can declare queries, so this is checked for all of them.
        foreach (var query in located.Slice.Queries)
        {
            if (SemanticLiveNarrowing.Refusal(query) is { } refusal) diagnostics.Add(Error("STAGE-ESM-016", refusal, query.Id));
        }

        var analysedBodies = 0;
        Collect(() => analysedBodies = ValidateReducers(context, located.Slice, diagnostics), located.Slice.Id, diagnostics, context);
        Collect(() => ValidateSliceKind(context, located.Slice, diagnostics), located.Slice.Id, diagnostics, context);
        Collect(() => ValidateCallerFixtures(located.Slice, diagnostics), located.Slice.Id, diagnostics, context);
        Collect(() => SemanticSpecificationAdmission.ValidateInvocations(context, located.Slice, diagnostics), located.Slice.Id, diagnostics, context);
        return analysedBodies;
    }

    static void ValidateSliceKind(SemanticApplicationContext context, SemanticSlice slice, List<ArtifactRenderDiagnostic> diagnostics)
    {
        switch (slice.Kind)
        {
            case SemanticSliceKind.StateChange:
                ValidateStateChange(context, slice, diagnostics);
                break;
            case SemanticSliceKind.Translate:
                SemanticTranslationAdmission.Validate(context, slice, diagnostics);
                break;
            case SemanticSliceKind.Automation:
                ValidateAutomation(context, slice, diagnostics);
                break;
            case SemanticSliceKind.StateView:
                ValidateStateView(context, slice, diagnostics);
                break;
            default:
                diagnostics.Add(Error("STAGE-ESM-001", "The slice kind is not supported by the Cratis ESM planner.", slice.Id));
                break;
        }
    }

    static void ValidateStringKey(StringsCatalogInput.Catalog strings, string message, SemanticId artifact, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var key = message["$strings.".Length..];
        if (!strings.Locales[strings.DefaultLocale].ContainsKey(key))
        {
            diagnostics.Add(Error("STAGE-ESM-018", $"String key '{message}' is missing from the default locale '{strings.DefaultLocale}'.", artifact));
            return;
        }

        if (HasUnpreservableTranslation(strings, key))
        {
            diagnostics.Add(Error("STAGE-ESM-018", $"String key '{message}' contains formatting or control characters the Cratis validator cannot preserve.", artifact));
        }

        foreach (var (locale, entries) in strings.Locales)
        {
            if (!entries.TryGetValue(key, out var value)) continue;
            if (FirstValidationPlaceholder(value) is not { } placeholder) continue;

            var position = FirstPlaceholderPosition(value);
            diagnostics.Add(Error(LocalizationCatalogs.ValidationPlaceholder, $"The strings key '{key}' in locale '{locale}' uses placeholder '{{{placeholder}}}' at position {position}. Validation messages do not take placeholder arguments.", artifact));
        }
    }

    static bool HasUnpreservableTranslation(StringsCatalogInput.Catalog strings, string key) =>
        strings.Locales.Values.Any(locale => locale.TryGetValue(key, out var value) && value.Any(IsUnpreservable));

    static bool IsUnpreservable(char character) => char.IsControl(character) || char.IsSurrogate(character);

    static string? FirstValidationPlaceholder(string value)
    {
        try
        {
            var parts = StringsValue.Parse(value);
            if (StringsValue.GetPlaceholderNames(parts).Count == 0) return null;

            // Match the name to the first opening brace, not the traversal order of the name set.
            return parts.Select(part => part switch
            {
                StringsPlaceholder placeholder => placeholder.Name,
                StringsChoice choice => choice.Name,
                _ => null
            }).First(name => name is not null);
        }
        catch (InvalidStringsValue)
        {
            // Localization admission reports malformed messages separately.
            return null;
        }
    }

    // StringsValue does not expose offsets. Scan the already parsed value for an unquoted
    // opening brace; a valid placeholder cannot start at the final character.
    static int FirstPlaceholderPosition(string value)
    {
        var quoted = false;
        for (var index = 0; index < value.Length - 1; index++)
        {
            if (value[index] == '{' && !quoted) return index;
            if (value[index] != '\'') continue;

            var next = value[index + 1];
            if (next == '\'') index++;
            else quoted = !quoted && StartsQuotedText(next);
        }

        return -1;
    }

    static bool StartsQuotedText(char next) => next is '{' or '}';

    static void ValidateEventSourceRoutes(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var source in SemanticEventSourceArtifactRenderer.Selected(context, slices))
        {
            ValidateReservedNames(source, diagnostics);
            ValidateEventSourceNames(source, diagnostics);
        }

        foreach (var specification in slices.SelectMany(_ => _.Slice.Specifications))
        {
            ValidateFixtureRoutes(context, specification, diagnostics);
        }
    }

    static void ValidateReservedNames(SemanticEventSource source, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (source.SourceKind == "Default")
        {
            diagnostics.Add(Error("STAGE-ESM-030", "The stored event source name 'Default' is reserved by Chronicle.", source.Id));
        }

        foreach (var stream in source.Streams.Where(stream => stream.StreamKind == "All"))
        {
            diagnostics.Add(Error("STAGE-ESM-030", "The stored event stream name 'All' is reserved by Chronicle.", stream.Id));
        }
    }

    static void ValidateFixtureRoutes(SemanticApplicationContext context, SemanticSpecification specification, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var fixtures = specification.GivenEvents.Concat(specification.ThenEvents).Where(occurrence => occurrence.Route is not null).ToArray();
        if (fixtures.Any(occurrence => !SemanticSpecificationRouteRendering.CanFormat(occurrence.Route!, context)))
        {
            diagnostics.Add(Error("STAGE-ESM-030", $"Specification '{specification.Name}' has a fixture route whose stream identity cannot be formatted portably.", specification.Id));
        }

        // Companion scenarios replay actual command routes, even if a then-event leaves its route unspecified.
        if ((!specification.ThenReadModels.IsEmpty || !specification.ThenAbsentReadModels.IsEmpty || !specification.ThenQueries.IsEmpty) &&
            SemanticSpecificationRouteRendering.ForProductions(specification, context)
                .Concat(SemanticSpecificationRouteRendering.ForCommand(specification, context) is { } commandRoute ? [commandRoute] : [])
                .Any(route => !SemanticSpecificationRouteRendering.CanFormat(route, context)))
        {
            diagnostics.Add(Error("STAGE-ESM-030", $"Specification '{specification.Name}' has a command replay route whose stream identity cannot be formatted portably.", specification.Id));
        }
    }

    static bool IsProperty(SemanticExpression? expression, SemanticExpressionRootKind root, IEnumerable<SemanticId> candidates) =>
        expression is SemanticResolvedExpression { Source: SemanticExpressionSourceKind.Property } resolved &&
        resolved.Root == root && candidates.Contains(resolved.Target);

    static ArtifactRenderDiagnostic Error(string code, string message, SemanticId artifact) =>
        new(code, ArtifactRenderDiagnosticSeverity.Error, message, artifact);

    static ArtifactRenderDiagnostic Warning(string code, string message, SemanticId artifact) =>
        new(code, ArtifactRenderDiagnosticSeverity.Warning, message, artifact);

    static IEnumerable<GeneratedTypeDeclaration> StructuralDeclarations(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, IEnumerable<(string Namespace, string Name)>? typedContexts, (bool ReceiptTime, (bool Tenant, bool CausedBy) RuleContextReads) validation) =>
        GeneratedTypeNames.Declarations(
            context.Application,
            slices.Select(located => ((IEnumerable<string>)located.Path, located.Slice)),
            SelectedConstraints(context, slices).Select(selected =>
                ((IEnumerable<string>)context.Slice(selected.Slice.Id).Path, selected.Slice.Id, selected.Constraint)),
            rendersStringsCatalog: context.Strings is not null,
            opaquePolicyTypes: typedContexts,
            commonNamespace: string.Join('.', context.Domain.Append("Common")),
            eventSources: SemanticEventSourceArtifactRenderer.Selected(context, slices),
            eventSourcesNamespace: string.Join('.', context.Domain.Append("EventSources")),
            policiesNamespace: string.Join('.', context.Domain.Append("GeneratedPolicies")),
            selfReduces: context.SelfReduces,
            policyClassName: operation => SemanticPolicyNames.For(context)[operation].ClassName,
            commandReceiptTime: validation.ReceiptTime,
            ruleContextReads: validation.RuleContextReads)
            .Concat(SemanticTranslationAdmission.Declarations(context, slices))
            .Concat(SemanticOccurrenceAdmission.Declarations(context, slices));
}
