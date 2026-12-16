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
    internal static string Identity(SemanticSpecificationIdentity identity) =>
        $"new global::Cratis.Chronicle.Identities.Identity({CSharpCodeBuilder.StringLiteral(identity.Subject)}, {CSharpCodeBuilder.StringLiteral(identity.Name)}, {CSharpCodeBuilder.StringLiteral(identity.UserName)})";

    internal static void RenderReplay(SemanticReadModelSpecificationScope scope, SemanticSpecificationIdentity identity, ReplayOccurrence occurrence)
    {
        var routeMetadata = occurrence.Route is { } route ? SemanticSpecificationRouteRendering.ContextMembers(route, scope.Context, scope.Types) : string.Empty;
        var eventType = CSharpCodeBuilder.StringLiteral(occurrence.Contract.ContractId.ToString());
        var context = $"global::Cratis.Chronicle.Events.EventContext.EmptyWithEventSourceId({occurrence.Source})";
        var metadata = $"EventType = {eventType}, SequenceNumber = new({occurrence.Sequence}), CausedBy = {Identity(identity)}{routeMetadata}";
        scope.Builder.Line($"await _scenario.ProcessAppendedEvents([new({context} with {{ {metadata} }}, {occurrence.Payload})]);");
    }

    internal static void RenderAction(CSharpCodeBuilder builder, SemanticSpecificationIdentity? identity, string statement)
    {
        if (identity is null)
        {
            builder.Line(statement);
            return;
        }

        builder.Line("global::Cratis.Chronicle.Identities.IIdentityProvider auditIdentity = new global::Cratis.Chronicle.Identities.BaseIdentityProvider();")
            .Line("var previousIdentity = auditIdentity.GetCurrent();")
            .Line($"auditIdentity.SetCurrentIdentity({Identity(identity)});")
            .OpenBlock("try").Line(statement).EndBlock()
            .OpenBlock("finally").Line("auditIdentity.SetCurrentIdentity(previousIdentity);").EndBlock();
    }

    internal sealed record ReplayOccurrence(string Source, SemanticFixtureRoute? Route, SemanticEventContract Contract, string Payload, int Sequence);
}
