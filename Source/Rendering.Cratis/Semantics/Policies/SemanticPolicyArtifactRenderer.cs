// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Policies;

/// <summary>
/// Renders one scoped Arc policy for each explicitly authorized operation and its exact effective authorization expression.
/// </summary>
internal static class SemanticPolicyArtifactRenderer
{
    const string AuthorizeSignature = "public global::System.Threading.Tasks.ValueTask<bool> IsAuthorized(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, global::System.Threading.CancellationToken cancellationToken)";

    public static string PolicyName(SemanticApplicationContext context, SemanticId id) =>
        SemanticPolicyNames.PolicyNameOf(context, id);

    public static IEnumerable<RenderedFile> Render(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        yield return RenderShared(context);
        var names = SemanticPolicyNames.For(context);

        // Operations that share a policy share one file. Its bytes depend on the whole application, never on
        // which of its operations are selected, so independent renders of different scopes agree. The policies of
        // rehearsals belong to no slice, so every scope renders them.
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in SemanticPolicyNames.Operations(slices, context.Application.Policies).Concat(SemanticPolicyNames.RehearsalOperations(context)))
        {
            var name = names[operation.Id];
            if (emitted.Add(name.ClassName))
            {
                yield return RenderPolicy(context, operation, name);
            }
        }
    }

    /// <summary>
    /// Renders the selection-independent policy registry and value helpers.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>The shared runtime file.</returns>
    public static RenderedFile RenderShared(SemanticApplicationContext context)
    {
        // Every reflection call below is an instance member of Type, PropertyInfo or MethodInfo, which C# prefers over the
        // extension members System.Reflection also declares, so importing it cannot change what those calls bind to.
        var builder = context.CodeBuilder().Namespace($"{context.RootNamespace}.GeneratedPolicies").Using("System.Reflection");
        AppendRegistration(builder);
        AppendClaimMatching(builder);
        AppendCallerId(builder);
        if (context.Application.Policies.Any(SemanticStatePolicyRendering.UsesCallerUserName)) AppendCallerUserName(builder);
        if (SemanticQueryNarrowingRendering.AnyUsesCallerId(context)) AppendNarrowingCallerId(builder);
        AppendThreeValuedHelpers(builder);
        AppendCanonicalTargets(builder);
        AppendValueResolution(builder);
        var callerKeys = context.Queries.Values.Any(query => query.Argument?.Source is not null);
        AppendPathResolution(builder, callerKeys);
        if (callerKeys) SemanticCallerQueryRendering.AppendRuntime(builder);
        builder.EndBlock();
        if (callerKeys) SemanticCallerQueryRendering.AppendAttribute(builder);

        return new(Path.Combine("GeneratedPolicies", "Policies.cs"), builder.ToString()) { Sources = [context.Application.Id] };
    }

    /// <summary>
    /// Renders the verified opaque policy bodies and their typed context, when a rendered operation uses one.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="slices">The rendered slices.</param>
    /// <returns>The rendered files; empty when no rendered operation uses an opaque policy.</returns>
    public static IEnumerable<RenderedFile> RenderOpaque(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var bodies = OpaqueSites(context, slices).Select(site =>
        {
            var diagnostics = System.Collections.Immutable.ImmutableArray.CreateBuilder<Contracts.Rendering.ArtifactRenderDiagnostic>();
            if (!SemanticImplementationAdmission.TryGetVerifiedBody(context.Request, site.RequirementId, site.Operation, diagnostics, out var body))
            {
                throw new InvalidTypedContext($"Policy requirement '{site.RequirementId}' lost its verified body after admission.");
            }

            return (Descriptor: Descriptor(context, site.RequirementId, site.Operation), Body: body!);
        }).OrderBy(_ => SemanticPolicyContextRuntime.Body(context, _.Descriptor), StringComparer.Ordinal).ToArray();
        if (bodies.Length == 0)
        {
            return [];
        }

        return new[]
        {
            SemanticPolicyContextRuntime.RenderRuntime(context) with { Sources = [context.Application.Id] },
            SemanticPolicyContextRuntime.RenderSharedBodies(context) with { Sources = [context.Application.Id] }
        }.Concat(bodies.SelectMany(site => new[]
        {
            SemanticPolicyContextRuntime.RenderWrapper(context, site.Descriptor) with { Sources = [site.Descriptor.OperationId!.Value] },
            SemanticPolicyContextRuntime.RenderBodies(context, [site], evaluators: true) with
            {
                RelativePath = Path.Combine(context.PoliciesFolder, context.ContextNames.ContextPolicyFile(site.Descriptor)),
                Sources = [site.Descriptor.OperationId!.Value]
            }
        }));
    }

    internal static IEnumerable<(string RequirementId, SemanticId Operation)> OpaqueSites(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices) =>
        slices.SelectMany(slice => slice.Slice.Commands.Select(command => (command.Id, command.Authorization))
                .Concat(slice.Slice.Queries.Select(query => (query.Id, query.Authorization))))
            .Where(operation => operation.Authorization is not null)
            .SelectMany(operation => SemanticCratisAdmission.OpaquePolicies(operation.Authorization!, context.Application.Policies)
                .Select(policy => (((SemanticOpaquePolicyCondition)policy.Condition).RequirementId, operation.Id)))
            .Distinct();

    internal static string Authorization(SemanticAuthorization authorization, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, bool command, string argument, string subject, SemanticId operation, bool naming = false) => authorization switch
    {
        // Admission accepts an opaque predicate only as a whole named policy; its term is the verified body.
        SemanticPolicyReference reference when ConditionOf(context, reference) is SemanticOpaquePolicyCondition opaque =>
            naming ? $"opaque:{operation}" : Opaque(opaque, context, properties, command, argument, subject, operation),

        SemanticPolicyReference reference when SemanticStatePolicyRendering.Find(context, reference) is { } statePolicy =>
            SemanticStatePolicyRendering.Term(statePolicy, reference, context, properties, command, argument, subject, naming),

        // A policy without negation keeps its two-valued rendering: without `not`, mapping unknown to false decides
        // exactly as three-valued logic followed by deny-on-unknown, so the generated bytes stay unchanged.
        SemanticPolicyReference reference => ReferenceTerm(ConditionOf(context, reference), context, properties, command, argument, subject),
        SemanticLogicalAuthorization { Operator: SemanticLogicalOperator.And } logical => $"({Authorization(logical.Left, context, properties, command, argument, subject, operation, naming)} && {Authorization(logical.Right, context, properties, command, argument, subject, operation, naming)})",
        SemanticLogicalAuthorization { Operator: SemanticLogicalOperator.Or } logical => $"({Authorization(logical.Left, context, properties, command, argument, subject, operation, naming)} || {Authorization(logical.Right, context, properties, command, argument, subject, operation, naming)})",
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticAuthorization), authorization.GetType().Name)
    };

    internal static bool AllowsGuest(SemanticAuthorization authorization, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, string subject) => authorization switch
    {
        // An opaque body is unknown until it runs, so it never makes an operation guest-satisfiable.
        SemanticPolicyReference reference when ConditionOf(context, reference) is SemanticOpaquePolicyCondition => false,

        // A policy that decides from recorded state needs its reads, which no guest request can carry.
        SemanticPolicyReference reference when SemanticStatePolicyRendering.Find(context, reference) is not null => false,

        // Unknown denies at each named policy boundary, before composing the effective authorization.
        SemanticPolicyReference reference => GuestTruth(ConditionOf(context, reference), context, properties, subject) == true,
        SemanticLogicalAuthorization { Operator: SemanticLogicalOperator.And } logical => AllowsGuest(logical.Left, context, properties, subject) && AllowsGuest(logical.Right, context, properties, subject),
        SemanticLogicalAuthorization { Operator: SemanticLogicalOperator.Or } logical => AllowsGuest(logical.Left, context, properties, subject) || AllowsGuest(logical.Right, context, properties, subject),
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticAuthorization), authorization.GetType().Name)
    };

    // A guest has no authentication, roles or claims. A supported claim target can be supplied by the request,
    // so its comparison is false for that guest. Missing/null targets remain unknown in the runtime policy;
    // a statically non-text target is always unknown and cannot justify anonymous opt-in even under `not`.
    internal static SemanticTypedContextDescriptor Descriptor(SemanticApplicationContext context, string requirementId, SemanticId operation) =>
        context.Request.TypedContextDescriptors.Single(descriptor => descriptor.RequirementId == requirementId && descriptor.OperationId == operation);

    internal static string Opaque(SemanticOpaquePolicyCondition opaque, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, bool command, string argument, string subject, SemanticId operation)
    {
        var descriptor = Descriptor(context, opaque.RequirementId, operation);
        if (!context.PolicyContextReads.TryGetValue((opaque.RequirementId, operation), out var reads))
        {
            throw new InvalidTypedContext($"Policy requirement '{opaque.RequirementId}' lost its analysed context reads after admission.");
        }

        // Screenplay supplies an empty Subject when the identifier is unavailable. A body that never reads Subject
        // is given the empty text rather than a value Stage would have to resolve.
        var source = descriptor.Members.Single(member => member.Name == "Subject").Source.Kind;
        var text = !reads.Contains("Subject") || source == SemanticContextSourceKinds.Unavailable
            ? "global::System.String.Empty"
            : SubjectTarget(context, properties, command, argument, subject, TargetTypeSuffix(SemanticClaimTargets.Primitive(context, SemanticClaimTargets.Property(context, properties, subject))));

        var bodies = context.Domain.Count == 0 ? "PolicyBodies" : $"global::{context.PoliciesNamespace}.PolicyBodies";

        return $"{bodies}.{SemanticPolicyContextRuntime.Evaluate(context, descriptor)}(ref unavailable, context, {text})";
    }

    internal static string Condition(SemanticPolicyCondition condition, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, bool command, string argument, string subject, SemanticReadScope? reads = null) => condition switch
    {
        SemanticAnonymousCondition => "true",
        SemanticAuthenticatedCondition => "context.Principal.Identity?.IsAuthenticated == true",
        SemanticRoleCondition role => $"context.Principal.IsInRole({Literal(role.Role)})",
        SemanticClaimCondition claim => Claim(claim, context, properties, command, argument, subject),
        SemanticGroupCondition group => Claim(new SemanticClaimCondition("groups", SemanticClaimTargetKind.Literal, group.Group), context, properties, command, argument, subject),
        SemanticStatePolicyCondition state when reads is not null => SemanticStatePolicyRendering.Leaf(state, context, reads),
        SemanticLogicalPolicyCondition { Operator: SemanticLogicalOperator.And } logical => $"({Condition(logical.Left, context, properties, command, argument, subject, reads)} && {Condition(logical.Right, context, properties, command, argument, subject, reads)})",
        SemanticLogicalPolicyCondition { Operator: SemanticLogicalOperator.Or } logical => $"({Condition(logical.Left, context, properties, command, argument, subject, reads)} || {Condition(logical.Right, context, properties, command, argument, subject, reads)})",
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticPolicyCondition), condition.GetType().Name)
    };

    internal static bool? GuestTruth(SemanticPolicyCondition condition, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, string subject) => condition switch
    {
        SemanticAnonymousCondition => true,
        SemanticAuthenticatedCondition or SemanticRoleCondition => false,
        SemanticClaimCondition claim => GuestClaimTruth(claim, context, properties, subject),
        SemanticGroupCondition group => GuestClaimTruth(new SemanticClaimCondition("groups", SemanticClaimTargetKind.Literal, group.Group), context, properties, subject),
        SemanticStatePolicyCondition => null,
        SemanticNotPolicyCondition not => GuestTruth(not.Operand, context, properties, subject) is { } value ? !value : null,
        SemanticLogicalPolicyCondition { Operator: SemanticLogicalOperator.And } logical => And(GuestTruth(logical.Left, context, properties, subject), GuestTruth(logical.Right, context, properties, subject)),
        SemanticLogicalPolicyCondition { Operator: SemanticLogicalOperator.Or } logical => Or(GuestTruth(logical.Left, context, properties, subject), GuestTruth(logical.Right, context, properties, subject)),
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticPolicyCondition), condition.GetType().Name)
    };

    internal static bool? And(bool? left, bool? right) => (left, right) switch
    {
        (false, _) or (_, false) => false,
        (true, true) => true,
        _ => null
    };

    internal static bool? Or(bool? left, bool? right) => (left, right) switch
    {
        (true, _) or (_, true) => true,
        (false, false) => false,
        _ => null
    };

    internal static bool Negates(SemanticPolicyCondition condition) => condition switch
    {
        SemanticNotPolicyCondition => true,
        SemanticLogicalPolicyCondition logical => Negates(logical.Left) || Negates(logical.Right),
        _ => false
    };

    // Unknown is modeled explicitly as null and combined only through PolicyValues.Not/And/Or (Kleene logic),
    // never through Boolean negation or short-circuit operators.
    internal static string Truth(SemanticPolicyCondition condition, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, bool command, string argument, string subject, SemanticReadScope? reads = null) => condition switch
    {
        SemanticClaimCondition claim => Claim(claim, context, properties, command, argument, subject, truth: true),
        SemanticNotPolicyCondition not => $"{Values(context)}.Not({Truth(not.Operand, context, properties, command, argument, subject, reads)})",
        SemanticLogicalPolicyCondition { Operator: SemanticLogicalOperator.And } logical => $"{Values(context)}.And({Truth(logical.Left, context, properties, command, argument, subject, reads)}, {Truth(logical.Right, context, properties, command, argument, subject, reads)})",
        SemanticLogicalPolicyCondition { Operator: SemanticLogicalOperator.Or } logical => $"{Values(context)}.Or({Truth(logical.Left, context, properties, command, argument, subject, reads)}, {Truth(logical.Right, context, properties, command, argument, subject, reads)})",
        _ => Condition(condition, context, properties, command, argument, subject, reads)
    };

    static RenderedFile RenderPolicy(SemanticApplicationContext context, PolicyOperation operation, PolicyName name)
    {
        var (properties, isCommand, argument, subject) = operation.Inputs(context);
        var builder = context.CodeBuilder()
            .Namespace(context.PoliciesNamespace)
            .Using("Cratis.Arc.Authorization");
        var expression = operation.Authorization is { } authorization
            ? Authorization(authorization, context, properties, isCommand, argument, subject, operation.Id)
            : "true";
        var statePolicies = SemanticStatePolicyRendering.Referenced(operation.Authorization, context);
        builder.Summary("Enforces the effective Screenplay authorization of a modeled policy.")
            .OpenBlock(statePolicies.Count == 0
                ? $"public sealed class {name.ClassName} : global::Cratis.Arc.Authorization.IAuthorizationPolicy"
                : $"public sealed class {name.ClassName}(global::Cratis.Chronicle.ReadModels.IReadModels readModels) : global::Cratis.Arc.Authorization.IAuthorizationPolicy")
            .Line("/// <inheritdoc/>");
        if (statePolicies.Count > 0)
        {
            AppendStateAuthorization(builder, operation, context, expression, statePolicies);
        }
        else
        {
            AppendStatelessAuthorization(builder, operation, context, expression);
        }

        AppendModuleInitializer(builder, operation, context, name);
        return new(Path.Combine(context.PoliciesFolder, $"{name.ClassName}.cs"), builder.ToString()) { Sources = [.. SemanticPolicyNames.Owners(context, name)] };
    }

    // Each state policy reads its models first and is unavailable, so denies, when a key, an instance or the read is missing.
    static void AppendStateAuthorization(CSharpCodeBuilder builder, PolicyOperation operation, SemanticApplicationContext context, string expression, IReadOnlyList<(SemanticPolicy Policy, SemanticPolicyReference Reference)> statePolicies)
    {
        var (properties, isCommand, argument, _) = operation.Inputs(context);
        builder.OpenBlock(AuthorizeSignature.Replace("public global", "public async global", StringComparison.Ordinal));
        AppendCallerQueryGuard(builder, operation, context, "false");
        builder.Line("#pragma warning disable CA1031 // A failing read denies the policy: it fails closed.");
        foreach (var (policy, reference) in statePolicies)
        {
            SemanticStatePolicyRendering.Preamble(builder, policy, reference, context, properties, isCommand, argument);
        }

        builder.Line("#pragma warning restore CA1031");
        if (HasOpaquePolicy(operation, context))
        {
            builder.Line("var unavailable = false;")
                .Line($"var allowed = {expression};")
                .Line("return allowed && !unavailable;");
        }
        else
        {
            builder.Line($"return {expression};");
        }

        builder.EndBlock();
    }

    static void AppendStatelessAuthorization(CSharpCodeBuilder builder, PolicyOperation operation, SemanticApplicationContext context, string expression)
    {
        var opaque = HasOpaquePolicy(operation, context);
        if (!opaque && operation.Query?.Argument?.Source is null)
        {
            builder.ExpressionMember(AuthorizeSignature, $"global::System.Threading.Tasks.ValueTask.FromResult({expression})");
            return;
        }

        builder.OpenBlock(AuthorizeSignature);
        AppendCallerQueryGuard(builder, operation, context, "global::System.Threading.Tasks.ValueTask.FromResult(false)");
        if (opaque)
        {
            // A reached opaque term that cannot be given its context denies the whole authorization.
            builder.Line("var unavailable = false;")
                .Line($"var allowed = {expression};")
                .Line("return global::System.Threading.Tasks.ValueTask.FromResult(allowed && !unavailable);");
        }
        else
        {
            builder.Line($"return global::System.Threading.Tasks.ValueTask.FromResult({expression});");
        }

        builder.EndBlock();
    }

    static bool HasOpaquePolicy(PolicyOperation operation, SemanticApplicationContext context) =>
        operation.Authorization is { } authorization && SemanticCratisAdmission.OpaquePolicies(authorization, context.Application.Policies).Any();

    static void AppendCallerQueryGuard(CSharpCodeBuilder builder, PolicyOperation operation, SemanticApplicationContext context, string denied)
    {
        if (operation.Query?.Argument?.Source is { } source)
        {
            builder.Line($"if (!{Values(context)}.BindCallerQueryKey(context, {(source == SemanticQueryArgumentSource.IdentityId ? "true" : "false")})) return {denied};");
        }
    }

    // Arc strips guest roles and claims. Preserve this policy's exact anonymous opt-in.
    static void AppendModuleInitializer(CSharpCodeBuilder builder, PolicyOperation operation, SemanticApplicationContext context, PolicyName name)
    {
        var (properties, _, _, subject) = operation.Inputs(context);
        var anonymous = operation.Query?.Argument?.Source is null && operation.Authorization is { } authorization &&
            AllowsGuest(authorization, context, properties, subject) ? ", evaluatesAnonymous: true" : string.Empty;
        var registration = context.Domain.Count == 0 ? "Registration" : $"global::{context.RootNamespace}.GeneratedPolicies.Registration";
        var policyName = CSharpCodeBuilder.StringLiteral(PolicyName(context, operation.Id));
        builder.BlankLine()
            .Line("// Module initialization registers a known generated policy, without assembly scanning.")
            .Line("#pragma warning disable CA2255 // Generated application registration is intentionally initialized at module load.")
            .Line("[global::System.Runtime.CompilerServices.ModuleInitializer]")
            .OpenBlock("internal static void InitializeGeneratedAuthorization()")
            .Line($"{registration}.Add({policyName}, services => services.AddArcAuthorizationPolicy<{name.ClassName}>({policyName}{anonymous}));")
            .EndBlock()
            .Line("#pragma warning restore CA2255")
            .EndBlock();
    }

    static void AppendRegistration(CSharpCodeBuilder builder) =>
        builder.Summary("Registers every generated authorization policy with Arc.")
            .OpenBlock("public static partial class Registration")
            .Line("static readonly global::System.Collections.Generic.List<(string Name, global::System.Action<global::Microsoft.Extensions.DependencyInjection.IServiceCollection> Apply)> _policies = [];")
            .BlankLine()
            .ExpressionMember("internal static void Add(string name, global::System.Action<global::Microsoft.Extensions.DependencyInjection.IServiceCollection> apply)", "_policies.Add((name, apply))")
            .BlankLine()
            .OpenBlock("static partial void RegisterGenerated(global::Microsoft.Extensions.DependencyInjection.IServiceCollection services)")
            .OpenBlock("foreach (var policy in _policies.OrderBy(policy => policy.Name, global::System.StringComparer.Ordinal))")
            .Line("policy.Apply(services);")
            .EndBlock().EndBlock().EndBlock().BlankLine();

    // Reflection is limited to the declared public property path, using ordinal names. Missing values
    // deny; an empty-string text target matches an empty claim. Uuid, Date and DateTime targets must be canonical.
    static void AppendClaimMatching(CSharpCodeBuilder builder) =>
        builder.Summary("Evaluates policy claim targets and three-valued authorization expressions.")
            .OpenBlock("internal static partial class PolicyValues")
            .Summary("Matches a claim against the target using ordinal value comparison.")
            .Parameter("context", "The authorization context.").Parameter("claim", "The claim type.").Parameter("target", "The expected claim value.")
            .Returns("Whether a matching claim exists; false when the target is missing.")
            .ExpressionMember(
                "public static bool Match(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, string claim, string? target)",
                "target is not null && context.Principal.Claims.Any(value => global::System.String.Equals(value.Type, claim, global::System.StringComparison.OrdinalIgnoreCase) && global::System.String.Equals(value.Value, target, global::System.StringComparison.Ordinal))");

    // The caller's identifier is the subject the identity provider gave, as the generated MemberIdentity reads it. An application that
    // declares another resolution implements ResolveCallerId; a principal with no identifier, or two that disagree, has none, and a
    // policy that compares with it is unavailable, so it denies.
    static void AppendCallerId(CSharpCodeBuilder builder) =>
        builder.Summary("Lets an application declare how the caller's identifier is read from the authorized principal.")
            .Parameter("context", "The authorization context.").Parameter("identifier", "The identifier, left unset to use the default resolution.")
            .Line("static partial void ResolveCallerId(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, ref string? identifier);")
            .BlankLine()
            .Summary("Reads the caller's identifier from the authorized principal.")
            .Parameter("context", "The authorization context.")
            .Returns("The identifier, or null when the principal carries none.")
            .OpenBlock("public static string? CallerId(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context)")
            .Line("string? identifier = null;")
            .Line("ResolveCallerId(context, ref identifier);")
            .Line("if (identifier is null)")
            .Line("{")
            .Line("    foreach (var type in new[] { \"urn:cratis:identity:subject\", global::System.Security.Claims.ClaimTypes.NameIdentifier, \"sub\" })")
            .Line("    {")
            .Line("        var values = context.Principal.Claims.Where(claim => claim.Type == type && claim.Value.Length > 0).Select(claim => claim.Value).Distinct(global::System.StringComparer.Ordinal).ToArray();")
            .Line("        if (values.Length == 1) { identifier = values[0]; break; }")
            .Line("        if (values.Length > 1) return null;")
            .Line("    }")
            .Line("}")
            .Line("return string.IsNullOrEmpty(identifier) ? null : identifier;")
            .EndBlock().BlankLine();

    static void AppendCallerUserName(CSharpCodeBuilder builder) =>
        builder.OpenBlock("internal static string? CallerUserName(global::System.Security.Claims.ClaimsPrincipal? principal)")
            .Line("if (principal?.Identity?.IsAuthenticated != true) return null;")
            .Line("var names = principal.Identities.Where(identity => identity.IsAuthenticated).SelectMany(identity =>")
            .Line("{")
            .Line("    var type = identity.FindFirst(identity.NameClaimType) is null ? \"preferred_username\" : identity.NameClaimType;")
            .Line("    return identity.FindAll(type).Select(claim => claim.Value);")
            .Line("}).Distinct(global::System.StringComparer.Ordinal).ToArray();")
            .Line("return names is [var name] && !global::System.String.IsNullOrWhiteSpace(name) ? name : null;")
            .EndBlock().BlankLine();

    // Narrowing mirrors the sandbox's SemanticCallers without changing caller resolution for operation authorization.
    static void AppendNarrowingCallerId(CSharpCodeBuilder builder) =>
        builder.OpenBlock("internal static string? NarrowingCallerId(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context)")
            .Line("if (context.Principal.Identity?.IsAuthenticated != true) return null;")
            .Line("string? identifier = null;")
            .Line("ResolveCallerId(context, ref identifier);")
            .Line("if (identifier is not null) return global::System.String.IsNullOrWhiteSpace(identifier) ? null : identifier;")
            .Line("var claimTypes = new[] { \"urn:cratis:identity:subject\", global::System.Security.Claims.ClaimTypes.NameIdentifier, \"sub\" };")
            .Line("var identifiers = context.Principal.Identities.Where(identity => identity.IsAuthenticated).SelectMany(identity =>")
            .Line("{")
            .Line("    var deciding = claimTypes.FirstOrDefault(type => identity.FindFirst(type) is not null);")
            .Line("    return deciding is null ? global::System.Linq.Enumerable.Empty<string>() : identity.FindAll(deciding).Select(claim => claim.Value);")
            .Line("}).Distinct(global::System.StringComparer.Ordinal).ToArray();")
            .Line("return identifiers is [var value] && !global::System.String.IsNullOrWhiteSpace(value) ? value : null;")
            .EndBlock().BlankLine();

    // Always emit Screenplay's three-valued helpers: shared bytes never depend on selected operations.
    // Missing targets stay unknown under negation; only a definite true allows.
    static void AppendThreeValuedHelpers(CSharpCodeBuilder builder) =>
        builder.Summary("Matches a claim while preserving an unknown target.")
            .Parameter("context", "The authorization context.").Parameter("claim", "The claim type.").Parameter("target", "The expected claim value.")
            .Returns("The claim comparison, or null when the target is missing.")
            .ExpressionMember(
                "public static bool? Truth(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, string claim, string? target)",
                "target is null ? null : Match(context, claim, target)")
            .Summary("Negates a policy value while preserving unknown.")
            .Parameter("value", "The policy value.").Returns("The negated value, or null for unknown.")
            .ExpressionMember("public static bool? Not(bool? value)", "value is null ? null : !value.Value")
            .Summary("Combines policy values using three-valued conjunction.")
            .Parameter("left", "The left policy value.").Parameter("right", "The right policy value.").Returns("The conjunction, preserving unknown unless either value is false.")
            .ExpressionMember("public static bool? And(bool? left, bool? right)", "(left, right) switch { (false, _) or (_, false) => false, (true, true) => true, _ => null }")
            .Summary("Combines policy values using three-valued disjunction.")
            .Parameter("left", "The left policy value.").Parameter("right", "The right policy value.").Returns("The disjunction, preserving unknown unless either value is true.")
            .ExpressionMember("public static bool? Or(bool? left, bool? right)", "(left, right) switch { (true, _) or (_, true) => true, (false, false) => false, _ => null }");

    static void AppendCanonicalTargets(CSharpCodeBuilder builder) =>
        builder.Summary("Resolves a canonical UUID policy target.")
            .Parameter("value", "The target value.").Returns("The canonical UUID text, or null for an unsupported value.")
            .OpenBlock("public static string? Uuid(object? value)")
            .Line("if (value is global::System.Guid uuid) return uuid.ToString(\"D\");")
            .Line("if (value is string text && global::System.Guid.TryParseExact(text, \"D\", out var parsed) &&")
            .Line("    global::System.String.Equals(text, parsed.ToString(\"D\"), global::System.StringComparison.Ordinal)) return text;")
            .Line("return null;")
            .EndBlock()
            .Summary("Resolves a canonical calendar-date policy target.")
            .Parameter("value", "The target value.").Returns("The canonical date text, or null for an unsupported value.")
            .OpenBlock("public static string? Date(object? value)")
            .Line("if (value is global::System.DateOnly date) return date.ToString(\"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture);")
            .Line("if (value is string text && global::System.DateOnly.TryParseExact(text, \"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out _)) return text;")
            .Line("return null;")
            .EndBlock()
            .Summary("Resolves a canonical date-time policy target.")
            .Parameter("value", "The target value.").Returns("The round-trip date-time text, or null for an unsupported value.")
            .OpenBlock("public static string? DateTime(object? value)")
            .Line("if (value is global::System.DateTimeOffset instant) return instant.Offset == global::System.TimeSpan.Zero ? instant.UtcDateTime.ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture) : instant.ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture);")
            .Line("if (value is string text && global::System.DateTimeOffset.TryParseExact(text, \"O\", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.RoundtripKind, out var parsed) &&")
            .Line("    global::System.String.Equals(text, DateTime(parsed), global::System.StringComparison.Ordinal)) return text;")
            .Line("return null;")
            .EndBlock();

    static void AppendValueResolution(CSharpCodeBuilder builder) =>
        builder.Summary("Resolves a primitive or concept policy target without coercing unsupported types.")
            .Parameter("value", "The target value.")
            .Parameter("uuidTarget", "Whether the target requires canonical UUID text.")
            .Parameter("dateTarget", "Whether the target requires canonical date text.")
            .Parameter("dateTimeTarget", "Whether the target requires canonical date-time text.")
            .Returns("The target text, or null when unavailable or unsupported.")
            .OpenBlock("public static string? Value(object? value, bool uuidTarget = false, bool dateTarget = false, bool dateTimeTarget = false)")
            .Line("if (value is string text) return dateTarget ? Date(text) : dateTimeTarget ? DateTime(text) : uuidTarget ? Uuid(text) : text;")
            .Line("if (value is global::System.DateOnly) return dateTarget ? Date(value) : null;")
            .Line("if (value is global::System.DateTimeOffset) return dateTimeTarget ? DateTime(value) : null;")
            .Line("if (value is global::System.Guid uuid) return dateTarget || dateTimeTarget ? null : Uuid(uuid);")
            .Line("if (value is null) return null;")
            .Line("var type = value.GetType();")
            .Line("if (!InheritsSupportedConcept(type)) return null;")
            .Line("return Value(type.GetProperty(\"Value\", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.Public)?.GetValue(value), uuidTarget, dateTarget, dateTimeTarget);")
            .EndBlock()
            .OpenBlock("static bool InheritsSupportedConcept(global::System.Type type)")
            .Line("for (var current = type.BaseType; current is not null; current = current.BaseType)")
            .Line("{")
            .Line("    if (current.IsGenericType && current.GenericTypeArguments.Length == 1 && (current.GenericTypeArguments[0] == typeof(string) || current.GenericTypeArguments[0] == typeof(global::System.Guid) || current.GenericTypeArguments[0] == typeof(global::System.DateOnly) || current.GenericTypeArguments[0] == typeof(global::System.DateTimeOffset)) &&")
            .Line("        (current.GetGenericTypeDefinition() == typeof(global::Cratis.Concepts.ConceptAs<>) || current.GetGenericTypeDefinition() == typeof(global::Cratis.Chronicle.Events.EventSourceId<>))) return true;")
            .Line("}")
            .Line("return false;")
            .EndBlock();

    static void AppendPathResolution(CSharpCodeBuilder builder, bool callerKeys)
    {
        builder.Summary("Resolves a declared public-property path as a policy target.")
            .Parameter("value", "The object owning the path.").Parameter("path", "The dot-separated public-property path.")
            .Parameter("uuidTarget", "Whether the target requires canonical UUID text.")
            .Parameter("dateTarget", "Whether the target requires canonical date text.")
            .Parameter("dateTimeTarget", "Whether the target requires canonical date-time text.")
            .Returns("The target text, or null when the path is unavailable or unsupported.")
            .OpenBlock("public static string? Path(object? value, string path, bool uuidTarget = false, bool dateTarget = false, bool dateTimeTarget = false)")
            .Line("foreach (var segment in path.Split('.'))")
            .Line("{")
            .Line("    if (value is null) return null;")
            .Line("    value = value.GetType().GetProperty(segment, global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.Public)?.GetValue(value);")
            .Line("}")
            .Line("return Value(value, uuidTarget, dateTarget, dateTimeTarget);")
            .EndBlock()
            .Summary("Resolves a declared query argument or its public-property path as a policy target.")
            .Parameter("context", "The query authorization context.").Parameter("argument", "The declared query argument name.")
            .Parameter("path", "The target path beginning with the argument name.")
            .Parameter("uuidTarget", "Whether the target requires canonical UUID text.")
            .Parameter("dateTarget", "Whether the target requires canonical date text.")
            .Parameter("dateTimeTarget", "Whether the target requires canonical date-time text.")
            .Returns("The target text, or null when the query argument is unavailable or unsupported.")
            .OpenBlock("public static string? Query(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, string argument, string path, bool uuidTarget = false, bool dateTarget = false, bool dateTimeTarget = false)");
        if (callerKeys)
        {
            builder.Line("if (context.Target.IsDefined(typeof(CallerSourcedQueryAttribute), false))")
                .Line("    return path == argument && context.Resource is global::Cratis.Arc.Queries.QueryContext { SubscriptionScope: string callerKey } ? Value(callerKey, uuidTarget, dateTarget, dateTimeTarget) : null;");
        }

        builder.Line("if (context.Target is not global::System.Reflection.MethodInfo method || !method.GetParameters().Any(parameter => string.Equals(parameter.Name, argument, global::System.StringComparison.Ordinal)) ||")
            .Line("    context.Resource is not global::Cratis.Arc.Queries.QueryContext { Arguments: { } arguments } || !arguments.TryGetValue(argument, out var key)) return null;")
            .Line("return path == argument ? Value(key, uuidTarget, dateTarget, dateTimeTarget) : Path(key, path[(argument.Length + 1)..], uuidTarget, dateTarget, dateTimeTarget);")
            .EndBlock();
    }

    static SemanticPolicyCondition ConditionOf(SemanticApplicationContext context, SemanticPolicyReference reference) =>
        context.Application.Policies.Single(policy => policy.Name == reference.Name).Condition;

    static string ReferenceTerm(SemanticPolicyCondition condition, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, bool command, string argument, string subject) =>
        Negates(condition)
            ? $"({Truth(condition, context, properties, command, argument, subject)} == true)"
            : Condition(condition, context, properties, command, argument, subject);

    static bool? GuestClaimTruth(SemanticClaimCondition claim, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, string subject) =>
        claim.TargetKind == SemanticClaimTargetKind.Literal || IsTextual(SemanticClaimTargets.Primitive(context, SemanticClaimTargets.Property(context, properties, claim.TargetKind == SemanticClaimTargetKind.Subject ? subject : claim.Value!)))
            ? false
            : null;

    static bool IsTextual(SemanticPrimitiveType primitive) =>
        primitive is SemanticPrimitiveType.Text or SemanticPrimitiveType.Uuid or SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime;

    static string Claim(SemanticClaimCondition claim, SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, bool command, string argument, string subject, bool truth = false)
    {
        var primitive = claim.TargetKind == SemanticClaimTargetKind.Literal ? SemanticPrimitiveType.Text :
            SemanticClaimTargets.Primitive(context, SemanticClaimTargets.Property(context, properties, claim.TargetKind == SemanticClaimTargetKind.Subject ? subject : claim.Value!));

        // A number or Boolean is never a claim value. Two-valued rendering denies it outright; three-valued rendering
        // makes it unknown, so a negation over it can never allow, whatever a transport supplies at run time.
        if (primitive is SemanticPrimitiveType.WholeNumber or SemanticPrimitiveType.DecimalNumber or SemanticPrimitiveType.Boolean)
        {
            return truth ? "null" : "false";
        }

        var targetType = TargetTypeSuffix(primitive);
        var target = claim.TargetKind switch
        {
            SemanticClaimTargetKind.Literal => Literal(claim.Value!),
            SemanticClaimTargetKind.Artifact when command => CommandPathTarget(context, properties, claim.Value!, targetType),
            SemanticClaimTargetKind.Artifact => $"{Values(context)}.Query(context, {Literal(argument)}, {Literal(QueryPath(claim.Value!))}{targetType})",
            SemanticClaimTargetKind.Subject => SubjectTarget(context, properties, command, argument, subject, targetType),
            _ => throw UnsupportedSemanticRendering.For(nameof(SemanticClaimTargetKind), claim.TargetKind)
        };
        return $"{Values(context)}.{(truth ? "Truth" : "Match")}(context, {Literal(claim.Claim)}, {target})";
    }

    static string TargetTypeSuffix(SemanticPrimitiveType primitive) => primitive switch
    {
        SemanticPrimitiveType.Uuid => ", true",
        SemanticPrimitiveType.Date => ", dateTarget: true",
        SemanticPrimitiveType.DateTime => ", dateTimeTarget: true",
        _ => string.Empty
    };

    static string CommandPathTarget(SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, string path, string targetType) =>
        $"{Values(context)}.Path((context.Resource as global::Cratis.Arc.Commands.CommandContext)?.Command, {Literal(context.MemberNames.PropertyPath(properties, path))}{targetType})";

    static string SubjectTarget(SemanticApplicationContext context, IReadOnlyList<SemanticProperty> properties, bool command, string argument, string subject, string targetType) => command
        ? CommandPathTarget(context, properties, subject, targetType)
        : $"{Values(context)}.Query(context, {Literal(argument)}, {Literal(argument)}{targetType})";

    static string Values(SemanticApplicationContext context) => context.Domain.Count == 0
        ? "PolicyValues"
        : $"global::{context.RootNamespace}.GeneratedPolicies.PolicyValues";

    static string PascalPath(string path) => string.Join('.', path.Split('.').Select(Identifiers.ToPascalCase));

    static string QueryPath(string path) => path.Split('.') is { Length: > 1 } parts
        ? $"{Identifiers.ToCamelCase(parts[0])}.{PascalPath(string.Join('.', parts.Skip(1)))}"
        : Identifiers.ToCamelCase(path);

    static string Literal(string value) => JsonSerializer.Serialize(value);
}
