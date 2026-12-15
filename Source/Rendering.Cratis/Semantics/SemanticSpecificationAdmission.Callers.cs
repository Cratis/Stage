// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Checks caller fixtures and supported specification actions.
/// </summary>
internal static partial class SemanticSpecificationAdmission
{
    // The command scenario evaluates the generated Arc policy with the fixture's principal.
    // A lowered reaction invocation may deliberately have no caller, even for a denial.
    internal static bool HasRenderableCallerAndCommand(
        SemanticApplicationContext context,
        SemanticSpecification specification,
        out SemanticCommand? command,
        bool reactionInvocation = false)
    {
        command = null;
        return specification.When is not null &&
            context.Commands.TryGetValue(specification.When.Command, out command) &&
            specification.GivenCaller?.Claims.Any(claim => SemanticCratisAdmission.IsRoleClaim(claim.Type)) != true &&
            HasRenderableCommandDenial(context, specification, command, reactionInvocation) &&
            specification.ThenQueries.All(_ => context.Queries.TryGetValue(_.Query, out var query) &&
                (!IsProtected(context, query) || specification.GivenCaller is not null));
    }

    internal static bool CanDenyQueryOnly(SemanticSpecification specification, SemanticApplicationContext context) =>
        specification.When is null && specification.WhenAppended is null && specification.ThenDenied &&
        (specification.GivenCaller is not { } caller || !caller.Claims.Any(claim => SemanticCratisAdmission.IsRoleClaim(claim.Type))) &&
        specification.GivenEvents.IsEmpty && specification.GivenReadModels.IsEmpty &&
        specification.ThenEvents.IsEmpty && specification.ThenReadModels.IsEmpty && specification.ThenErrors.IsEmpty &&
        specification.ThenQueries.Length == 1 && specification.ThenQueries[0].Results.IsEmpty &&
        HasProtectedQueryWithRenderableKey(specification.ThenQueries[0], context) &&
        (specification.GivenCaller is not null || context.Queries[specification.ThenQueries[0].Query].Argument?.Source is not null);

    internal static bool CanSeedQueryOnly(SemanticSpecification specification, SemanticApplicationContext context)
    {
        if (specification.When is not null || specification.WhenAppended is not null ||
            !specification.GivenEvents.IsEmpty ||
            specification.GivenReadModels.IsEmpty || specification.ThenQueries.Length != 1 || !specification.ThenAbsentReadModels.IsEmpty ||
            !specification.ThenEvents.IsEmpty || !specification.ThenReadModels.IsEmpty ||
            !specification.ThenErrors.IsEmpty || specification.ThenDenied)
        {
            return false;
        }

        var expected = specification.ThenQueries[0];
        if (!TryGetSeedableQuery(expected, context, out var query) ||
            !context.ReadModels.TryGetValue(query.ReadModel, out var readModel) || expected.Results.Length != 1)
        {
            return false;
        }

        bool Complete(SemanticSpecificationReadModel given) => given.ReadModel == query.ReadModel &&
            ValuesMatch(given.Values, readModel.Properties) && IsScalar(given.Key) &&
            readModel.Properties.SingleOrDefault(property => property.IsIdentifier) is { } identifier &&
            given.Values.Any(value => value.TargetProperty == identifier.Id && Equals(value.Value, given.Key));

        return query.Argument?.Source is not null
            ? specification.GivenCaller is { Authenticated: true } && specification.GivenReadModels.All(Complete)
            : specification.GivenReadModels is [var given] &&
                (specification.GivenCaller is null || SemanticAnonymousAccess.IsAnonymous(query.Authorization, context.Application.Policies)) &&
                Equals(given.Key, expected.Key) && Complete(given);
    }

    static bool HasRenderableCommandDenial(SemanticApplicationContext context, SemanticSpecification specification, SemanticCommand command, bool reactionInvocation) =>
        !specification.ThenDenied || (specification.ThenQueries.IsEmpty && SemanticAnonymousAccess.RequiresCaller(command.Authorization, context.Application.Policies) &&
            (specification.GivenCaller is not null || reactionInvocation));

    static bool IsProtected(SemanticApplicationContext context, SemanticKeyedQuery query) =>
        query.Argument?.Source is not null || SemanticAnonymousAccess.RequiresCaller(query.Authorization, context.Application.Policies);
}
