// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Lifecycles;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Describes how an executable Screenplay semantic member is handled by the Cratis planner.
/// </summary>
internal enum SemanticSurfaceDispositionKind
{
    Rendered,
    Rejected,
    Ignored
}

/// <summary>
/// Records one audited disposition and its diagnostic or rationale.
/// </summary>
/// <param name="Kind">The classification of the member.</param>
/// <param name="Detail">The rejection code or reason for ignoring the member.</param>
internal sealed record SemanticSurfaceDisposition(SemanticSurfaceDispositionKind Kind, string Detail = "");

/// <summary>
/// Inventories the executable semantic surface audited against Screenplay 4.241.0; exact ESM v1–v30 and v32 pairs are admitted, but evolved events require migration rendering
/// and each v5–v10 construct Stage does not render yet refuses the model with its own diagnostic.
/// A rejected member names the admission diagnostic that blocks its unsupported shape.
/// </summary>
internal static class SemanticSurfaceLedger
{
    /// <summary>
    /// Gets the dispositions keyed by TypeName.MemberName.
    /// </summary>
    public static IReadOnlyDictionary<string, SemanticSurfaceDisposition> Entries { get; } = Build();

    /// <summary>
    /// Gets source-only metadata handled by the Scene bridge, outside the executable model and its dependency index.
    /// </summary>
    public static IReadOnlyDictionary<string, SemanticSurfaceDisposition> RetainedSyntaxEntries { get; } =
        new Dictionary<string, SemanticSurfaceDisposition>(StringComparer.Ordinal)
        {
            ["ScreenActionSyntax.Presentation"] = new(
                SemanticSurfaceDispositionKind.Ignored,
                "Presentation is retained-source UI metadata passed through the Screenplay-to-Scene bridge; it changes no backend behavior.")
        };

    /// <summary>
    /// Gets the query shape matrix. Snapshot and live optional lookups require an identifier key; snapshot and live collections may be keyed or unkeyed.
    /// Other cardinality/delivery/key combinations fail STAGE-ESM-010 before rendering.
    /// </summary>
    public static IReadOnlyDictionary<(SemanticQueryCardinality Cardinality, SemanticQueryDelivery Delivery, bool Keyed), SemanticSurfaceDisposition> QueryShapes { get; } =
        (from cardinality in Enum.GetValues<SemanticQueryCardinality>()
         from delivery in Enum.GetValues<SemanticQueryDelivery>()
         from keyed in new[] { false, true }
         select (Cardinality: cardinality, Delivery: delivery, Keyed: keyed))
        .ToDictionary(shape => shape, shape =>
            (shape.Cardinality == SemanticQueryCardinality.ZeroOrOne && shape.Delivery is SemanticQueryDelivery.Snapshot or SemanticQueryDelivery.Live && shape.Keyed) ||
            (shape.Cardinality == SemanticQueryCardinality.Many && shape.Delivery is SemanticQueryDelivery.Snapshot or SemanticQueryDelivery.Live)
                ? new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Rendered)
                : new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Rejected, "STAGE-ESM-010"));

    /// <summary>
    /// Gets reaction side-effect combinations. One trigger can return events and commands together;
    /// refusal-branch productions and cross-trigger scheduling have separate admission checks.
    /// </summary>
    public static IReadOnlyDictionary<(bool Produces, bool Invokes), SemanticSurfaceDisposition> ReactionSideEffectShapes { get; } =
        (from produces in new[] { false, true }
         from invokes in new[] { false, true }
         select (Produces: produces, Invokes: invokes))
        .ToDictionary(shape => shape, _ => new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Rendered));

    /// <summary>
    /// Gets the default Scene disposition for list queries. Composition has no diagnostic channel;
    /// only optional snapshot lookups have a default query input form, not collection results.
    /// </summary>
    public static SemanticSurfaceDisposition DefaultSceneListQueries { get; } = new(
        SemanticSurfaceDispositionKind.Ignored,
        "Default Scene omits keyed and unkeyed list queries; collection result composition is not supported.");

    static Dictionary<string, SemanticSurfaceDisposition> Build()
    {
        var entries = new Dictionary<string, SemanticSurfaceDisposition>(StringComparer.Ordinal);
        var rendered = new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Rendered);
        SemanticSurfaceDisposition rejected(string code) => new(SemanticSurfaceDispositionKind.Rejected, code);
        SemanticSurfaceDisposition ignored(string reason) => new(SemanticSurfaceDispositionKind.Ignored, reason);

        // Model envelope, identities and application structure. Identifiers locate contracts and scopes;
        // the revision is a semantic input fingerprint, not generated source.
        Add(entries, "ExecutableSemanticModel", rendered, "Application LanguageVersion SemanticVersion");
        Add(entries, "ExecutableSemanticModel", ignored("Canonical input fingerprint; the plan has its own fingerprint."), "Revision");
        Add(entries, "ExecutableSemanticModel", ignored("Compiler-owned deprecation warnings (PLAY0445), not executable projection behavior."), "DeprecationDiagnostics");
        Add(entries, "LanguageVersion", rendered, "Major Minor");
        Add(entries, "SemanticVersion", rendered, "Major Minor");
        Add(entries, "SemanticRevision", ignored("Canonical model revision, not an application artifact."), "IsSet");
        Add(entries, "SemanticId", ignored("Identity validity is guaranteed by Screenplay; identity indexes references rather than source members."), "IsSet");
        Add(entries, "EventContractId", ignored("Stable contract identity is already validated by Screenplay; the generated event uses its name."), "IsSet");
        Add(entries, "EventContractRevision", ignored("Revision validity and lineage ordering are guaranteed by Screenplay."), "IsValid");
        Add(entries, "EventContractRevision", ignored("Revision values are carried for admission; evolved events fail STAGE-ESM-026, not generation registration."), "Value");
        Add(entries, "SemanticApplication", rendered, "Concepts Id Modules Name Types Policies EventSources");

        // Screenplay 5.3.1 exposes clock operands and calendar/time-zone metadata in newer ESM pairs.
        // Keep these members gated: SemanticCommandClockAdmission removes only audited fixed-calendar command shapes,
        // including now, today/date-of, scalar Date/DateTime property validations, and command mapping sources (#1286). Configurable/context calendars,
        // concept rules, reaction-where clocks and unknown positions still refuse (Cratis/Stage#1043).
        var clock = rejected("STAGE-ESM-016");
        Add(entries, "SemanticApplication", clock, "TimeZone ContextMembers");

        // ESM v37.1 lets a read model declare the order of its properties. Stage orders them canonically and does not audit the declared order yet.
        Add(entries, "SemanticReadModel", clock, "PropertyOrder");
        Add(entries, "SemanticTimeZone", clock, "Configurable Id");
        Add(entries, "SemanticCommand", clock, "Calendar");
        Add(entries, "SemanticCommandCalendar", clock, "ContextMember TimeZone");

        // ESM v53 provided values: a value a model adds to $context, resolved once per request by the Choreography context value
        // engine (Cratis/Stage#1116). A query source reads one keyed snapshot query by one $context path; STAGE-ESM-075 to 078 refuse the rest.
        Add(entries, "SemanticApplication", rendered, "Provides");
        Add(entries, "SemanticModule", rendered, "Provides");
        Add(entries, "SemanticFeature", rendered, "Provides");
        Add(entries, "SemanticSlice", rendered, "Provides");
        Add(entries, "SemanticProvidedValue", rendered, "Name Source Type ReadModel Optional Collection");
        Add(entries, "SemanticProvideSource", rendered, "$type");
        Add(entries, "SemanticHostProvideSource", rendered, "$type");
        Add(entries, "SemanticCodeProvideSource", rendered, "Implementation");
        Add(entries, "SemanticQueryProvideSource", rendered, "Query By");
        Add(entries, "SemanticValueProvideSource", rendered, "Value");
        Add(entries, "SemanticContextOperand", rendered, "Path Value");

        // ESM v53 audiences, availability blocks and available gates render as Choreography gates evaluated by Arc before authorize (Cratis/Stage#1117).
        // Screens publish exact-name marker parts for client navigation and route admission.
        Add(entries, "SemanticApplication", rendered, "Audiences Availabilities");

        // ESM v74 rehearsals render as Arc rehearsal registrations with their preset (Cratis/Stage#1368). The rehearsal values of system
        // settings (SemanticSystemSetting.Rehearsal) are carried by SemanticCompilation.SystemConfigurations through RehearsalsInput, not
        // portable ESM, and render as rehearsal-scoped configuration bindings that fall back to the production value.
        Add(entries, "SemanticApplication", rendered, "Rehearsals");
        Add(entries, "SemanticRehearsal", rendered, "Description Grants Name Suspends");

        // ESM v77 rehearsal access renders into the same registration (Cratis/Stage#1393): the availability gates as engine expressions
        // a caller passes to select the rehearsal, the policy as the generated Arc authorization policy, and the overrides as the
        // permission with its own gates and policy.
        Add(entries, "SemanticRehearsal", rendered, "Availability Overrides Policy");
        Add(entries, "SemanticRehearsalOverrides", rendered, "Availability Permission Policy");
        Add(entries, "SemanticAvailabilityOverridePermission", rendered, "Narrow Widen");

        // ESM v78 role declarations render as Arc [assembly: DeclareRole] declarations, so the application's authorization manifest
        // lists every role the model declares with its description, the roles it carries and whether only the operator may assign it.
        Add(entries, "SemanticApplication", rendered, "Roles");
        Add(entries, "SemanticRole", rendered, "Carries Description Name OperatorOnly");

        // ESM v80 group declarations list the groups an application names; a group policy condition renders as a match of the caller's
        // "groups" claim against the exact group name, like any literal claim condition. The declaration's description is documentation.
        Add(entries, "SemanticApplication", rendered, "Groups");
        Add(entries, "SemanticGroup", rendered, "Name Description");
        Add(entries, "SemanticGroupCondition", rendered, "Group");

        // ESM v81: declarations are carried, not rendered. Shared admission lifts only non-role claim reads in command event mappings.
        var identityNotResolved = ignored("Caller identity details are declarations, not a rendered identity provider.");
        Add(entries, "SemanticApplication", identityNotResolved, "Identity");
        Add(entries, "SemanticIdentity", identityNotResolved, "Description Details");
        Add(entries, "SemanticIdentityDetail", identityNotResolved, "Name Type Source");
        Add(entries, "SemanticIdentitySource", identityNotResolved, "$type");
        Add(entries, "SemanticClaimIdentitySource", identityNotResolved, "Claim");
        Add(entries, "SemanticQueryIdentitySource", identityNotResolved, "Query By");
        Add(entries, "SemanticCodeIdentitySource", identityNotResolved, "RequirementId");
        Add(entries, "SemanticTypeReferenceKind", identityNotResolved, "IdentityReadModel");
        Add(entries, "SemanticExpressionKind", clock, "IdentityDetail");
        Add(entries, "SemanticIdentityDetailExpression", clock, "Detail Type");

        Add(entries, "SemanticModule", rendered, "Available");
        Add(entries, "SemanticFeature", rendered, "Available");
        Add(entries, "SemanticSlice", rendered, "Available");
        Add(entries, "SemanticCommand", rendered, "Available");
        Add(entries, "SemanticKeyedQuery", rendered, "Available");
        Add(entries, "SemanticScreen", rendered, "Available");
        Add(entries, "SemanticScreenAction", rendered, "Available");
        Add(entries, "SemanticScreenData", rendered, "Available");
        Add(entries, "SemanticAudienceRequirement", rendered, "Negated");
        Add(entries, "SemanticAudience", rendered, "Name");
        Add(entries, "SemanticAvailability", rendered, "Name Requirements");
        Add(entries, "SemanticAvailabilityRequirement", rendered, "$type");
        Add(entries, "SemanticAudienceRequirement", rendered, "Audience");
        Add(entries, "SemanticConditionRequirement", rendered, "Condition");
        Add(entries, "SemanticAvailabilityCondition", rendered, "$type");
        Add(entries, "SemanticAvailabilityReference", rendered, "Availability");
        Add(entries, "SemanticAvailabilityComparison", rendered, "Path Operator Operand");
        Add(entries, "SemanticLogicalAvailability", rendered, "Left Operator Right");
        Add(entries, "SemanticLogicalAvailabilityCondition", rendered, "Left Operator Right");
        Add(entries, "SemanticClockOperand", clock, "Amount DateOf Kind Unit AmountFrom");
        Add(entries, "SemanticClockAmountReference", clock, "Property Read");
        Add(entries, "SemanticClockKind", clock, "Now Today");
        Add(entries, "SemanticClockUnit", clock, "Day Hour Minute");
        Add(entries, "SemanticClockExpression", clock, "Operand Type");
        Add(entries, "SemanticExpressionKind", clock, "Clock");
        Add(entries, "SemanticConditionOperand", clock, "Clock DateOf");
        Add(entries, "SemanticConditionOperand", rendered, "Arithmetic");
        Add(entries, "SemanticArithmeticTerm", rendered, "Sign Operand");
        Add(entries, "SemanticValidationRule", clock, "ClockOperand");
        Add(entries, "SemanticSpecification", clock, "GivenTimeZone");

        // ESM v38 graphs. Each construct renders as Chronicle's model-bound graph records and specifications; the shapes the model-bound API
        // and the whole of a graph is refused with STAGE-ESM-063 when the pinned Chronicle client predates the graph API (before 19.129.0).
        // and the whole of a graph is refused with STAGE-ESM-063 while the pinned Chronicle client has no graph API.
        Add(entries, "SemanticApplication", rendered, "Graphs GraphProjections GraphSpecifications");

        // ESM v40: queries that read a graph, and the event-time clock and query expectations of graph specifications. The sandbox runs
        // them against Neo4j; the renderer does not render a graph query yet and refuses it with STAGE-ESM-068.
        var graphQuery = rejected("STAGE-ESM-068");
        Add(entries, "SemanticApplication", graphQuery, "GraphQueries");
        Add(entries, "SemanticGraphQuery", graphQuery, "Name Graph ReadModel Cardinality Delivery Arguments Matches Conditions Returns Authorization Id DeclaringSlice");
        Add(entries, "SemanticGraphQueryArgument", graphQuery, "Name Type IsKey");
        Add(entries, "SemanticGraphMatch", graphQuery, "IsOptional Start Hops");
        Add(entries, "SemanticGraphPatternNode", graphQuery, "Alias Label");
        Add(entries, "SemanticGraphHop", graphQuery, "Alias Type Outgoing Node");
        Add(entries, "SemanticGraphCondition", graphQuery, "Alias Property Argument Literal");
        Add(entries, "SemanticGraphReturn", graphQuery, "Property Alias Source");

        // ESM v54: a graph query that collects nested rows along an edge from its root. The sandbox reads it as a Chronicle graph view
        // through Arc's graph session; the renderer refuses it like every graph query, with STAGE-ESM-068.
        Add(entries, "SemanticGraphQuery", graphQuery, "Collects");
        Add(entries, "SemanticGraphCollect", graphQuery, "Property From Hop Cardinality Row Members");
        Add(entries, "SemanticGraphCollectMember", graphQuery, "Property Kind Source");
        Add(entries, "SemanticGraphCollectCardinality", graphQuery, "Many One");
        Add(entries, "SemanticGraphCollectMemberKind", graphQuery, "Property EdgeProperty");
        Add(entries, "SemanticGraphSpecification", graphQuery, "ThenQueries Clock");
        Add(entries, "SemanticGraphQueryExpectation", graphQuery, "Query Exactly Arguments Rows");
        Add(entries, "SemanticGraphRow", graphQuery, "Values");
        Add(entries, "SemanticGraph", rendered, "Name Nodes Edges");
        Add(entries, "SemanticGraphNode", rendered, "Label Properties");
        Add(entries, "SemanticGraphEdge", rendered, "Type Source Target Properties IdentifiedBy");
        Add(entries, "SemanticGraphProperty", rendered, "Name Type IsKey");
        Add(entries, "SemanticGraphProjection", rendered, "Name Graph Nodes Edges DeclaringSlice");
        Add(entries, "SemanticGraphElementHandlers", rendered, "Name Handlers");
        Add(entries, "SemanticGraphHandler", rendered, "Event Mappings Key Source Target Identity ForEach Removes Detach");
        Add(entries, "SemanticGraphMapping", rendered, "Property Operation Source Factor");
        Add(entries, "SemanticGraphSpecification", rendered, "Owner Name Given GivenGraphs WhenAppended ThenGraphs");
        Add(entries, "SemanticGraphStep", rendered, "Graph Elements");
        Add(entries, "SemanticGraphElementStep", rendered, "IsNode Absent Name Key Values Target Identity");
        Add(entries, "SemanticGraphPropertyValue", rendered, "Property Value");

        // Atomic batches use the existing event collection return. Multiple same-event production triggers
        // and routed productions retain STAGE-ESM-043 because their batch boundaries cannot be preserved: a Chronicle reactor
        // returns one append batch, and ordered per-trigger batches that are not duplicated on redelivery need Cratis/Chronicle#5248.
        Add(entries, "SemanticApplication", rendered, "ReactionProductionMode");
        Add(entries, "SemanticReactionProductionMode", rendered, "Atomic");
        Add(entries, "SemanticModule", rendered, "Features Id Name");
        Add(entries, "SemanticFeature", rendered, "Features Id Name Slices");
        Add(entries, "SemanticSlice", rendered, "Commands Constraints Events Id Kind Name Projections Queries ReadModels Specifications Reducers Reactions");
        Add(entries, "SemanticReducer", rendered, "Name ReadModel Transitions Key InitialState Result");
        Add(entries, "SemanticReducerTransition", rendered, "EventContract RequirementId");
        Add(entries, "SemanticReducerKey", rendered, "EventSourceId");
        Add(entries, "SemanticReducerResult", rendered, "StateOrDelete");
        Add(entries, "SemanticSliceKind", rendered, "StateChange StateView Automation");
        Add(entries, "SemanticSliceKind", rejected("STAGE-ESM-001"), "Unknown");

        // Types, declarations and validation. Properties carry type and identifier semantics into
        // generated records, event destinations, projection keys and specification values.
        Add(entries, "SemanticConcept", rendered, "Id Name Primitive Validations Values Numbers Compliance Generation");
        Add(entries, "SemanticGeneration", rendered, "Kind Prefix Case Size Alphabet Count Encoding");

        Add(entries, "SemanticGeneration", rendered, "Pattern Checksum Minimum Maximum");

        // Rule generation emits the verified body through the Fundamentals context factory.
        Add(entries, "SemanticGeneration", rendered, "RequirementId");
        Add(entries, "SemanticConceptCompliance", rendered, "Personal Secret");
        Add(entries, "SemanticSecret", rendered, "Scope");
        Add(entries, "SemanticPersonalData", ignored("GDPR qualifiers only travel via [ComplianceDetails] on the syntax renderer (#259)."), "Special Criminal");
        Add(entries, "SemanticCompositeType", rendered, "Id Name Properties");
        Add(entries, "SemanticProperty", rendered, "Id IsIdentifier Name Type IsGenerated");
        Add(entries, "SemanticTypeReference", rendered, "IsCollection IsOptional Kind Primitive Target");
        Add(entries, "SemanticTypeReferenceKind", rendered, "Primitive Concept CompositeType");
        Add(entries, "SemanticTypeReferenceKind", rejected("STAGE-ESM-003"), "Unknown");
        Add(entries, "SemanticPrimitiveType", rendered, "Uuid Text WholeNumber DecimalNumber Boolean Date DateTime");
        Add(entries, "SemanticPrimitiveType", rejected("STAGE-ESM-002"), "Unknown");
        Add(entries, "SemanticPrimitiveType", rejected("STAGE-ESM-016"), "Time");

        // Message includes localized $strings keys only with a validated catalog; missing default keys block as STAGE-ESM-018.
        Add(entries, "SemanticValidationRule", rendered, "Kind Message Property Severity Operand");
        Add(entries, "SemanticValidationRule", rendered, "Name RequirementId");
        Add(entries, "SemanticValidationRuleKind", rendered, "NotEmpty Maximum Minimum Equal NotEqual GreaterThan GreaterThanOrEqual LessThan LessThanOrEqual Length AllGreaterThan AllGreaterThanOrEqual Matches Checksum Contains NotContains StartsWith EndsWith RulePredicate CodeValidation DecimalPlaces");

        // Unknown concept rules still refuse; unknown command rules degrade by denying the enclosing operation.
        Add(entries, "SemanticValidationRuleKind", rejected("STAGE-ESM-005"), "Unknown");
        Add(entries, "SemanticValidationSeverity", rendered, "Error Information Warning");

        // State change: one or more commands with mapped events and portable When conditions in declaration order. Tags preserve
        // contract-then-production order; duplicate tags fail admission because Chronicle deduplicates.
        // Requirements use the same catalog-backed message resolution as property and concept validation.
        Add(entries, "SemanticCommand", rendered, "Id Name Properties Validations Produces Destination Requirements Authorization");
        Add(entries, "SemanticCommand", rendered, "Route");
        Add(entries, "SemanticCommand", rejected(SemanticVersionFeatures.PendingCommandHandler), "Handler");
        Add(entries, "SemanticCommandHandler", rendered, "RequirementId ResultVersion PossibleEvents");
        Add(entries, "SemanticCommand", rendered, "CodeValidations");
        Add(entries, "SemanticCodeValidation", rendered, "RequirementId");
        Add(entries, "SemanticCommandRoute", rendered, "Source Stream StreamId StreamIdParts");
        Add(entries, "SemanticCommandRoutePart", rendered, "Part Value");
        Add(entries, "SemanticEventSource", rendered, "Id IdentifierType Name SourceKind Streams");
        Add(entries, "SemanticEventStream", rendered, "Id Name StreamIdParts StreamIdType StreamKind");

        // ESM v89 stores a fixed text in front of every id of a stream, which Stage neither stores nor reads yet (Cratis/Stage#1564). Later pairs carry
        // the member too, so it is refused here as well as by version: ignoring it would put events in the wrong stream.
        Add(entries, "SemanticEventStream", rejected("STAGE-ESM-016"), "StreamIdPrefix");
        Add(entries, "SemanticStreamIdPart", rendered, "Name Type");

        // The render request now carries compiler requirements and resolved bodies by requirement id.
        // Their content hashes are checked before rendering. Pure reducer transitions and whole opaque policies are
        // admitted through the closed-compilation pure gate. Validation bodies admit declared-value conversions and
        // audited pure members (ESM-022 otherwise). Receipt-time Occurred requires a given clock in generated specs;
        // Tenant and CausedBy come from Arc's validation operation snapshot; generated command specs needing them are omitted.
        Add(entries, "SemanticImplementationRequirement", ignored("Compiler metadata is supplied with the request and content hashes are verified; opaque owning behavior still fails admission."), "Role Owner Member Language File ContentHash Source RequirementId ContextVersion ResultVersion RequiredCapability AttachmentResolution BodySpan BodyLines");
        Add(entries, "SemanticImplementationRequirement", rendered, "QueryShape");
        Add(entries, "SemanticImplementationRequirement", rejected(SemanticVersionFeatures.PendingCommandHandler), "Hints IsProvisional IsAmbiguous");
        Add(entries, "SemanticAttachmentResolution", ignored("Resolved and unresolved attachments retain whole-envelope verification (STAGE-ESM-020)."), "Resolved UnresolvedFile");
        Add(entries, "SemanticAttachmentResolution", rejected(SemanticVersionFeatures.PendingCommandHandler), "Pending");
        Add(entries, "SemanticExecutionCapability", rejected(SemanticVersionFeatures.PendingCommandHandler), "ImplementationBody");
        Add(entries, "SemanticProducedEvent", rendered, "Destination EventContract Mappings Tags When");
        Add(entries, "SemanticProducedEvent", rejected("STAGE-ESM-006"), "Condition");
        Add(entries, "SemanticEventContract", rendered, "Id Name StoredName Properties Tags");
        Add(entries, "SemanticEventContract", ignored("Carried revision selects admission: initial events render unchanged; evolved revisions fail STAGE-ESM-026 until event migrations can render."), "Revision");
        Add(entries, "SemanticEventContract", ignored("The initial event revision's stable contract identity is owned by Screenplay, not emitted by the first renderer."), "ContractId");

        // ESM v4 lineage is carried, not emitted. Selected evolved events and dependencies
        // fail STAGE-ESM-026; historical typed-context references still fail STAGE-ESM-025.
        Add(entries, "SemanticEventContract", ignored("Lineage metadata is carried in the input; no migration or predecessor artifact is emitted."), "Predecessor");
        Add(entries, "SemanticEventContract", ignored("Prior schemas are carried for historical-reference admission (STAGE-ESM-025), never emitted as current events."), "PriorRevisions");
        Add(entries, "SemanticEventRevision", ignored("Historical lineage metadata is carried, not rendered; historical consumption fails STAGE-ESM-025."), "Predecessor Revision");
        Add(entries, "SemanticEventRevision", ignored("Historical property identities detect refused shape references (STAGE-ESM-025); no historical record is emitted."), "Properties");
        Add(entries, "SemanticEventRevision", ignored("Historical tags are carried but never appended with the current generation."), "Tags");
        Add(entries, "SemanticPropertyMapping", rendered, "Source TargetProperty");
        Add(entries, "SemanticStateChangeDestination", rendered, "Type Value");
        Add(entries, "SemanticResolvedExpression", rendered, "Root Source Target");
        Add(entries, "SemanticExpression", rendered, "Kind");
        Add(entries, "SemanticExpressionKind", rendered, "Resolved Refusal OneOf");
        Add(entries, "SemanticRefusalExpression", rendered, "Member Type");
        Add(entries, "SemanticExpressionKind", rejected("STAGE-ESM-006"), "Unknown Value EventContext");
        Add(entries, "SemanticExpressionRootKind", rendered, "Command Event");
        Add(entries, "SemanticExpressionRootKind", rejected("STAGE-ESM-006"), "Unknown");
        Add(entries, "SemanticExpressionSourceKind", rendered, "Property");
        Add(entries, "SemanticExpressionSourceKind", rejected("STAGE-ESM-006"), "Unknown");
        Add(entries, "SemanticEventContextExpression", rendered, "Type Value");
        Add(entries, "SemanticEventContextValueKind", rendered, "Occurred EventSourceIdentity");
        Add(entries, "SemanticEventContextValueKind", rejected("STAGE-ESM-013"), "Unknown CausedBySubject CausedByName CausedByUserName");
        Add(entries, "SemanticValueExpression", rejected("STAGE-ESM-006"), "Value");

        // State view: an optional snapshot lookup by identifier or a snapshot/live collection (keyed by one `by` or unkeyed).
        // Query arguments retain concept types, including nested members and collection elements, for Arc validation.
        // QueryShapes records the cross-product rather than treating an enum value as universally supported.
        // Passivity is carried by SemanticCompilation.PassiveReadModels through PassiveReadModelsInput,
        // not portable ESM; the attribute and fluent projection flag are rendered for #208.
        // Named sinks are carried by SemanticCompilation.Sinks, ReadModelSinks and GraphSinks through SinksInput, not portable ESM;
        // [Sink] is rendered on read models and graph records, and a query over a read model in a named sink renders: Arc reads it from the sink's server.
        Add(entries, "SemanticReadModel", rendered, "Id Name Properties");
        Add(entries, "SemanticProjection", rendered, "Id Name ReadModel Transitions");
        Add(entries, "SemanticProjection", rendered, "Scope");
        Add(entries, "SemanticProjectionTransition", rendered, "AffectedInstance EventContract Mappings");
        Add(entries, "SemanticAffectedInstance", rendered, "Cardinality Key");
        Add(entries, "AffectedInstanceCardinality", rendered, "One");
        Add(entries, "AffectedInstanceCardinality", rejected("STAGE-ESM-009"), "Unknown Many ZeroOrOne");
        Add(entries, "SemanticKeyedQuery", rendered, "Argument Cardinality Delivery Id KeyProperty Name ReadModel Authorization Filters");

        // ESM v27 single-instance lookups by key parts need Chronicle to find one instance by a composite key (Chronicle#4265).
        Add(entries, "SemanticKeyedQuery", rejected(SemanticVersionFeatures.KeyPartsLookup), "KeyParts");
        Add(entries, "SemanticQueryKeyPart", rejected(SemanticVersionFeatures.KeyPartsLookup), "Id Name Type KeyProperty");
        Add(entries, "SemanticQueryFilter", rendered, "Id Name Type Property Match");
        Add(entries, "SemanticQueryFilterValue", rendered, "Filter Value");

        // Query tones (ESM v63) render as two nullable read-model members that the generated query fills; SemanticQueryToneRendering refuses (STAGE-ESM-016) a query
        // or condition it cannot render (Cratis/Stage#1283).
        // The Stage table does not bind the tone yet, so the screen shows the words without the tint.
        Add(entries, "SemanticKeyedQuery", rendered, "Tones");
        Add(entries, "SemanticKeyedQuery", rendered, "Where Calendar");
        Add(entries, "SemanticQueryTone", rendered, "Cases Field Otherwise ToneField");
        Add(entries, "SemanticQueryToneCase", rendered, "Condition Outcome");
        Add(entries, "SemanticQueryToneOutcome", rendered, "Label Tone");

        AddCallerSourcedQueryMembers(entries, rendered, graphQuery);
        Add(entries, "SemanticQueryCardinality", rendered, "ZeroOrOne Many");
        Add(entries, "SemanticQueryCardinality", rejected("STAGE-ESM-010"), "Unknown One");
        Add(entries, "SemanticQueryDelivery", rendered, "Snapshot Live");
        Add(entries, "SemanticQueryDelivery", rejected("STAGE-ESM-010"), "Unknown");

        // Supported scoped blocks render; conflicting roles and nested from without a matching root
        // from and identical key fail STAGE-ESM-017. Composite type keys remain rejected; read models with several key parts render through parts keys, but Stage
        // cannot issue single-instance lookups by key parts (Chronicle#4265). Safe scalar all literals render
        // natively through FromAll.ToValue, including unrelated event types/sources. Root every literals at
        // join levels render through FromEvery.ToValue and preserve original from mappings for join backfill.
        // Join-free every literals still lower to from Set mappings; prefix overlaps and non-Set collisions
        // remain refused. Clear in every/all, empty all, unsafe fluent text and expression-like event-property
        // names (including derived functions), unsafe read-model paths and camel-case collisions, and
        // unvalidated $eventSourceId targets fail STAGE-ESM-017. Every-with-join at child/nested levels and
        // IncludeChildren remain unverified by Stage and refused; Screenplay rejects synthetic null Sets.
        // Child join removal across parents and nested clear/recreation render on Chronicle 19.32.0;
        // differential and MongoDB probes cover both sequences. Root join removal remains blocked by
        // Chronicle#4263 and Screenplay#563. Joins inside root-level nested objects render as nested joins, except on the
        // nested key (id), which Chronicle backfills and the reference does not. Joins inside nested under children, children
        // inside nested and join removals inside nested remain unsupported. Nested clear requires
        // a matching root from and identical key. Root joins also admit required, type-matched event-property keys;
        // later root events after a differently keyed join are refused (https://github.com/Cratis/Chronicle/issues/5439).
        Add(entries, "SemanticProjectionScope", rendered, "Children From Joins Every JoinRemovals Nested Removals");
        Add(entries, "SemanticProjectionChildren", rendered, "IdentifiedBy Property Scope");
        Add(entries, "SemanticProjectionCompositeKey", rejected("STAGE-ESM-017"), "Parts Type");
        Add(entries, "SemanticProjectionEventContextValue", rejected("STAGE-ESM-017"), "Path");
        Add(entries, "SemanticProjectionEventProperty", rendered, "Path");
        Add(entries, "SemanticProjectionEvery", rendered, "IncludeChildren Mappings SubscribesToAllEvents");
        Add(entries, "SemanticProjectionFrom", rendered, "EventContract Key Mappings ParentKey");

        // ESM v82 update-only root From renders natively. The feature gate (STAGE-ESM-093) refuses child/nested From,
        // parent keys and events shared with Join or RemovedWithJoin. UpdateOnly on FromDerivatives, FromEventProperty
        // or a graph projection has no representation in Screenplay 7.57.0.
        Add(entries, "SemanticProjectionFrom", rendered, "UpdateOnly");
        Add(entries, "SemanticProjectionJoin", rendered, "EventContract Key Mappings On");
        Add(entries, "SemanticProjectionJoinRemoval", rendered, "EventContract Key");
        Add(entries, "SemanticProjectionKey", rendered, "Kind");
        Add(entries, "SemanticProjectionKeyKind", rendered, "Value");
        Add(entries, "SemanticProjectionKeyKind", rejected("STAGE-ESM-017"), "Unknown Composite");

        // ESM v27 read models with several key parts render a key record, an Id property of it, and Chronicle's UsingCompositeKey
        // projection keys, for scoped from and remove-with blocks; any other composite shape fails STAGE-ESM-048.
        Add(entries, "SemanticProjectionKeyKind", rendered, "Parts");
        Add(entries, "SemanticProjectionPartsKey", rendered, "Parts");
        Add(entries, "SemanticProjectionKeyPart", rendered, "Property Value");
        Add(entries, "SemanticProjectionLiteral", rendered, "Value");
        Add(entries, "SemanticProjectionMapping", rendered, "Operation Source Target");

        // ESM v29: add/subtract by a product of two event values. Chronicle's projection engine adds one event property, so the renderer refuses it.
        Add(entries, "SemanticProjectionMapping", rejected(SemanticVersionFeatures.ProjectionProducts), "Factor");
        Add(entries, "SemanticProjectionNested", rendered, "Property Scope");
        Add(entries, "SemanticProjectionOperation", rendered, "Set Add Subtract Increment Decrement Clear");
        Add(entries, "SemanticProjectionOperation", rejected("STAGE-ESM-017"), "Unknown");
        Add(entries, "SemanticProjectionRemoval", rendered, "EventContract Key ParentKey");
        Add(entries, "SemanticProjectionTemplate", rendered, "Parts");
        Add(entries, "SemanticProjectionTemplatePart", rendered, "Text Value");
        Add(entries, "SemanticProjectionValue", rendered, "Kind");
        Add(entries, "SemanticProjectionValueKey", rendered, "Value");
        Add(entries, "SemanticProjectionValueKind", rendered, "EventProperty EventSourceIdentity Literal Template");
        Add(entries, "SemanticProjectionValueKind", rejected("STAGE-ESM-017"), "Unknown EventContext");

        // Specifications render command actions with exact scalar fixtures and supported outcomes.
        // Scoped read-model/query expectations replay every produced event in production order;
        // incomplete or ambiguous unordered duplicate replay fails STAGE-ESM-011. Unordered event
        // assertions compare the produced stream even when the expected fact omits its source.
        // ESM v18 query-only validation errors and empty results execute through Arc QueryScenario; application views still require a projection or reducer.
        // Protected query results and query-only denials execute through Arc QueryScenario with fixture principals;
        // live collections render as Observe subjects and snapshots as Task collection reads; protected collection success
        // specifications use QueryScenario's default Chronicle observations. Live single-result queries remain rejected by STAGE-ESM-010. Given events that violate an admitted constraint
        // fail STAGE-ESM-011 before log seeding. An unauthenticated caller fixture with roles or claims
        // also fails STAGE-ESM-011 before rendering: Arc supplies an empty guest principal.
        Add(entries, "SemanticSpecification", rendered, "Id Name GivenEvents GivenReadModels GivenCaller ThenEvents ThenEventsInAnyOrder ThenReadModels ThenQueries ThenErrors ThenDenied When");

        // Keyed projection absence checks ReadModelScenario.Instances. Non-scalar keys retain STAGE-ESM-027;
        // fixtures or replay outside the admitted projection scenario retain specification-level STAGE-ESM-011.
        Add(entries, "SemanticSpecification", rendered, "ThenAbsentReadModels");
        Add(entries, "SemanticSpecificationAbsentReadModel", rendered, "Key ReadModel");
        AddSpecificationOccurrenceMembers(entries, rendered);
        Add(entries, "SemanticSpecificationCommand", rendered, "Command Values EventSource");
        Add(entries, "SemanticSpecificationAppend", rendered, "EventContract EventSource Values Route");
        Add(entries, "SemanticSpecificationEvent", rendered, "EventContract EventSource Values");
        Add(entries, "SemanticSpecificationEvent", rendered, "Route Unrouted");

        // The direct executor checks tags. CratisEsmRangeAdmission refuses generated specs, which cannot observe the exact sequence (Cratis/Stage#944).
        Add(entries, "SemanticSpecificationEvent", rejected(SemanticVersionFeatures.ExpectedEventTags), "ExpectedTags");
        Add(entries, "SemanticFixtureRoute", rendered, "Source Stream StreamId StreamIdParts");
        Add(entries, "SemanticFixtureRoutePart", rendered, "Part Value");
        Add(entries, "SemanticSpecificationReadModel", rendered, "Key ReadModel Values");
        Add(entries, "SemanticSpecificationReadModel", rendered, "Exactly");
        Add(entries, "SemanticSpecificationQueryResult", rendered, "Key Query Results Exactly Filters");
        Add(entries, "SemanticSpecificationError", rendered, "Message");
        Add(entries, "SemanticSpecificationError", rejected("STAGE-ESM-011"), "Code"); // Codes naming a rendered constraint are admitted.
        Add(entries, "SemanticPropertyValue", rendered, "TargetProperty Value");
        Add(entries, "SemanticEventSourceIdentity", rendered, "Type Value");
        Add(entries, "SemanticValue", rendered, "Kind");
        Add(entries, "SemanticTextValue", rendered, "Value");

        // Whole-number values retain int32 output below v8; out-of-range literals fail STAGE-ESM-031.
        // At v8 and later their declarations, sentinels and literals render as long.
        Add(entries, "SemanticNumberValue", rendered, "Value");
        Add(entries, "SemanticBooleanValue", rendered, "Value");
        Add(entries, "SemanticArrayValue", rendered, "Values");
        Add(entries, "SemanticCompositeValue", rejected("STAGE-ESM-011"), "Properties");
        Add(entries, "SemanticValueKind", rendered, "Null Text Number Boolean Array");
        Add(entries, "SemanticValueKind", rejected("STAGE-ESM-011"), "Unknown Composite");
        Add(entries, "SemanticNullValue", rendered, "$type");

        // Portable authorization runs through Arc. A whole opaque csharp/file policy renders as its verified pure body
        // over a typed PolicyContext (Subject, Identity, Occurred = Arc's AuthorizationPolicyContext.ReceivedAt); one that
        // reads Tenant, the dynamic Artifact or an unmapped Identity member, or is nested in a condition, fails STAGE-ESM-015.
        // Specifications reaching an opaque policy fail STAGE-ESM-011: the reference evaluator returns Unsupported.
        // Caller fixtures and command denial are checked by Arc's pipeline.
        // Role claim URIs cannot preserve the separate Screenplay roles/claims boundary (011/015).
        // Command-property requirements render as validator rules.
        Add(entries, "SemanticAuthenticatedCondition", rendered, "$type");

        // Whole-policy anonymous access renders AllowAnonymous (STAGE-ESM-060); nested use is refused (STAGE-ESM-015).
        Add(entries, "SemanticAnonymousCondition", rendered, "$type");
        Add(entries, "SemanticAuthorization", rendered, "$type");
        Add(entries, "SemanticCondition", rendered, "$type");
        Add(entries, "SemanticPolicyCondition", rendered, "$type");
        Add(entries, "SemanticOpaquePolicyCondition", rendered, "RequirementId");

        // ESM v7 policy negation renders three-valued: a claim comparison with a missing, null or non-text target is
        // unknown, negation keeps it unknown, and a policy whose result is unknown denies.
        Add(entries, "SemanticNotPolicyCondition", rendered, "Operand");
        Add(entries, "SemanticProjectionEventSourceIdentity", rendered, "$type");
        Add(entries, "SemanticCaller", rendered, "Authenticated Claims Roles");
        Add(entries, "SemanticCallerClaim", rendered, "Type Value");
        Add(entries, "SemanticPolicy", rendered, "Condition Name");
        Add(entries, "SemanticPolicyReference", rendered, "Name");

        // ESM v44-v47: a policy that decides from recorded state renders as a fail-closed Arc policy that reads each declared read model
        // by the key the operation supplies; absence, a failing read or a failing decision denies. A collection query that narrows its rows
        // renders as an Arc row narrowing (Stage#1049) that evaluates the policy per row before sorting, paging and counting.
        Add(entries, "SemanticPolicy", rendered, "Reads Inputs");
        Add(entries, "SemanticPolicyRead", rendered, "Name ReadModel By");
        Add(entries, "SemanticPolicyInput", rendered, "Name Type");
        Add(entries, "SemanticPolicyInputMapping", rendered, "Input Property");
        Add(entries, "SemanticPolicyReference", rendered, "Mappings");
        Add(entries, "SemanticStatePolicyCondition", rendered, "Condition");
        Add(entries, "SemanticComparisonOperator", rendered, "Contains StartsWith");
        Add(entries, "SemanticKeyedQuery", rendered, "Narrowing");

        // ESM v48 agent exposure declares which executable operations an agent may call, and with what token and scope. It is a contract for the
        // Studio/MCP surface that exposes the application, not behavior of the generated backend, which neither renders nor refuses it.
        Add(entries, "SemanticApplication", ignored("Agent exposure is a contract for the hosting surface; the generated backend neither renders nor refuses it."), "Agents");
        AddAgentOperations(entries);

        // Systems and the abilities they declare are performed by the Stage host through extension backends, from the model's lock. They are a
        // contract for the hosting surface, not behavior of the generated backend, which neither renders nor refuses them.
        const string systems = "Systems and abilities are performed by the Stage host through extension backends; the generated backend neither renders nor refuses them.";
        Add(entries, "SemanticApplication", ignored(systems), "Systems");
        Add(entries, "SemanticSystem", ignored(systems), "Id Name Abilities");
        Add(entries, "SemanticAbility", ignored(systems), "Name Effect Inputs Returns Outcomes AnswersLater Realization");
        Add(entries, "SemanticAbilityField", ignored(systems), "Name Type");
        Add(entries, "SemanticAbilityEffect", ignored(systems), "Safe Idempotent Once");
        Add(entries, "SemanticAbilityRealization", ignored(systems), "Kind RequirementId");
        Add(entries, "SemanticAbilityRealizationKind", ignored(systems), "None Code Extension");

        // ESM v49 compares a recorded property with the caller's identifier. The generated policy reads it from the authorized principal the way
        // the generated MemberIdentity does (the provider's subject, then the name identifier, then sub), unless the application declares its own
        // resolution through the ResolveCallerId hook; a principal with none makes the policy unavailable, and an unavailable policy denies.
        Add(entries, "SemanticConditionOperand", rendered, "CallerId");

        // ESM v87 compares a recorded property with the caller's user name, which Stage does not resolve yet (Cratis/Stage#1547). Later pairs carry
        // the member too, so it is refused here rather than by version: an operand read without it looks empty and must never become a comparison.
        Add(entries, "SemanticConditionOperand", rejected("STAGE-ESM-016"), "CallerUserName");
        Add(entries, "SemanticCaller", rendered, "Id");

        // ESM v42 screens are a stack-neutral UI contract; the backend target renders none of them and no screen changes a command, query or event.
        Add(entries, "SemanticSlice", ignored("Screens are a stack-neutral UI contract; the Cratis backend target renders none of them."), "Screens");
        Add(entries, "SemanticScreen", ignored("Screens are a stack-neutral UI contract; the Cratis backend target renders none of them."), "Id Name Title Description Data Actions Navigation Layout");
        Add(entries, "SemanticScreen", ignored("Screens are a stack-neutral UI contract; the Cratis backend target renders none of them."), "Extensions Components");
        Add(entries, "SemanticScreenExtension", ignored("A screen's extension needs are part of the stack-neutral UI contract; the Stage host reads them from it, not from the rendered backend."), "System Reference");
        Add(entries, "SemanticScreenComponent", ignored("A screen's extension components are part of the stack-neutral UI contract; the Stage host reads them from it, not from the rendered backend."), "Name System Component Properties Handles");
        Add(entries, "SemanticScreenSignalHandler", ignored("A screen's signal handlers are part of the stack-neutral UI contract."), "Signal Commands");
        AddEsm64Through67(entries, ignored("Screens are a stack-neutral UI contract."), rendered);
        Add(entries, "SemanticScreenField", ignored("Screens are a stack-neutral UI contract."), "Label Property");
        Add(entries, "SemanticScreenAction", ignored("Screens are a stack-neutral UI contract."), "Command Label Subject Inputs When Then");
        Add(entries, "SemanticScreenInput", ignored("Screens are a stack-neutral UI contract."), "Property From");
        AddScreenNavigation(entries);
        Add(entries, "SemanticScreenLayout", ignored("Screens are a stack-neutral UI contract."), "Fits Regions");
        Add(entries, "SemanticScreenRegion", ignored("Screens are a stack-neutral UI contract."), "Name Kind Title Shows Actions Regions");

        // ESM v56 free screens (Screenplay decision 0166): a screen declared at the application, module or feature level and adopted by a slice, with the
        // queries that provide what it needs. The backend target renders none of it - the Scene a slice adopts is rendered from the source by the
        // Screenplay-to-Scene bridge, which refuses an adopted screen with an unprovided need - and a provision changes no command, query or event.
        var freeScreens = ignored("Free screens and their adoptions are a stack-neutral UI contract; the Cratis backend target renders none of them.");
        Add(entries, "SemanticApplication", freeScreens, "Screens");
        Add(entries, "SemanticSlice", freeScreens, "Adoptions");
        Add(entries, "SemanticScreen", freeScreens, "Needs Scope");
        Add(entries, "SemanticScreenNeed", freeScreens, "Name Shape Many Fields");
        Add(entries, "SemanticScreenAdoption", freeScreens, "Screen Provisions");
        Add(entries, "SemanticScreenProvision", freeScreens, "Need Query By Fields");
        Add(entries, "SemanticScreenProvisionField", freeScreens, "Field Path");

        // ESM v43 set-once mappings and ordered children collections render as Chronicle projection behavior (SetOnce, Prepend, OrderBy).
        Add(entries, "SemanticProjectionOperation", rendered, "SetOnce");
        Add(entries, "SemanticProjectionChildren", rendered, "Ordering");
        Add(entries, "SemanticProjectionChildrenOrdering", rendered, "Direction Placement SortBy");
        Add(entries, "SemanticChildrenPlacement", rendered, "Append Prepend Sorted Unknown");
        Add(entries, "SemanticSortDirection", rendered, "Ascending Descending Unknown");
        Add(entries, "SemanticClaimCondition", rendered, "Claim TargetKind Value");
        Add(entries, "SemanticClaimTargetKind", rendered, "Literal Subject Artifact");
        Add(entries, "SemanticRoleCondition", rendered, "Role");
        Add(entries, "SemanticLogicalAuthorization", rendered, "Left Operator Right");
        Add(entries, "SemanticLogicalPolicyCondition", rendered, "Left Operator Right");
        Add(entries, "SemanticRequirement", rendered, "Condition Message Severity");
        Add(entries, "SemanticComparison", rendered, "Left Operator Right");
        Add(entries, "SemanticComparisonOperator", rendered, "Equal NotEqual GreaterThan GreaterThanOrEqual LessThan LessThanOrEqual");
        Add(entries, "SemanticConditionOperand", rendered, "Property Value");
        Add(entries, "SemanticLogicalCondition", rendered, "Left Operator Right");
        Add(entries, "SemanticLogicalOperator", rendered, "And Or");

        // Append-time constraints apply across selected slices even when declared elsewhere. A unique
        // value target requires a non-null command input and rejects intra-command multi-event changes
        // to one constraint (STAGE-ESM-014). Chronicle#4123 maintains indexes after commit: storage
        // failures cannot provide an atomic index-update guarantee, even for admitted constraints.
        Add(entries, "SemanticConstraint", rendered, "Buffer IgnoreCasing Kind Message Name ReleasedBy Scope Targets");
        Add(entries, "SemanticConstraintTarget", rendered, "EventContract Interval Properties");
        Add(entries, "SemanticConstraintBuffer", rendered, "After Before");
        Add(entries, "SemanticConstraintInterval", rendered, "End Length Start");
        Add(entries, "SemanticIntervalLength", rendered, "Amount Property Unit");
        Add(entries, "SemanticConstraintKind", rendered, "NonOverlappingInterval UniquePropertyValue UniqueEventOccurrence"); // An interval constraint is refused by name where its slice is admitted (Cratis/Stage#1365).
        Add(entries, "SemanticConstraintKind", rejected("STAGE-ESM-014"), "Unknown");
        Add(entries, "SemanticConstraintScope", rendered, "EventSequence");
        Add(entries, "SemanticConstraintScope", rejected("STAGE-ESM-014"), "Unknown");

        // Screenplay 4.61 added ESM v6 reactions, captures, application triggers and clock/capture
        // specifications. Event reactions and their Automation slice artifacts render as Chronicle reactors.
        // Single application-trigger direct productions render as receipted occurrences. Other non-event
        // triggers and opaque bodies still refuse with STAGE-ESM-024; mixed handler results fail 037.
        // Conditions, mappings and destinations outside the faithful target subset fail STAGE-ESM-039.
        var v6 = rejected(SemanticVersionFeatures.Automation);
        Add(entries, "SemanticApplication", rendered, "Triggers");
        Add(entries, "SemanticApplicationTrigger", rendered, "Id Name Properties");
        Add(entries, "SemanticSlice", rendered, "Captures");
        Add(entries, "SemanticSliceKind", rendered, "Translate");
        Add(entries, "SemanticExpressionRootKind", rendered, "Trigger");
        Add(entries, "SemanticProducedEvent", rendered, "DestinationType");
        Add(entries, "SemanticInvocation", rendered, "Command Mappings OnRefused");

        // Specifications can settle reaction abilities with authored answers. STAGE-ESM-016 still refuses live execution and rendering.
        // Workflow actions and state entries invoke abilities in the runtime; their input mappings are admitted with the lifecycles below.
        var abilityInvocation = rejected("STAGE-ESM-016");
        Add(entries, "SemanticInvocation", abilityInvocation, "System Ability Inputs Branches");
        Add(entries, "SemanticInvocationBranch", abilityInvocation, "Selector Produces");
        Add(entries, "SemanticAbilityAnswer", abilityInvocation, "System Ability Kind Outcome Reason Values");
        Add(entries, "SemanticAbilityAnswerKind", abilityInvocation, "Returned Outcome Failed Pending");
        Add(entries, "SemanticAbilityFieldValue", abilityInvocation, "Name Value");
        Add(entries, "SemanticInvocationRefusal", rendered, "Selector Constraint Produces");
        Add(entries, "SemanticReaction", rendered, "Id Name Triggers");
        Add(entries, "SemanticReactionTrigger", rendered, "Invokes Kind Produces Source Where");
        Add(entries, "SemanticReactionTrigger", v6, "At Every OnDayOfMonth OnDayOfWeek RequirementId");
        Add(entries, "SemanticReactionTriggerKind", rendered, "Event ApplicationTrigger");
        Add(entries, "SemanticReactionTriggerKind", v6, "Unknown Interval Schedule Shutdown Startup");
        Add(entries, "SemanticCapture", rendered, "Appends Id Key Name");
        Add(entries, "SemanticCapture", v6, "Children Map Nested");

        // v32 retains the declared key type, including capture-only identity concepts; inconsistent
        // or non-convertible key/append identities refuse with STAGE-ESM-052 instead of becoming text.
        Add(entries, "SemanticCaptureAppend", rendered, "EventContract EventSourceType Mappings Tags When");
        Add(entries, "SemanticCaptureChildren", v6, "Appends Field IdentifiedBy Map");
        Add(entries, "SemanticCaptureNested", v6, "Appends Field Map");
        Add(entries, "SemanticCaptureRecord", v6, "Fields");
        Add(entries, "SemanticCaptureField", v6, "Kind Name Record Records Value");
        Add(entries, "SemanticCaptureFieldKind", v6, "Unknown Record Records Value");
        Add(entries, "SemanticCaptureCondition", rendered, "Kind Fields From To");
        Add(entries, "SemanticCaptureCondition", v6, "Expression");
        Add(entries, "SemanticCaptureConditionKind", rendered, "Added AllChanged AnyChanged Removed Transition");
        Add(entries, "SemanticCaptureConditionKind", v6, "Unknown Expression");
        Add(entries, "SemanticCaptureMap", v6, "Kind Separator Source Targets Template Translations");
        Add(entries, "SemanticCaptureMapKind", v6, "Unknown Split Template Value");
        Add(entries, "SemanticCaptureMapping", rendered, "Field TargetProperty Value");
        Add(entries, "SemanticCaptureTemplatePart", v6, "Field Text");
        Add(entries, "SemanticCaptureTranslation", v6, "From To");
        Add(entries, "SemanticSpecification", v6, "GivenCaptures GivenClock WhenCapture WhenClock WhenTrigger");
        Add(entries, "SemanticSpecificationCapture", v6, "Capture Record");
        Add(entries, "SemanticSpecificationTrigger", v6, "Kind Trigger Values");

        // ESM v7 generated UUID concepts and responses render through Arc's generated-value and response contracts.
        // Admission still refuses non-UUID generation and combinations the target cannot preserve.
        var generated = rendered;
        Add(entries, "SemanticSpecificationCommand", generated, "GeneratedValues");

        // ESM v30: values a specification pins for the commands reactions invoke. The Stage executor takes them; the generated
        // reaction specification carries them as the generated fixtures of the invoked command's specification.
        Add(entries, "SemanticSpecification", generated, "GivenGenerated");
        Add(entries, "SemanticSpecificationGeneratedValue", generated, "Command Property Value");
        var responses = rendered;
        Add(entries, "SemanticCommand", responses, "Response");
        Add(entries, "SemanticCommandResponse", responses, "$type");
        Add(entries, "SemanticScalarCommandResponse", responses, "Source Type");
        Add(entries, "SemanticRecordCommandResponse", responses, "Fields");
        Add(entries, "SemanticCommandResponseField", responses, "Name Source Type");
        Add(entries, "SemanticSpecification", responses, "ThenReturns");
        Add(entries, "SemanticSpecificationResponse", responses, "$type");
        Add(entries, "SemanticScalarSpecificationResponse", responses, "Value");
        Add(entries, "SemanticRecordSpecificationResponse", responses, "Fields");
        Add(entries, "SemanticSpecificationResponseField", responses, "Name Value");

        // Screenplay 4.117 added ESM v9: public events and their origin store, translation direction, projections and
        // reducers that target a slice's public event, and `source events` captures. Each is selected only by use, so a
        // v1–v8 model carries the default - a private local event, a read-model target, no direction - which is exactly
        // what Stage renders. Admit only the faithful inbox capture and outbox publication subset.
        var publication = rendered;
        var foreign = rendered;
        Add(entries, "SemanticEventContract", publication, "Visibility");
        Add(entries, "SemanticEventContract", foreign, "Origin");
        Add(entries, "SemanticEventVisibility", rendered, "Private");
        Add(entries, "SemanticEventVisibility", publication, "Public");
        Add(entries, "SemanticProjection", publication, "Target");
        Add(entries, "SemanticReducer", publication, "Target");
        Add(entries, "SemanticProjectionTargetKind", rendered, "ReadModel");
        Add(entries, "SemanticProjectionTargetKind", publication, "Event");
        Add(entries, "SemanticSlice", rendered, "Direction");
        Add(entries, "SemanticTranslationDirection", rendered, "Inbound Outbound");
        Add(entries, "SemanticCapture", foreign, "EventsSource");
        Add(entries, "SemanticCaptureEventsSource", foreign, "Events");

        // Screenplay 4.247 added ESM v33 (a capture keyed by its event source, decision 0114) and ESM v34 ('then invokes', decision 0115).
        // ESM v33 `key <property> is event source`: the rendered capture checks the key against the delivered event source before reading the inbox and reads only that source's history (Stage#752).
        // Public admission remains exact. The prospective range finder reports non-default gated use as security-relevant unknowns.
        Add(entries, "SemanticCaptureEventsSource", rendered, "KeyIsEventSource");

        // The invocation-preservation gate refuses every shape outside the single-hop recording scenario with STAGE-ESM-016.
        Add(entries, "SemanticSpecification", rendered, "ThenInvocations");
        Add(entries, "SemanticSpecificationInvocation", rendered, "Command Values");
        Add(entries, "SemanticSpecificationInvocation", rejected("STAGE-ESM-016"), "System Ability Inputs");
        Add(entries, "SemanticSpecification", rejected("STAGE-ESM-016"), "GivenAbilityAnswers");

        // Screenplay 4.125 added ESM v10: reaction execution identity, observer filters and production routes.
        // Admit each construct only on the paths that can preserve it.
        Add(entries, "SemanticReaction", rendered, "RunsAs");
        Add(entries, "SemanticReactionIdentity", rendered, "Kind Roles");
        Add(entries, "SemanticReactionIdentityKind", rendered, "System");
        Add(entries, "SemanticReaction", rendered, "From");

        // Observer filters render as Chronicle attributes. Reducers retain STAGE-ESM-035 in the
        // Host and executor: neither executes reducer bodies.
        Add(entries, "SemanticReducer", rendered, "From");
        Add(entries, "SemanticObserverFilter", rendered, "Source Stream");

        // Production route overrides render and run per production. STAGE-ESM-036 still refuses two shapes that are not
        // proven equivalent yet: an unkeyed override under a keyed command route, and a literal "Default" override stream id.
        Add(entries, "SemanticProducedEvent", rendered, "Route");

        // ESM v25 protected command reads render as Arc read protection; the shapes the target cannot preserve
        // are refused case by case in SemanticCratisAdmission with STAGE-ESM-044, each naming its reason.
        var reads = rendered;
        Add(entries, "SemanticApplication", reads, "CommandReadMode");
        Add(entries, "SemanticCommandReadMode", reads, "Protected");
        Add(entries, "SemanticCommand", reads, "Reads");
        Add(entries, "SemanticDecisionRead", reads, "Name ReadModel Key Presence");
        Add(entries, "SemanticDecisionReadPresence", reads, "Required");
        Add(entries, "SemanticConditionOperand", reads, "Read");
        Add(entries, "SemanticExpressionKind", reads, "ReadPath");
        Add(entries, "SemanticReadPathExpression", reads, "Read PropertyId");
        Add(entries, "SemanticOneOfExpression", rendered, "CollectionProperty");

        // ESM v75 stream-scoped, reducer-built and per-stream protected command reads are not rendered yet, so a model that uses them is
        // refused per owner instead of rendering a read that ignores its stream or reducer.
        Add(entries, "SemanticDecisionRead", rejected("STAGE-ESM-016"), "Stream Reducer");
        Add(entries, "SemanticReadModel", rejected("STAGE-ESM-016"), "Stream");

        // State machines and workflows (ESM v36, Screenplay 5.1.0). The runtime drives them on the Orleans silo and the renderer emits
        // Cratis.Choreography state machines and workflow definitions; what neither can express is refused with its STAGE-LIFECYCLE diagnostic.
        var lifecycleNotRendered = rejected("STAGE-LIFECYCLE-010");
        var scheduled = rejected("STAGE-LIFECYCLE-007");
        var verifiedByTheReferenceEvaluator = ignored("Lifecycle specifications are verified by the reference lifecycle evaluator in the spec runner; no generated specification is emitted.");
        Add(entries, "SemanticApplication", rendered, "StateMachines Workflows");
        Add(entries, "SemanticStateMachine", rendered, "Name ReadModel States Transitions");
        Add(entries, "SemanticStateMachine", verifiedByTheReferenceEvaluator, "Specifications");
        Add(entries, "SemanticState", rendered, "Name IsInitial IsFinal Entering");
        Add(entries, "SemanticStateEntry", rendered, "Kind Command Workflow");
        Add(entries, "SemanticStateEntryKind", rendered, "SendCommand StartWorkflow");
        AddStateEntryBodies(entries);
        AddLifecycleAbilities(entries, lifecycleNotRendered);
        Add(entries, "SemanticStateTransition", rendered, "From Event Guard To");
        Add(entries, "SemanticWorkflow", rendered, "Name Subject Nodes Edges");
        Add(entries, "SemanticWorkflow", verifiedByTheReferenceEvaluator, "Specifications");
        Add(entries, "SemanticWorkflowNode", rendered, "Name Kind TriggerKind Event StateMachine State Command MaxAttempts AttemptTimeout RetryDelay Duration ExpiresAfter Condition WhenTrue WhenFalse ApproverKind Approver");
        Add(entries, "SemanticWorkflowNode", scheduled, "Every At OnDayOfWeek OnDayOfMonth");
        Add(entries, "SemanticWorkflowNode", lifecycleNotRendered, "Items MaxParallel JoinMode JoinCount");
        Add(entries, "SemanticWorkflowEdge", rendered, "From Outlet To");
        Add(entries, "SemanticWorkflow", ignored("Semantic identity of the workflow; the renderer names a workflow by its name."), "Id");
        Add(entries, "SemanticWorkflowNode", ignored("Semantic identity of the node; the renderer names a node by its name within its workflow."), "Id");
        Add(entries, "SemanticWorkflowNodeKind", rendered, "Trigger Action Wait Decision Approval");
        Add(entries, "SemanticWorkflowNodeKind", lifecycleNotRendered, "ForEach Join");
        Add(entries, "SemanticWorkflowNode", lifecycleNotRendered, "System Ability Inputs Returns RequirementId");
        Add(entries, "SemanticWorkflowNodeKind", lifecycleNotRendered, "Compute");
        Add(entries, "SemanticWorkflowTriggerKind", rendered, "Event StateEntered Manual");
        Add(entries, "SemanticWorkflowTriggerKind", scheduled, "Schedule");
        Add(entries, "SemanticApproverKind", rendered, "Persona");
        Add(entries, "SemanticApproverKind", lifecycleNotRendered, "Policy");
        Add(entries, "SemanticJoinMode", lifecycleNotRendered, "All Any AtLeast");
        Add(entries, "SemanticLifecycleSpecification", verifiedByTheReferenceEvaluator, "Name Given WhenAppended WhenStarted Outcomes Then");
        Add(entries, "SemanticLifecycleOutcome", verifiedByTheReferenceEvaluator, "Node Outlet");
        Add(entries, "SemanticLifecycleExpectation", verifiedByTheReferenceEvaluator, "Kind Target Command");
        Add(entries, "SemanticLifecycleExpectationKind", verifiedByTheReferenceEvaluator, "State Sends Starts Completes Fails Waits");
        Add(entries, "SemanticLifecycleExpectationKind", verifiedByTheReferenceEvaluator, "Invokes");

        return entries;
    }

    static void AddSpecificationOccurrenceMembers(Dictionary<string, SemanticSurfaceDisposition> entries, SemanticSurfaceDisposition rendered)
    {
        Add(entries, "SemanticSpecification", rendered, "WhenAppended ThenNoEvents GivenIdentity");
        Add(entries, "SemanticSpecificationIdentity", rendered, "Subject Name UserName");

        // Redelivery admits one named trigger with portable history; cascades and refusal branches fail STAGE-ESM-011.
        Add(entries, "SemanticSpecification", rendered, "WhenRedelivered");
        Add(entries, "SemanticSpecificationRedelivery", rendered, "Reaction Given");
    }

    static void AddScreenNavigation(Dictionary<string, SemanticSurfaceDisposition> entries)
    {
        var screenMetadata = new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Ignored, "Screens are a stack-neutral UI contract.");
        Add(entries, "SemanticScreenNavigation", screenMetadata, "Screen Trigger By");
        Add(entries, "SemanticScreenNavigation", new(SemanticSurfaceDispositionKind.Ignored, "Legacy navigation changes no backend contract; the renderer separately refuses the v84 screen-dialog value."), "Opens");
        var screenDialog = new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Rejected, SemanticVersionFeatures.ScreenDialogNavigation);
        Add(entries, "SemanticScreenNavigation", screenDialog, "Parameters");
        Add(entries, "SemanticScreenNavigationParameter", screenDialog, "Name Argument From");
    }

    static void AddCallerSourcedQueryMembers(Dictionary<string, SemanticSurfaceDisposition> entries, SemanticSurfaceDisposition rendered, SemanticSurfaceDisposition graphQuery)
    {
        Add(entries, "SemanticReadModelQueryArgument", rendered, "Id Name Type Source");

        // A caller-sourced key part still needs the unsupported composite key lookup.
        Add(entries, "SemanticQueryKeyPart", new(SemanticSurfaceDispositionKind.Rejected, SemanticVersionFeatures.KeyPartsLookup), "Source");

        // Both source tokens are recognized; their owning properties decide admission.
        Add(entries, "SemanticQueryArgumentSource", rendered, "IdentityId IdentityUserName");

        // The caller's user name is specification input only.
        Add(entries, "SemanticCaller", rendered, "UserName");

        // Graph caller and denial fixtures require graph query specification rendering.
        Add(entries, "SemanticGraphSpecification", graphQuery, "GivenCaller ThenDenied");
    }

    static void AddEsm64Through67(Dictionary<string, SemanticSurfaceDisposition> entries, SemanticSurfaceDisposition screenMetadata, SemanticSurfaceDisposition rendered)
    {
        Add(entries, "SemanticDecisionRead", rendered, "Message");

        // Stage attaches title bindings and fixed query arguments to the screen's data declarations.
        var titleBinding = new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Ignored, "Rendered by the Stage runtime as heading/breadcrumb.");
        Add(entries, "SemanticScreen", titleBinding, "TitleFrom");
        Add(entries, "SemanticScreenTitleBinding", titleBinding, "Data Property");
        Add(entries, "SemanticScreenData", screenMetadata, "Query By Fields");
        Add(entries, "SemanticScreenData", rendered, "Filters");

        // ESM v67 membership executes in the semantic runtime. State-view admission refuses it for generated queries.
        Add(entries, "SemanticConditionOperand", rendered, "Member");
    }

    static void AddAgentOperations(Dictionary<string, SemanticSurfaceDisposition> entries)
    {
        var agent = new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Ignored, "Agent exposure is a contract for the hosting surface.");
        Add(entries, "SemanticAgents", agent, "TokenKind Operations");
        Add(entries, "SemanticAgentOperation", agent, "Kind Operation Scope Description");
        Add(entries, "SemanticAgentOperationKind", agent, "Command Query");
        Add(entries, "SemanticAgentScope", agent, "Read Write");
        Add(entries, "SemanticAgentTokenKind", agent, "Personal");

        // ESM v79 records performed query identities for the agent contract; the declaration does not execute the performer.
        var performedQuery = new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Ignored, "Performed queries carry operation metadata; this declaration does not execute the performer.");
        Add(entries, "SemanticSlice", performedQuery, "PerformedQueries");
        Add(entries, "SemanticPerformedQuery", performedQuery, "Id Name ReadModel Cardinality Delivery Arguments Authorization");
        Add(entries, "SemanticPerformedQueryArgument", performedQuery, "Name Kind Type IsOptional");
        Add(entries, "SemanticPerformedQueryArgumentKind", performedQuery, "Key Filter");
    }

    static void AddStateEntryBodies(Dictionary<string, SemanticSurfaceDisposition> entries)
    {
        var refused = new SemanticSurfaceDisposition(SemanticSurfaceDispositionKind.Rejected, LifecycleCodes.StateEntryBody);
        Add(entries, "SemanticStateEntry", refused, "RequirementId");
        Add(entries, "SemanticStateEntryKind", refused, "RunBody");
    }

    // A state entry or a workflow action that invokes an ability runs in the runtime, which composes its input from literals, the subject and
    // earlier nodes' fields; the renderer does not emit it yet.
    static void AddLifecycleAbilities(Dictionary<string, SemanticSurfaceDisposition> entries, SemanticSurfaceDisposition notRendered)
    {
        Add(entries, "SemanticStateEntry", notRendered, "System Ability Inputs");
        Add(entries, "SemanticStateEntryKind", notRendered, "InvokeAbility");
        Add(entries, "SemanticAbilityInputMapping", notRendered, "Input Source");
        Add(entries, "SemanticInvocationValueExpression", notRendered, "Source Member Type");
        Add(entries, "SemanticExpressionKind", notRendered, "InvocationValue");
    }

    static void Add(
        Dictionary<string, SemanticSurfaceDisposition> entries,
        string type,
        SemanticSurfaceDisposition disposition,
        string members)
    {
        foreach (var member in members.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            entries.Add($"{type}.{member}", disposition);
        }
    }
}
