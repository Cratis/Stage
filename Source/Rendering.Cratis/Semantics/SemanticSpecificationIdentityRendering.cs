// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders Chronicle's audit identity independently of the Arc caller principal.
/// </summary>
internal static class SemanticSpecificationIdentityRendering
{
    internal static bool HasCommandReplayIdentity(SemanticSpecification specification) =>
        specification is { When: not null, GivenIdentity: not null } && !specification.ThenEvents.IsEmpty;

    internal static string Identity(SemanticSpecificationIdentity identity) =>
        $"new global::Cratis.Chronicle.Identities.Identity({CSharpCodeBuilder.StringLiteral(identity.Subject)}, {CSharpCodeBuilder.StringLiteral(identity.Name)}, {CSharpCodeBuilder.StringLiteral(identity.UserName)})";

    internal static string Replay(SemanticApplicationContext application, SemanticTypeSystem types, string scenario, SemanticSpecificationIdentity identity, ReplayOccurrence occurrence)
    {
        var routeMetadata = occurrence.Route is { } route ? SemanticSpecificationRouteRendering.ContextMembers(route, application, types) : string.Empty;
        var eventType = CSharpCodeBuilder.StringLiteral(occurrence.Contract.ContractId.ToString());
        var context = $"global::Cratis.Chronicle.Events.EventContext.EmptyWithEventSourceId({occurrence.Source})";
        var metadata = $"EventType = {eventType}, SequenceNumber = new({occurrence.Sequence}), CausedBy = {Identity(identity)}{routeMetadata}";
        return $"await {scenario}.ProcessAppendedEvents([new({context} with {{ {metadata} }}, {occurrence.Payload})]);";
    }

    internal static void RenderAction(CSharpCodeBuilder builder, SemanticSpecificationIdentity? identity, string statement) =>
        RenderAction(builder, identity, [statement]);

    internal static void RenderAction(CSharpCodeBuilder builder, SemanticSpecificationIdentity? identity, IEnumerable<string> statements)
    {
        if (identity is not null)
        {
            builder.Line("global::Cratis.Chronicle.Identities.IIdentityProvider auditIdentity = new global::Cratis.Chronicle.Identities.BaseIdentityProvider();")
                .Line("var previousIdentity = auditIdentity.GetCurrent();")
                .Line($"auditIdentity.SetCurrentIdentity({Identity(identity)});")
                .OpenBlock("try");
        }

        foreach (var statement in statements)
        {
            builder.Line(statement);
        }

        if (identity is not null)
        {
            builder.EndBlock().OpenBlock("finally").Line("auditIdentity.SetCurrentIdentity(previousIdentity);").EndBlock();
        }
    }

    internal sealed record ReplayOccurrence(string Source, SemanticFixtureRoute? Route, SemanticEventContract Contract, string Payload, int Sequence);
}
