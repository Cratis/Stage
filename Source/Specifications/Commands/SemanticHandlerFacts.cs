// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;

namespace Cratis.Stage.Specifications.Commands;

/// <summary>
/// Turns the payloads of a command handler body into facts. Screenplay's payload validator is internal,
/// so the same checks run here before any fact exists.
/// </summary>
internal static class SemanticHandlerFacts
{
    internal static (ImmutableArray<(SemanticSpecificationEvent Fact, SemanticValue Destination)> Facts, string? Failure) Create(SemanticRunContext context, SemanticCommandBodyResult result)
    {
        if (result.Diagnostic is { } diagnostic) return (default, diagnostic);
        var productions = context.Command.Produces;
        if (!result.Items.IsDefault || result.Payloads.IsDefault || result.Payloads.Length != productions.Length)
        {
            return Refused("The handler must return one composite payload per produces line.");
        }
        var facts = ImmutableArray.CreateBuilder<(SemanticSpecificationEvent Fact, SemanticValue Destination)>();
        foreach (var (production, payload) in productions.Zip(result.Payloads))
        {
            if (!context.Plan.Events.TryGetValue(production.EventContract, out var contract)) return Refused("The produced event is not in the plan.");
            if (payload is not SemanticCompositeValue composite || composite.Properties.IsDefault || !HasDistinctProperties(composite))
            {
                return Refused("The handler returned a malformed event payload.");
            }
            if (composite.Properties.Any(value => contract.Properties.All(property => property.Id != value.TargetProperty)))
            {
                return Refused("The handler returned an unknown event property.");
            }
            var values = ImmutableArray.CreateBuilder<SemanticPropertyValue>();
            foreach (var property in contract.Properties)
            {
                var supplied = composite.Properties.SingleOrDefault(value => value.TargetProperty == property.Id);
                if (supplied is null && !property.Type.IsOptional) return Refused($"Required handler event property '{property.Name}' is missing.");
                var value = supplied?.Value ?? SemanticValue.Null;
                if (SemanticConceptValues.ShapeFailure(context.Plan, property.Type, value, $"handler event property '{property.Name}'") is { } failure) return Refused(failure);
                values.Add(new(property.Id, value));
            }
            facts.Add(context.ProduceWith(production, values.ToImmutable()));
        }

        return (facts.ToImmutable(), null);
    }

    static bool HasDistinctProperties(SemanticCompositeValue composite) =>
        composite.Properties.All(property => property is { Value: not null }) &&
        composite.Properties.Select(property => property.TargetProperty).Distinct().Count() == composite.Properties.Length;

    static (ImmutableArray<(SemanticSpecificationEvent Fact, SemanticValue Destination)> Facts, string? Failure) Refused(string message) =>
        (default, BodyDiagnostics.Format(BodyDiagnostics.WorkerFailed, message));
}
