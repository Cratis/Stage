// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Policies;

/// <summary>
/// Names the generated authorization policies after the modeled policy they enforce.
/// </summary>
/// <remarks>
/// <para>
/// The names are a pure function of the whole application model, never of the selected scope, so a scoped
/// render and an application render agree on every name and on the bytes of every shared policy file.
/// </para>
/// <para>
/// Operations that bind a modeled policy name to the same effective authorization share one class named
/// NamePolicy whose policy name is Name. When one name is bound to different effective
/// authorizations (for example because the policy reads a different subject), every operation of that name is
/// qualified as NameForOperation, adding feature path segments only when that is still ambiguous.
/// No hashes are used. Trade-off: modeling an operation that binds a name differently renames the existing
/// users of that name the next time their scope is rendered; the attribute and the class move together.
/// </para>
/// </remarks>
internal static class SemanticPolicyNames
{
    static readonly ConditionalWeakTable<SemanticApplicationContext, IReadOnlyDictionary<SemanticId, PolicyName>> _cache = [];

    /// <summary>
    /// Gets the generated name of every explicitly authorized operation of the application.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>The policy names by operation identity.</returns>
    public static IReadOnlyDictionary<SemanticId, PolicyName> For(SemanticApplicationContext context) =>
        _cache.GetValue(context, Compute);

    /// <summary>
    /// Gets policy bindings whose generated names collide and must be refused by admission.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>The conflicts in generated class-name order of discovery.</returns>
    public static ImmutableArray<ConflictingPolicyBindings> Conflicts(SemanticApplicationContext context) =>
    [
        .. For(context).Values.GroupBy(name => name.ClassName, StringComparer.Ordinal)
            .Where(group => group.Select(name => name.Sources).Distinct().Count() > 1)
            .Select(group => new ConflictingPolicyBindings([.. group.SelectMany(name => Owners(context, name)).Distinct()], group.First().Name))
    ];

    /// <summary>
    /// Gets the policy name Arc knows an operation's policy by, including the domain placement.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="operation">The explicitly authorized operation.</param>
    /// <returns>The policy name used in the authorize attribute and the registration.</returns>
    public static string PolicyNameOf(SemanticApplicationContext context, SemanticId operation) =>
        string.Join('.', context.Domain.Append(For(context)[operation].Name));

    /// <summary>
    /// Gets the policy name Arc knows the policy of a rehearsal by: the one a caller satisfies to select it, or to override availability in it.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="rehearsal">The name of the rehearsal.</param>
    /// <param name="overrides">Whether the policy is the one of the rehearsal's availability overrides.</param>
    /// <returns>The policy name used in the rehearsal registration and the policy registration.</returns>
    public static string PolicyNameOfRehearsal(SemanticApplicationContext context, string rehearsal, bool overrides) =>
        PolicyNameOf(context, RehearsalOperationId(rehearsal, overrides));

    /// <summary>
    /// Gets the semantic owners of a generated policy: the authorized commands and queries, and the application for a rehearsal.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="name">The generated policy name.</param>
    /// <returns>The owners, in ordinal order without repeats.</returns>
    public static IReadOnlyList<SemanticId> Owners(SemanticApplicationContext context, PolicyName name)
    {
        var rehearsals = RehearsalOperations(context).Select(operation => operation.Id).ToHashSet();
        return [.. name.Sources.Select(source => rehearsals.Contains(source) ? context.Application.Id : source).Distinct()];
    }

    /// <summary>
    /// Gets the policies the rehearsals of the application name: the one a caller satisfies to select a rehearsal, and the one
    /// to override availability in it. They render like the policy of a command or query, over the caller alone.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>The policy operations of the rehearsals, in operation identity order.</returns>
    public static IReadOnlyList<PolicyOperation> RehearsalOperations(SemanticApplicationContext context) =>
    [
        .. (context.Application.Rehearsals.IsDefault ? [] : context.Application.Rehearsals)
            .SelectMany(rehearsal => new[]
            {
                (rehearsal.Name, rehearsal.Policy, Overrides: false),
                (rehearsal.Name, rehearsal.Overrides?.Policy, Overrides: true)
            })
            .Where(access => access.Policy is not null)
            .Select(access => new PolicyOperation(RehearsalOperationId(access.Name, access.Overrides), access.Name, new SemanticPolicyReference(access.Policy!), null, null, null)
            {
                Rehearsal = new(access.Name, access.Overrides)
            })
            .OrderBy(operation => operation.Id.ToString(), StringComparer.Ordinal)
    ];

    /// <summary>
    /// Gets the explicitly authorized operations of the slices.
    /// </summary>
    /// <param name="slices">The slices.</param>
    /// <param name="policies">The application's policies.</param>
    /// <returns>The explicitly authorized operations, in operation identity order.</returns>
    public static IReadOnlyList<PolicyOperation> Operations(IEnumerable<LocatedSemanticSlice> slices, IEnumerable<SemanticPolicy> policies) =>
    [
        .. slices.SelectMany(located => located.Slice.Commands.Where(command => command.Authorization is not null)
                .Select(command => new PolicyOperation(command.Id, command.Name, command.Authorization, located, command, null)))
            .Concat(slices.SelectMany(located => located.Slice.Queries.Where(query => query.Authorization is not null || query.Argument?.Source is not null)
                .Select(query => new PolicyOperation(query.Id, query.Name, query.Authorization, located, null, query))))
            .OrderBy(operation => operation.Id.ToString(), StringComparer.Ordinal)
    ];

    static IReadOnlyDictionary<SemanticId, PolicyName> Compute(SemanticApplicationContext context)
    {
        var operations = Operations(context.AllSlices, context.Application.Policies).Concat(RehearsalOperations(context)).ToArray();
        var bases = operations.ToDictionary(operation => operation.Id, operation => Base(operation.Authorization));
        var signatures = operations.ToDictionary(operation => operation.Id, operation => Signature(context, operation));
        var result = new Dictionary<SemanticId, PolicyName>();
        var qualified = new List<PolicyOperation>();
        var plain = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in operations.GroupBy(operation => bases[operation.Id], StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            if (group.Select(operation => signatures[operation.Id]).Distinct(StringComparer.Ordinal).Count() == 1)
            {
                var sources = group.Select(operation => operation.Id).ToArray();
                plain.Add(group.Key);
                foreach (var operation in group)
                {
                    result[operation.Id] = new($"{group.Key}Policy", group.Key, sources);
                }
            }
            else
            {
                qualified.AddRange(group);
            }
        }

        var levels = qualified.ToDictionary(operation => operation.Id, _ => 0);
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var collision in qualified.GroupBy(operation => Qualified(bases[operation.Id], operation, levels[operation.Id]), StringComparer.Ordinal)
                .Where(group => group.Count() > 1 || plain.Contains(group.Key)))
            {
                foreach (var operation in collision.Where(operation => levels[operation.Id] < MaximumLevel(operation)))
                {
                    levels[operation.Id]++;
                    changed = true;
                }
            }
        }

        foreach (var operation in qualified)
        {
            var name = Qualified(bases[operation.Id], operation, levels[operation.Id]);
            result[operation.Id] = new($"{name}Policy", name, [operation.Id]);
        }

        // Keep naming total even when qualification is exhausted. Admission reports these collisions before
        // artifacts can be returned, while generated-type and typed-context lookups can still use the map.
        return result;
    }

    // Levels 1 to the feature count add outer features, the next adds the module, the next the slice, and the last
    // says whether the operation is a command or a query.
    // A rehearsal's policy is qualified once, by the rehearsal it guards.
    static int MaximumLevel(PolicyOperation operation) => operation.Located is { } located ? located.FeaturePath.Count + 3 : 1;

    // The identity a rehearsal's policy is named by. A rehearsal is not a semantic part of its own, so the identity is derived from its name.
    static SemanticId RehearsalOperationId(string rehearsal, bool overrides) =>
        SemanticId.Create(SemanticKind.Application, $"rehearsal:{rehearsal}{(overrides ? ":overrides" : string.Empty)}");

    // Level 0 is the operation name; each further level qualifies it further, see MaximumLevel.
    static string Qualified(string name, PolicyOperation operation, int level)
    {
        if (operation.Rehearsal is { } rehearsal)
        {
            return level == 0 ? name : $"{name}For{GeneratedPascalCase.From(rehearsal.Name)}Rehearsal{(rehearsal.Overrides ? "Overrides" : string.Empty)}";
        }

        var segments = Segments(operation, level);
        var kind = level >= MaximumLevel(operation) ? Kind(operation) : string.Empty;

        return $"{name}For{string.Concat(segments.Select(GeneratedPascalCase.From))}{GeneratedPascalCase.From(operation.Name)}{kind}";
    }

    static string Kind(PolicyOperation operation) => operation.Command is not null ? "Command" : "Query";

    static IEnumerable<string> Segments(PolicyOperation operation, int level)
    {
        var located = operation.Located!;
        var features = located.FeaturePath;
        if (level == 0)
        {
            return [];
        }

        if (level <= features.Count)
        {
            return features.Skip(features.Count - level).Select(feature => feature.Name);
        }

        return level == features.Count + 1
            ? [located.Module.Name, .. features.Select(feature => feature.Name)]
            : [located.Module.Name, .. features.Select(feature => feature.Name), located.Slice.Name];
    }

    static string Base(SemanticAuthorization? authorization) => authorization switch
    {
        SemanticPolicyReference reference => GeneratedPascalCase.From(reference.Name),
        SemanticLogicalAuthorization { Operator: SemanticLogicalOperator.And } logical => $"{Base(logical.Left)}And{Base(logical.Right)}",
        SemanticLogicalAuthorization { Operator: SemanticLogicalOperator.Or } logical => $"{Base(logical.Left)}Or{Base(logical.Right)}",
        null => "CallerQueryKey",
        _ => "Authorization"
    };

    // The effective signature is the rendered authorization and anonymous opt-in, without the class name. An opaque
    // term is a per-site body, so it never matches another operation. Naming must be total: an operation that
    // admission refuses is given a signature of its own and is reported by admission, not here.
    static string Signature(SemanticApplicationContext context, PolicyOperation operation)
    {
        try
        {
            var (properties, isCommand, argument, subject) = operation.Inputs(context);
            var expression = operation.Authorization is { } authorization
                ? SemanticPolicyArtifactRenderer.Authorization(authorization, context, properties, isCommand, argument, subject, operation.Id, naming: true)
                : "true";
            var guest = operation.Authorization is { } policy && SemanticPolicyArtifactRenderer.AllowsGuest(policy, context, properties, subject);
            var source = operation.Query?.Argument?.Source;
            return source is null ? $"{expression}|{guest}" : $"{expression}|caller:{source}";
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or ArgumentException or UnsupportedSemanticRendering or InvalidTypedContext)
        {
            return $"unrenderable:{operation.Id}";
        }
    }
}

/// <summary>
/// The generated name of the policy that guards one operation.
/// </summary>
/// <param name="ClassName">The policy class name.</param>
/// <param name="Name">The modeled policy name, before the domain placement.</param>
/// <param name="Sources">The operations that share the class, in ordinal order.</param>
internal sealed record PolicyName(string ClassName, string Name, IReadOnlyList<SemanticId> Sources);

/// <summary>
/// The rehearsal a policy operation guards.
/// </summary>
/// <param name="Name">The name of the rehearsal.</param>
/// <param name="Overrides">Whether the policy guards the rehearsal's availability overrides rather than selecting it.</param>
internal sealed record PolicyRehearsal(string Name, bool Overrides);

/// <summary>
/// An explicitly authorized command, query or rehearsal and what its policy is rendered from.
/// </summary>
/// <param name="Id">The operation identity.</param>
/// <param name="Name">The modeled operation name.</param>
/// <param name="Authorization">The effective authorization.</param>
/// <param name="Located">The slice that declares the operation, or <see langword="null"/> for a rehearsal.</param>
/// <param name="Command">The command, when the operation is one.</param>
/// <param name="Query">The query, when the operation is one.</param>
internal sealed record PolicyOperation(
    SemanticId Id,
    string Name,
    SemanticAuthorization? Authorization,
    LocatedSemanticSlice? Located,
    SemanticCommand? Command,
    SemanticKeyedQuery? Query)
{
    /// <summary>
    /// Gets the rehearsal the policy guards, or <see langword="null"/> for a command or query.
    /// </summary>
    public PolicyRehearsal? Rehearsal { get; init; }

    /// <summary>
    /// Gets what the authorization expression reads from the operation.
    /// </summary>
    /// <param name="context">The application declaring the policy.</param>
    /// <returns>The properties, whether it is a command, the query argument variable and the subject name.</returns>
    /// <remarks>A rehearsal supplies nothing: its policy decides over the caller alone.</remarks>
    public (IReadOnlyList<SemanticProperty> Properties, bool IsCommand, string Argument, string Subject) Inputs(SemanticApplicationContext context)
    {
        if (Rehearsal is not null)
        {
            return ([], false, string.Empty, string.Empty);
        }

        if (Command is not null)
        {
            var subject = SemanticAnonymousAccess.IsAnonymous(Authorization, context.Application.Policies)
                ? string.Empty
                : Command.Properties.Single(property => property.IsIdentifier).Name;
            return (Command.Properties, true, string.Empty, subject);
        }

        var argument = Query!.Argument;
        return (argument is null ? [] : [new(argument.Id, argument.Name, argument.Type, false)],
            false,
            argument is null ? string.Empty : Identifiers.ToCamelCase(argument.Name),
            argument?.Name ?? string.Empty);
    }
}
