// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders the given events that establish a read-model specification.
/// </summary>
internal static class SemanticReadModelSpecificationGivens
{
    /// <summary>
    /// Renders given facts in their selected order.
    /// </summary>
    /// <param name="scope">The shared source-rendering state.</param>
    /// <param name="specification">The specification, whose action fixes the event source of a sourceless given.</param>
    /// <param name="givenEvents">The selected given events.</param>
    /// <param name="appendIdentity">An explicit identity for the final fact when it represents the append under test.</param>
    /// <returns>Whether the rendered values require the Common namespace.</returns>
    internal static bool Render(SemanticReadModelSpecificationScope scope, SemanticSpecification specification, IReadOnlyList<SemanticSpecificationEvent> givenEvents, SemanticSpecificationIdentity? appendIdentity = null)
    {
        var (builder, types, context, located) = scope;
        var givenNeedsCommon = false;
        var hasViewClock = SemanticSpecificationClock.TryGetViewOccurrence(specification, out var instant);
        foreach (var (given, index) in givenEvents.Select((fact, index) => (fact, index)))
        {
            var givenEvent = context.Events[given.EventContract];
            var givenNamespace = SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(given.EventContract).Path);
            if (!string.Equals(givenNamespace, SliceNaming.Namespace(context.RootNamespace, located.Path), StringComparison.Ordinal))
            {
                builder.Using(givenNamespace);
            }

            var givenArguments = givenEvent.Properties.Select(property =>
                types.Value(given.Values.Single(_ => _.TargetProperty == property.Id).Value, property.Type));
            var givenSource = given.EventSource;
            givenNeedsCommon |= (givenSource is not null && SemanticTypeSystem.ValueNeedsCommon(givenSource.Value, givenSource.Type)) ||
                givenEvent.Properties.Any(property => SemanticTypeSystem.ValueNeedsCommon(
                    given.Values.Single(_ => _.TargetProperty == property.Id).Value, property.Type));
            var source = SemanticSpecificationEventSources.Expression(context, types, given, specification);
            var payload = $"new {types.EventType(givenEvent)}({string.Join(", ", givenArguments)})";
            if (hasViewClock)
            {
                builder.Line(SemanticSpecificationIdentityRendering.ClockedGiven(context, types, new(source, given.Route, givenEvent, payload, index, instant)));
            }
            else if (appendIdentity is not null && index == givenEvents.Count - 1)
            {
                builder.Line(SemanticSpecificationIdentityRendering.Replay(context, types, "_scenario", appendIdentity, new(source, given.Route, givenEvent, payload, index)));
            }
            else
            {
                builder.Line($"await _scenario.Given.ForEventSource({source}){SemanticSpecificationRouteRendering.Seed(given.Route, context, types)}.Events({payload});");
            }
        }

        return givenNeedsCommon;
    }
}
