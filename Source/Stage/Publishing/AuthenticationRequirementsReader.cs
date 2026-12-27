// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Publishing;

/// <summary>
/// Derives the sign-in requirements from the policies the model applies to its operations.
/// </summary>
/// <remarks>
/// A policy that narrows a query is listed, because the caller needs its roles and claims to see rows. It does not make sign-in
/// required: narrowing removes rows and never refuses a caller.
/// </remarks>
internal static class AuthenticationRequirementsReader
{
    internal static AuthenticationRequirements From(ExecutableSemanticModel model)
    {
        var policies = model.Application.Policies;
        var slices = SemanticModelWalker.Slices(model).Select(located => located.Slice).ToArray();
        var graphQueries = model.Application.GraphQueries.IsDefault ? [] : model.Application.GraphQueries;
        var applied = RequiringCaller(
            slices.SelectMany(slice => slice.Commands.Select(command => command.Authorization)
                .Concat(slice.Queries.Select(query => query.Authorization)))
                .Concat(graphQueries.Select(query => query.Authorization)),
            policies);
        var narrowing = RequiringCaller(slices.SelectMany(slice => slice.Queries.Select(query => query.Narrowing)), policies);

        var names = applied.Concat(narrowing).SelectMany(Names).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var roles = new SortedSet<string>(StringComparer.Ordinal);
        var claims = new SortedSet<(string Name, string? Value)>(Comparer<(string Name, string? Value)>.Create(
            (left, right) => (StringComparer.Ordinal.Compare(left.Name, right.Name), StringComparer.Ordinal.Compare(left.Value, right.Value)) switch
            {
                (0, var value) => value,
                (var name, _) => name
            }));
        var opaque = false;
        foreach (var name in names)
        {
            if (policies.FirstOrDefault(policy => policy.Name == name)?.Condition is { } condition)
            {
                Collect(condition, roles, claims, ref opaque);
            }
        }

        return new AuthenticationRequirements(
            applied.Length > 0,
            names,
            [.. roles],
            [.. claims.Select(claim => new ClaimRequirement(claim.Name, claim.Value))],
            opaque);
    }

    static SemanticAuthorization[] RequiringCaller(IEnumerable<SemanticAuthorization?> authorizations, IEnumerable<SemanticPolicy> policies) =>
        [.. authorizations.OfType<SemanticAuthorization>().Where(authorization => SemanticAnonymousAccess.RequiresCaller(authorization, policies))];

    static IEnumerable<string> Names(SemanticAuthorization authorization) => authorization switch
    {
        SemanticPolicyReference reference => [reference.Name],
        SemanticLogicalAuthorization logical => Names(logical.Left).Concat(Names(logical.Right)),
        _ => []
    };

    static void Collect(SemanticPolicyCondition condition, SortedSet<string> roles, SortedSet<(string Name, string? Value)> claims, ref bool opaque)
    {
        switch (condition)
        {
            case SemanticRoleCondition role:
                roles.Add(role.Role);
                break;
            case SemanticClaimCondition claim:
                claims.Add((claim.Claim, claim.Value));
                break;
            case SemanticGroupCondition group:
                claims.Add(("groups", group.Group));
                break;
            case SemanticOpaquePolicyCondition:
                opaque = true;
                break;
            case SemanticNotPolicyCondition not:
                Collect(not.Operand, roles, claims, ref opaque);
                break;
            case SemanticLogicalPolicyCondition logical:
                Collect(logical.Left, roles, claims, ref opaque);
                Collect(logical.Right, roles, claims, ref opaque);
                break;
        }
    }
}
