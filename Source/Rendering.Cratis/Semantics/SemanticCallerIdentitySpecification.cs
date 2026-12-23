// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Claims;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Decides how direct command specifications give the generated application the identity the reference evaluator records.</summary>
internal static class SemanticCallerIdentitySpecification
{
    internal const string UserNameClaim = "preferred_username";
    const string SubjectClaim = "sub";

    // The reference records the given identity; the generated command reads the principal, so the identity has to be on it.
    internal static SemanticSpecificationIdentity? Supplied(SemanticSpecification specification, SemanticCommand command) =>
        SemanticIdentityDetailSupport.UsesCausedBy(command) && !specification.ThenDenied && specification.GivenCaller is { Authenticated: true }
            ? specification.GivenIdentity
            : null;

    internal static (string Type, string Value)[] Claims(SemanticSpecificationIdentity identity) =>
        [(SubjectClaim, identity.Subject), (ClaimTypes.Name, identity.Name), (UserNameClaim, identity.UserName)];

    internal static string? Rejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticCommand command)
    {
        if (SemanticIdentityDetailSpecification.ScenarioRejection(context, specification, command) is { } scenario)
        {
            return scenario;
        }

        // A denied command records nothing and runs as the declared caller alone.
        if (specification.ThenDenied)
        {
            return null;
        }

        SemanticProducedEvent[] recording =
        [
            .. SemanticProductionSelection.Taken(context.Application, command, specification)
                .Where(produced => produced.Mappings.Any(mapping => SemanticIdentityDetailSupport.IsCausedBy(mapping.Source)))
        ];
        if (specification.GivenIdentity is null)
        {
            return recording.Length > 0 && specification.ThenErrors.IsEmpty
                ? "it needs 'given identity' to say what the caller's identity is."
                : null;
        }

        if (specification.GivenCaller is not { Authenticated: true } caller)
        {
            return recording.Length > 0
                ? "the generated application records an identity only for an authenticated caller; add 'given caller' with 'authenticated'."
                : null;
        }

        return PrincipalRejection(context, command, caller, Claims(specification.GivenIdentity)) ??
            UuidRejection(context, specification, recording);
    }

    // The added claims must neither contradict the declared caller nor change what anything else reads from the principal.
    static string? PrincipalRejection(SemanticApplicationContext context, SemanticCommand command, SemanticCaller caller, (string Type, string Value)[] added)
    {
        var undeclared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (type, value) in added)
        {
            SemanticCallerClaim[] declared = [.. caller.Claims.Where(claim => StringComparer.OrdinalIgnoreCase.Equals(claim.Type, type))];
            if (declared.Any(claim => !StringComparer.Ordinal.Equals(claim.Value, value)))
            {
                return $"'given caller' and 'given identity' declare different values for the '{type}' claim.";
            }

            if (declared.Length == 0) undeclared.Add(type);
        }

        if (SemanticIdentityDetailSupport.Uses(command) && command.Produces.SelectMany(SemanticIdentityDetailSupport.Mappings)
            .Any(detail => SemanticIdentityDetailAdmission.ClaimSource(context.Application, detail) is { } source && undeclared.Contains(source.Claim)))
        {
            return "'given identity' would supply a claim that an identity detail reads.";
        }

        if (ReferencedPolicies(context, command.Authorization).SelectMany(policy => Leaves(policy.Condition)).Any(condition => condition is SemanticOpaquePolicyCondition ||
            (condition is SemanticClaimCondition claim && undeclared.Contains(claim.Claim))))
        {
            return "'given identity' could change the authorization decision of the command's policy.";
        }

        return caller.Id is null && ReferencedPolicies(context, command.Authorization).Any(SemanticStatePolicyRendering.UsesCallerId)
            ? "a policy compares with the caller identifier, which 'given identity' would supply; declare it on 'given caller'."
            : null;
    }

    // The reference compares and validates text, while the generated event holds a parsed uuid.
    static string? UuidRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticProducedEvent[] recording)
    {
        var identity = specification.GivenIdentity!;
        foreach (var produced in recording)
        {
            foreach (var mapping in produced.Mappings)
            {
                if (mapping.Source is not SemanticEventContextExpression source || !SemanticIdentityDetailSupport.IsCausedBy(source) ||
                    (source.Type.Kind == SemanticTypeReferenceKind.Concept ? context.Concepts[source.Type.Target].Primitive : source.Type.Primitive) != SemanticPrimitiveType.Uuid)
                {
                    continue;
                }

                var value = source.Value switch
                {
                    SemanticEventContextValueKind.CausedBySubject => identity.Subject,
                    SemanticEventContextValueKind.CausedByName => identity.Name,
                    _ => identity.UserName
                };
                var canonical = Guid.TryParseExact(value, "D", out var id) && string.Equals(id.ToString("D", CultureInfo.InvariantCulture), value, StringComparison.Ordinal);
                if (!canonical && !specification.ThenErrors.IsEmpty)
                {
                    return $"the generated application and the reference evaluator would report {SemanticIdentityDetailSupport.MemberName(source.Value)} differently.";
                }

                if (canonical && specification.ThenEvents.Where(expected => expected.EventContract == produced.EventContract)
                    .SelectMany(expected => expected.Values)
                    .Any(expected => expected.TargetProperty == mapping.TargetProperty && expected.Value is SemanticTextValue text &&
                        text.Value != value && Guid.TryParse(text.Value, out var other) && other == id))
                {
                    return "the generated application and the reference evaluator would compare an expected identity value differently.";
                }
            }
        }

        return null;
    }

    static IEnumerable<SemanticPolicy> ReferencedPolicies(SemanticApplicationContext context, SemanticAuthorization? authorization) => authorization switch
    {
        SemanticPolicyReference reference => context.Application.Policies.Where(policy => policy.Name == reference.Name),
        SemanticLogicalAuthorization logical => ReferencedPolicies(context, logical.Left).Concat(ReferencedPolicies(context, logical.Right)),
        _ => []
    };

    static IEnumerable<SemanticPolicyCondition> Leaves(SemanticPolicyCondition condition) => condition switch
    {
        SemanticNotPolicyCondition not => Leaves(not.Operand),
        SemanticLogicalPolicyCondition logical => Leaves(logical.Left).Concat(Leaves(logical.Right)),
        _ => [condition]
    };
}
