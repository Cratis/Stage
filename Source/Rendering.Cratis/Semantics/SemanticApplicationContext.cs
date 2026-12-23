// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Rendering.Model;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;
using Cratis.Stage.Rendering.Cratis.Semantics.Graphs;
using Cratis.Stage.Rendering.Cratis.Semantics.Projections;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Indexes one executable semantic application by stable identity for direct Cratis rendering.
/// </summary>
internal sealed partial class SemanticApplicationContext
{
    readonly Dictionary<SemanticId, LocatedSemanticSlice> _slices = [];
    readonly Dictionary<SemanticId, SemanticCaptureMemberPlan> _captureMembers = [];
    readonly Lazy<IReadOnlyList<GeneratedTypeName>> _generatedTypeSeed;
    readonly Lazy<IReadOnlyList<GeneratedTypeName>> _generatedTypes;
    readonly Lazy<IReadOnlyDictionary<SemanticId, string>> _responseTypes;
    readonly Lazy<SemanticInlineNames> _inlineNames;
    readonly Lazy<SemanticInlineNames> _contextNames;
    readonly Lazy<IReadOnlySet<string>> _typedContextTypes;
    readonly Dictionary<(SemanticSlice Slice, SemanticId? Reducer), SemanticReducerBindingEnvironment> _reducerBindings = [];
    Lazy<IReadOnlyList<GeneratedTypeName>>? _admittedGeneratedTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="SemanticApplicationContext"/> class.
    /// </summary>
    /// <param name="request">The immutable artifact render request.</param>
    /// <param name="options">The explicit options admitted by the complete package-profile validation.</param>
    public SemanticApplicationContext(ArtifactRenderRequest request, CratisRenderingOptions options)
    {
        Request = request;
        AllowsSliceTypedContextOmission = !options.Strict && options.Refusals == ArtifactRefusalMode.RenderAround;
        var performed = SemanticPerformedQueries.Lift(request);
        Application = performed.Application;
        PerformedQueries = performed.Performed;
        PerformedQueryRejections = performed.Rejections;
        RootNamespace = options.RootNamespace;
        ContractsFolder = $"{options.ProjectName}.Events.Contracts";
        Domain = DomainPlacementInput.From(request.Profile);
        PassiveReadModelsInput.TryRead(request.Profile, request.Model, out var passiveReadModels);
        PassiveReadModels = passiveReadModels;
        Sinks = Realization.SinksInput.TryRead(request.Profile, request.Model, out var sinks) ? sinks : Contracts.Semantics.RealizedSinks.None;
        Strings = StringsCatalogInput.From(request.Profile);
        TargetFramework = CratisRenderProfileVersions.TargetFramework(request.Profile);
        ReducerConventionInput.TryRead(request.Profile, Application.Name, out var reducerConvention);
        ReducerConvention = reducerConvention;
        var metadata = request.Profile.Inputs.SingleOrDefault(input => input.Name == AuthoringMetadataInput.Name);
        Documentation = metadata is not null && AuthoringMetadataInput.TryRead(metadata, request.Model, out var catalog) ? catalog : null;
        SourceLines = InlineSourceLine.Map(request);
        Concepts = IndexIdentities(Application.Concepts, _ => _.Id, "concept");
        Types = IndexIdentities(Application.Types, _ => _.Id, "composite type");

        foreach (var module in Application.Modules)
        {
            foreach (var feature in module.Features)
            {
                IndexFeature(module, feature, [.. Domain, module.Name]);
            }
        }

        Events = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Events), _ => _.Id, "event");
        Commands = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Commands), _ => _.Id, "command");
        ReadModels = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.ReadModels), _ => _.Id, "read model");
        Projections = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Projections), _ => _.Id, "projection");
        Reducers = [.. _slices.Values.SelectMany(_ => _.Slice.Reducers)];
        Queries = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Queries), _ => _.Id, "query");
        MemberNames = new(Commands.Values, ReadModels.Values, Queries.Values);
        Specifications = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Specifications), _ => _.Id, "specification");
        IdentifierConcepts = FindIdentifierConcepts();
        Constraints = [.. _slices.Values.SelectMany(located => located.Slice.Constraints.Select(constraint => (located.Slice, constraint)))];
        _generatedTypeSeed = new(() =>
        [
            new(string.Empty, "Program"),
            .. CaptureSourceTypes(),
            .. GraphTypes(),
            .. SemanticCratisAdmission.GeneratedDeclarations(this, [.. _slices.Values]).Select(type =>
                new GeneratedTypeName(type.Namespace.Length == 0 ? RootNamespace : CatalogNames.Qualify(RootNamespace, type.Namespace), type.Name))
        ]);
        _responseTypes = new(ResolveResponseTypes);
        _inlineNames = new(() => SemanticInlineNames.Create(this));
        _contextNames = new(() => SemanticInlineNames.CreateContexts(this));
        _typedContextTypes = new(() => TypedContextTypes.Names(this));
        _generatedTypes = new(() =>
        [
            .. _generatedTypeSeed.Value,
            .. ImportedTypes,
            .. SemanticCratisAdmission.GeneratedResponseDeclarations(this, [.. _slices.Values]).Select(type =>
                new GeneratedTypeName(type.Namespace.Length == 0 ? RootNamespace : CatalogNames.Qualify(RootNamespace, type.Namespace), type.Name))
        ]);
    }

    /// <summary>
    /// Gets the request being rendered.
    /// </summary>
    public ArtifactRenderRequest Request { get; }

    /// <summary>
    /// Gets the semantic application.
    /// </summary>
    public SemanticApplication Application { get; }

    /// <summary>Gets the explicitly passive identities admitted from the hashed profile input.</summary>
    public ImmutableHashSet<SemanticId> PassiveReadModels { get; }

    /// <summary>
    /// Gets the named sinks admitted from the hashed profile input, and the read models and graphs that choose one.
    /// </summary>
    public Contracts.Semantics.RealizedSinks Sinks { get; }

    /// <summary>
    /// Gets the destination-independent application namespace.
    /// </summary>
    public string RootNamespace { get; }

    /// <summary>
    /// Gets the optional validated locale catalog.
    /// </summary>
    public StringsCatalogInput.Catalog? Strings { get; }

    /// <summary>
    /// Gets concepts by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticConcept> Concepts { get; }

    /// <summary>
    /// Gets composite types by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticCompositeType> Types { get; }

    /// <summary>
    /// Gets event contracts by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticEventContract> Events { get; }

    /// <summary>
    /// Gets commands by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticCommand> Commands { get; private set; }

    /// <summary>
    /// Gets read models by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticReadModel> ReadModels { get; private set; }

    /// <summary>
    /// Gets projections by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticProjection> Projections { get; private set; }

    /// <summary>Gets reducer definitions across all slices.</summary>
    public IReadOnlyList<SemanticReducer> Reducers { get; }

    /// <summary>
    /// Gets queries by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticKeyedQuery> Queries { get; }

    /// <summary>
    /// Gets specifications by semantic identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, SemanticSpecification> Specifications { get; }

    /// <summary>
    /// Gets specification identities explicitly omitted from this render.
    /// </summary>
    public ImmutableHashSet<SemanticId> RefusedSpecifications { get; private set; } = [];

    /// <summary>
    /// Gets concept identities used as modeled runtime identifiers.
    /// </summary>
    public IReadOnlySet<SemanticId> IdentifierConcepts { get; }

    /// <summary>
    /// Gets every append-time constraint in the application with the slice declaring it.
    /// </summary>
    public IReadOnlyList<(SemanticSlice Slice, SemanticConstraint Constraint)> Constraints { get; }

    // A fluent projection selected only to preserve the name keeps the flat fixture identity check.
    internal List<SemanticProjectionTransition> NamePreservingFlatTransitions { get; } = [];

    /// <summary>
    /// Gets whether slice-owned typed-context failures may be rendered around.
    /// </summary>
    internal bool AllowsSliceTypedContextOmission { get; }

    /// <summary>
    /// Gets the identities of the queries a performer answers, which the application lists beside the declared ones.
    /// </summary>
    internal IReadOnlySet<SemanticId> PerformedQueries { get; }

    /// <summary>
    /// Gets the folder and project name that carry the application's own public events.
    /// </summary>
    internal string ContractsFolder { get; }

    /// <summary>
    /// Gets the target framework of the selected scaffold profile, which selects the audited reference pack for pure body analysis.
    /// </summary>
    internal string TargetFramework { get; }

    /// <summary>
    /// Gets the own public events and the declarations they need, which render into the contracts project.
    /// </summary>
    internal SemanticEventContracts EventContracts => field ??= SemanticEventContracts.From(this);

    internal IReadOnlyDictionary<SemanticId, OriginContractDefinition> ImportedSharedTypes { get; set; } = ImmutableDictionary<SemanticId, OriginContractDefinition>.Empty;

    internal IReadOnlyDictionary<SemanticId, OriginContractEvent> ImportedEvents { get; set; } = ImmutableDictionary<SemanticId, OriginContractEvent>.Empty;

    /// <summary>
    /// Gets every type the imported origin contracts projects declare. Generated files refer to them, so the import resolver must know them.
    /// </summary>
    internal ImmutableArray<GeneratedTypeName> ImportedTypes { get; init; } = [];

    /// <summary>
    /// Gets why a performed query cannot render, by the identity of the read model it returns.
    /// </summary>
    internal IReadOnlyDictionary<SemanticId, string> PerformedQueryRejections { get; }

    internal GeneratedMemberNames MemberNames { get; }

    /// <summary>Gets whole-application inline names, independent of the requested render scope.</summary>
    internal SemanticInlineNames InlineNames => _inlineNames.Value;

    /// <summary>Gets the typed-context wrapper and helper names, allocated without reading the generated type inventory they feed.</summary>
    internal SemanticInlineNames ContextNames => _contextNames.Value;

    /// <summary>Gets the full names of exactly the allocated typed-context wrappers and local query shapes.</summary>
    internal IReadOnlySet<string> TypedContextTypeNames => _typedContextTypes.Value;

    internal List<ArtifactRenderDiagnostic> InlineDiagnostics { get; } = [];

    /// <summary>
    /// Gets the owners omitted from this render, which context-wide producers must skip.
    /// </summary>
    internal ImmutableHashSet<SemanticId> OmittedOwners { get; set; } = [];

    internal List<ArtifactRenderDiagnostic> OwnerScopedRefusals { get; } = [];

    /// <summary>
    /// Gets the generated-type inventory: the admitted declarations, the types of imported origin contracts and the command response types and, once admission has assigned
    /// <see cref="RefusedSpecifications"/>, the classes of exactly the specifications that are rendered.
    /// </summary>
    internal IReadOnlyList<GeneratedTypeName> GeneratedTypes => (_admittedGeneratedTypes ?? _generatedTypes).Value;

    /// <summary>
    /// Gets the degradations admission recorded while it kept rendering, each paired with the warning it added to the plan diagnostics.
    /// </summary>
    internal List<ArtifactRenderDegradation> Degradations { get; } = [];

    internal Dictionary<SemanticId, ArtifactRenderDiagnostic> UnimplementedReadModels { get; } = [];

    internal Dictionary<SemanticId, SemanticId> SpecificationsUsingUnimplementedReadModels { get; } = [];

    /// <summary>Gets the queries whose endpoints are retained but cannot execute.</summary>
    internal Dictionary<SemanticId, ArtifactRenderDiagnostic> UnimplementedQueries { get; } = [];

    internal Dictionary<SemanticId, string> DeniedOperations { get; } = [];

    internal List<SemanticVersionFeature> DeniedValidationFeatures { get; } = [];

    /// <summary>
    /// Gets the $eventContext paths whose projection mappings were omitted, by read model.
    /// </summary>
    internal Dictionary<SemanticId, ImmutableArray<string>> OmittedEventContextMappings { get; } = [];

    /// <summary>
    /// Gets the nested property paths whose mappings through an optional intermediate were omitted, by read model.
    /// </summary>
    internal Dictionary<SemanticId, ImmutableArray<string>> OmittedOptionalMappings { get; } = [];

    internal IReadOnlyList<LocatedSemanticSlice> AllSlices => [.. _slices.Values];

    internal ReducerConvention ReducerConvention { get; }

    internal IReadOnlyList<string> Domain { get; }
    internal string CommonFolder => string.Join('/', Domain.Append("Common"));
    internal string CommonNamespace => string.Join('.', new[] { RootNamespace }.Concat(Domain).Append("Common"));
    internal string PoliciesFolder => string.Join('/', Domain.Append("GeneratedPolicies"));
    internal string PoliciesNamespace => string.Join('.', new[] { RootNamespace }.Concat(Domain).Append("GeneratedPolicies"));
    internal string TypedContextsFolder => string.Join('/', Domain.Append("TypedContexts"));
    internal string TypedContextsNamespace => string.Join('.', new[] { RootNamespace }.Concat(Domain).Append("TypedContexts"));

    internal AuthoringMetadataInput.Catalog? Documentation { get; }
    internal IReadOnlyDictionary<string, InlineSourceLine>? SourceLines { get; }

    internal Dictionary<string, IReadOnlySet<string>> ReducerContextReads { get; } = [with(comparer: StringComparer.Ordinal)];

    /// <summary>Gets the admitted opaque policy bodies' context reads, by requirement and use site.</summary>
    internal Dictionary<(string RequirementId, SemanticId Operation), IReadOnlySet<string>> PolicyContextReads { get; } = [];

    /// <summary>Gets distinct generated namespace prefixes, including slices outside the selected scope.</summary>
    internal IEnumerable<string> NamespacePaths => _slices.Values.SelectMany(located =>
    {
        var segments = RootNamespace.Split('.').Concat(located.Path.Select(Identifiers.ToPascalCase)).ToArray();
        return Enumerable.Range(1, segments.Length).Select(length => string.Join('.', segments.Take(length)));
    }).Distinct(StringComparer.Ordinal);

    /// <summary>
    /// Gets the slices selected by the request scope in deterministic model order.
    /// </summary>
    /// <returns>The selected slices.</returns>
    public IReadOnlyList<LocatedSemanticSlice> SelectedSlices() =>
        [.. RenderScopeSelection.Select(Request).Select(located => Slice(located.Slice.Id))];

    /// <summary>
    /// Gets the location of a semantic slice.
    /// </summary>
    /// <param name="slice">The slice identity.</param>
    /// <returns>The located slice.</returns>
    public LocatedSemanticSlice Slice(SemanticId slice) => _slices[slice];

    /// <summary>
    /// Gets the location of the slice declaring an artifact.
    /// </summary>
    /// <param name="artifact">The artifact identity.</param>
    /// <returns>The located slice.</returns>
    public LocatedSemanticSlice DeclaringSlice(SemanticId artifact) =>
        _slices.Values.Single(_ => _.Declares(artifact));

    /// <summary>
    /// Creates a builder for a generated application file, which spells the qualified types it is given by their short
    /// names wherever that provably binds the same and decides the file's using directives.
    /// </summary>
    /// <returns>The builder.</returns>
    internal CSharpCodeBuilder CodeBuilder() => new(GeneratedProjects.Application, GeneratedTypes, Request.Scope.Kind == ArtifactRenderScopeKind.Application) { SourceLines = SourceLines };

    /// <summary>
    /// Creates a builder for a file of the contracts project, which has no scaffold global usings.
    /// </summary>
    /// <returns>The builder.</returns>
    internal CSharpCodeBuilder ContractsBuilder() => new();

    /// <summary>
    /// Creates a builder for a generated specification file.
    /// </summary>
    /// <returns>The builder.</returns>
    internal CSharpCodeBuilder SpecificationBuilder() => new(GeneratedProjects.Specifications, GeneratedTypes, Request.Scope.Kind == ArtifactRenderScopeKind.Application);

    internal SemanticCaptureMemberPlan CaptureMembers(SemanticCapture capture)
    {
        if (!_captureMembers.TryGetValue(capture.Id, out var plan))
        {
            plan = SemanticCaptureMemberPlan.Create(capture, this);
            _captureMembers.Add(capture.Id, plan);
        }
        return plan;
    }

    internal AuthoringMetadataInput.Metadata Docs(SemanticId id) =>
        Documentation?.Entries.GetValueOrDefault(id.ToString()) ?? new(null, null);

    internal SemanticReducerBindingEnvironment ReducerBindings(LocatedSemanticSlice located, SemanticReducer? reducer = null)
    {
        var classic = reducer is null || SelfReduces(reducer.ReadModel) ? null : reducer;
        var key = (located.Slice, classic?.ReadModel);
        if (!_reducerBindings.TryGetValue(key, out var environment))
        {
            environment = SemanticReducerBindingEnvironment.Create(located, this, classic);
            _reducerBindings.Add(key, environment);
        }

        return environment;
    }

    /// <summary>
    /// Gets the generated record name of a command's named response, escaped when it collides with a sibling
    /// declaration, a generated namespace or one of its own fields. The decision spans every slice, so it does not
    /// depend on the selected render scope.
    /// </summary>
    /// <param name="command">The command returning a named response.</param>
    /// <returns>The unqualified C# type name.</returns>
    internal string ResponseType(SemanticCommand command) => _responseTypes.Value[command.Id];

    internal bool RendersEventLocally(SemanticEventContract @event) => !ImportedEvents.ContainsKey(@event.Id) && !EventContracts.ContainsEvent(@event.Id);

    internal bool SelfReduces(SemanticId readModel) => ReducerConvention.SelfReduces(readModel);

    internal string? PinnedObserverId(SemanticId readModel) => ReducerConvention.PinnedObserverId(readModel);

    internal IEnumerable<SemanticReducer> SelfReducers(LocatedSemanticSlice located) =>
        located.Slice.Reducers.Where(reducer => SelfReduces(reducer.ReadModel));

    /// <summary>
    /// Records the specifications admission refused, so the generated-type inventory names the classes of exactly the rendered ones.
    /// </summary>
    /// <param name="refused">The refused specification identities.</param>
    internal void RefuseSpecifications(ImmutableHashSet<SemanticId> refused)
    {
        RefusedSpecifications = refused;
        _admittedGeneratedTypes = new(() =>
        [
            .. _generatedTypes.Value,
            .. SemanticCratisAdmission.GeneratedSpecificationDeclarations(this, SelectedSlices()).Select(type =>
                new GeneratedTypeName(CatalogNames.Qualify(RootNamespace, type.Namespace), type.Name))
        ]);
    }

    /// <summary>Checks the explicitly admitted identity, never a read-model name or query shape.</summary>
    /// <param name="readModelId">The read-model identity.</param>
    /// <returns>Whether it was explicitly marked passive.</returns>
    internal bool IsPassive(SemanticId readModelId) => PassiveReadModels.Contains(readModelId);

    /// <summary>Gets the named sink a read model stores to.</summary>
    /// <param name="readModelId">The read-model identity.</param>
    /// <returns>The sink name, or <see langword="null"/> for the default sink.</returns>
    internal string? SinkOf(SemanticId readModelId) => Sinks.ForReadModel(readModelId);

    // A flat projection the flat rendering cannot take is expressed as the scope that says the same, so one admission and one renderer decide.
    internal void ScopeFlatProjections()
    {
        foreach (var (id, located) in _slices.ToArray())
        {
            if (located.Slice.Projections.IsDefaultOrEmpty)
            {
                continue;
            }

            _slices[id] = located with
            {
                Slice = located.Slice with
                {
                    Projections = [.. located.Slice.Projections.Select(LowerFlatProjection)]
                }
            };
        }

        Projections = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Projections), _ => _.Id, "projection");

        SemanticProjection LowerFlatProjection(SemanticProjection projection)
        {
            if (!ReadModels.TryGetValue(projection.ReadModel, out var readModel) ||
                SemanticCratisAdmission.FlatProjectionRenders(this, projection, readModel) ||
                SemanticFlatProjectionScopes.RenderableScope(projection, readModel, this) is not { } scope)
            {
                return projection;
            }

            if (SemanticCratisAdmission.FlatProjectionUsesEventSource(this, projection, readModel))
            {
                NamePreservingFlatTransitions.AddRange(projection.Transitions);
            }

            return projection with { Transitions = [], Scope = scope };
        }
    }

    // Validation rules the target cannot interpret (Stage#810) deny the enclosing command rather than dropping its contract.
    // Only selected slices are rewritten, so commands outside the render neither warn nor deny.
    internal void DenyUnsupportedValidations(List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var located in SelectedSlices())
        {
            var commands = located.Slice.Commands.ToArray();
            for (var index = 0; index < commands.Length; index++)
            {
                var command = commands[index];
                if (!SemanticDeniedValidations.Denies(command))
                {
                    continue;
                }

                var reason = SemanticDeniedValidations.Reason(command);
                DeniedOperations[command.Id] = reason;
                DeniedValidationFeatures.AddRange(SemanticVersionFeatures.UnknownCommandValidationRules(command));
                var warning = new ArtifactRenderDiagnostic(
                    ArtifactRenderDegradationCodes.UnsupportedConstruct,
                    ArtifactRenderDiagnosticSeverity.Warning,
                    $"Command '{command.Name}' denies every invocation: {reason}.",
                    command.Id);
                diagnostics.Add(warning);
                Degradations.Add(new(warning, "Upgrade the Cratis target to one that renders this validation rule, or replace it with a supported declarative rule."));
                commands[index] = command with { Validations = [.. command.Validations.Where(rule => !SemanticDeniedValidations.IsDenied(rule))] };
            }

            _slices[located.Slice.Id] = located with { Slice = located.Slice with { Commands = [.. commands] } };
        }

        Commands = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Commands), _ => _.Id, "command");
    }

    // Event-context mappings the renderer cannot express (Stage#876) are omitted from a read model nothing decides on, so the rest of the view still renders.
    // Only slices in the requested scope are degraded: a slice that is not rendered must neither warn nor refuse.
    internal void DegradeEventContextMappings(List<ArtifactRenderDiagnostic> diagnostics)
    {
        var selected = SelectedSlices().Select(slice => slice.Slice.Id).ToHashSet();
        foreach (var (id, located) in _slices.ToArray())
        {
            if (!selected.Contains(id))
            {
                continue;
            }

            var projections = located.Slice.Projections.IsDefaultOrEmpty ? [] : located.Slice.Projections.ToArray();
            var readModels = located.Slice.ReadModels;
            var changed = false;
            for (var index = 0; index < projections.Length; index++)
            {
                if (SemanticEventContextDegradation.Strip(projections[index], this) is not { } result)
                {
                    continue;
                }

                var degraded = result.Projection;
                var readModel = ReadModels[degraded.ReadModel];
                var omitted = new List<string>([.. result.EventContextPaths.Select(path => $"$eventContext.{path}"), .. result.OptionalPaths.Select(path => $"{path} through an optional property")]);
                var warning = new ArtifactRenderDiagnostic(
                    ArtifactRenderDegradationCodes.UnsupportedConstruct,
                    ArtifactRenderDiagnosticSeverity.Warning,
                    $"Projection {degraded.Name} maps {string.Join(", ", omitted)}; the mapping is omitted from read model {readModel.Name}.",
                    readModel.Id);
                diagnostics.Add(warning);
                Degradations.Add(new(warning, result.OptionalPaths.IsEmpty
                    ? "Map unsupported event-context values from an event property instead."
                    : "Map unsupported event-context values from an event property, or make the nested properties unconditional rather than reached through an optional property."));
                OmittedEventContextMappings[readModel.Id] = result.EventContextPaths;
                OmittedOptionalMappings[readModel.Id] = result.OptionalPaths;
                projections[index] = degraded;
                changed = true;
                readModels = [.. readModels.Select(model => model.Id == readModel.Id ? result.ReadModel : model)];
            }

            if (changed)
            {
                _slices[id] = located with { Slice = located.Slice with { Projections = [.. projections], ReadModels = readModels } };
            }
        }

        ReadModels = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.ReadModels), _ => _.Id, "read model");
        Projections = IndexIdentities(_slices.Values.SelectMany(_ => _.Slice.Projections), _ => _.Id, "projection");
    }

    internal void DegradeUnsupportedProjections(List<ArtifactRenderDiagnostic> diagnostics)
    {
        var degradation = new SemanticProjectionDegradation(this);
        foreach (var located in SelectedSlices().Where(located => located.Slice.Kind == SemanticSliceKind.StateView))
        {
            var candidates = ProjectionCandidates(located.Slice);
            var stripped = new HashSet<SemanticId>();
            foreach (var (projection, rejection) in candidates)
            {
                if (!degradation.CanStrip(projection, out var specifications)) continue;
                stripped.Add(projection.Id);
                UnimplementedReadModels.Add(projection.ReadModel, rejection);
                foreach (var specification in specifications)
                {
                    SpecificationsUsingUnimplementedReadModels.TryAdd(specification, projection.ReadModel);
                }

                var warning = SemanticProjectionDegradation.Warning(projection, rejection);
                diagnostics.Add(warning.Diagnostic);
                Degradations.Add(warning);
            }

            if (stripped.Count == 0) continue;
            _slices[located.Slice.Id] = located with
            {
                Slice = located.Slice with { Projections = [.. located.Slice.Projections.Where(projection => !stripped.Contains(projection.Id))] }
            };
        }

        Projections = IndexIdentities(_slices.Values.SelectMany(located => located.Slice.Projections), projection => projection.Id, "projection");
    }

    static Dictionary<SemanticId, T> IndexIdentities<T>(IEnumerable<T> declarations, Func<T, SemanticId> identity, string kind)
    {
        var index = new Dictionary<SemanticId, T>();
        foreach (var declaration in declarations)
        {
            var id = identity(declaration);
            if (!index.TryAdd(id, declaration))
            {
                throw UnsupportedSemanticRendering.For($"duplicate {kind} identity", id);
            }
        }
        return index;
    }

    static IReadOnlyList<SemanticFeature> FindFeaturePath(SemanticFeature feature, SemanticId slice)
    {
        if (feature.Slices.Any(_ => _.Id == slice))
        {
            return [feature];
        }

        foreach (var nested in feature.Features)
        {
            var path = FindFeaturePath(nested, slice);
            if (path.Count > 0)
            {
                return [feature, .. path];
            }
        }

        return [];
    }

    (SemanticProjection Projection, ArtifactRenderDiagnostic Rejection)[] ProjectionCandidates(SemanticSlice slice)
    {
        try
        {
            return [.. SemanticCratisAdmission.DegradableProjections(this, slice)];
        }
        catch (Exception exception) when (exception is UnsupportedSemanticRendering or InvalidTypedContext)
        {
            // Normal admission still reports the original refusal for this slice.
            return [];
        }
    }

    void IndexFeature(SemanticModule module, SemanticFeature feature, IReadOnlyList<string> parentPath)
    {
        var featurePath = parentPath.Append(feature.Name).ToArray();

        foreach (var slice in feature.Slices)
        {
            var parents = FindFeaturePath(module, slice.Id);
            _slices.Add(slice.Id, new(module, parents, slice, [.. featurePath, slice.Name]));
        }

        foreach (var nested in feature.Features)
        {
            IndexFeature(module, nested, featurePath);
        }
    }

    IReadOnlyList<SemanticFeature> FindFeaturePath(SemanticModule module, SemanticId slice) =>
        module.Features.Select(feature => FindFeaturePath(feature, slice)).First(_ => _.Count > 0);

    HashSet<SemanticId> FindIdentifierConcepts() =>
        [.. _slices.Values
            .SelectMany(_ => _.Slice.Commands.SelectMany(command => command.Properties)
                .Concat(_.Slice.ReadModels.SelectMany(readModel => readModel.Properties)))
            .Where(_ => _.IsIdentifier && _.Type.Kind == SemanticTypeReferenceKind.Concept)
            .Select(_ => _.Type.Target)
            .Concat(SemanticCaptureIdentitySupport.UsesTypedIdentity(Request.Model.SemanticVersion)
                ? _slices.Values.Where(located => !located.Slice.Captures.IsDefaultOrEmpty)
                    .SelectMany(located => located.Slice.Captures).SelectMany(capture => capture.Appends)
                    .Where(append => append.EventSourceType.Kind == SemanticTypeReferenceKind.Concept)
                    .Select(append => append.EventSourceType.Target)
                : [])];

    // A graph's node and edge records are generated types that graph specifications refer to by their namespace, which is not a catalog one.
    IEnumerable<GeneratedTypeName> GraphTypes() =>
        Application.Graphs.IsDefaultOrEmpty ? [] : Application.Graphs.SelectMany(graph =>
        {
            var @namespace = SemanticGraphNaming.Namespace(this, graph);
            return graph.Nodes.Select(node => new GeneratedTypeName(@namespace, SemanticGraphNaming.NodeRecord(node)))
                .Concat(graph.Edges.Select(edge => new GeneratedTypeName(@namespace, SemanticGraphNaming.EdgeRecord(edge))));
        });

    IEnumerable<GeneratedTypeName> CaptureSourceTypes()
    {
        var sources = _slices.Values.SelectMany(located => located.Slice.Captures)
            .Where(capture => capture.EventsSource is not null)
            .SelectMany(capture => capture.EventsSource!.Events).Distinct();
        foreach (var id in sources)
        {
            var contract = Events[id];
            yield return new(
                SliceNaming.Namespace(RootNamespace, DeclaringSlice(id).Path),
                SemanticCaptureIdentifier.Decode(Identifiers.ToPascalCase(contract.Name)));
        }
    }

    Dictionary<SemanticId, string> ResolveResponseTypes()
    {
        var declared = _generatedTypeSeed.Value.Select(type => $"{type.Namespace}.{type.Name}").ToHashSet(StringComparer.Ordinal);
        var namespaces = NamespacePaths.ToHashSet(StringComparer.Ordinal);
        var names = new Dictionary<SemanticId, string>();
        foreach (var located in _slices.Values)
        {
            var ns = SliceNaming.Namespace(RootNamespace, located.Path);
            foreach (var command in located.Slice.Commands)
            {
                if (command.Response is not SemanticRecordCommandResponse response) continue;
                names[command.Id] = GeneratedPascalCase.ResponseType(command.Name, response.Fields.Select(field => field.Name), name =>
                    declared.Contains($"{ns}.{name}") || namespaces.Contains($"{ns}.{name}"));
            }
        }

        return names;
    }
}
