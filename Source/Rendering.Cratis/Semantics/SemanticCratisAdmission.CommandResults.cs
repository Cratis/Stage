// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static partial class SemanticCratisAdmission
{
    static ArtifactRenderDiagnostic? CommandResultError(SemanticApplicationContext context, SemanticCommand command)
    {
        foreach (var produced in command.Produces)
        {
            foreach (var mapping in produced.Mappings.Where(mapping => mapping.Source is SemanticIdentityDetailExpression))
            {
                var detail = (SemanticIdentityDetailExpression)mapping.Source;
                if (SemanticIdentityDetailAdmission.ClaimSource(context.Application, detail) is null)
                {
                    return Error("STAGE-ESM-016", SemanticIdentityDetailAdmission.UnsupportedSource(command, detail), command.Id);
                }
                if (!context.Events.TryGetValue(produced.EventContract, out var @event) ||
                    @event.Properties.FirstOrDefault(property => property.Id == mapping.TargetProperty) is not { } target ||
                    command.Handler is not null || SemanticCommandEventEntries.IsResultV2(command) || !SupportsClaimTarget(context, target.Type))
                {
                    return Error("STAGE-ESM-016", $"Command '{command.Name}' cannot render identity detail '{detail.Detail}' in this event mapping.", command.Id);
                }
            }
        }

        if (command.Produces.Any(produced => produced.Mappings.Any(mapping =>
            mapping.Source is SemanticEventContextExpression { Value: not SemanticEventContextValueKind.Occurred })))
        {
            return Error("STAGE-ESM-013", $"Produced event of command '{command.Name}' maps an unsupported command occurrence value ($context); only $context.occurred can be captured at the command boundary.", command.Id);
        }

        return null;
    }

    static bool SupportsClaimTarget(SemanticApplicationContext context, SemanticTypeReference type)
    {
        if (type.IsCollection) return false;
        return type.Kind switch
        {
            SemanticTypeReferenceKind.Primitive => SupportsPrimitive(type.Primitive),
            SemanticTypeReferenceKind.Concept => context.Concepts.TryGetValue(type.Target, out var concept) && concept.Values.IsEmpty && SupportsPrimitive(concept.Primitive),
            _ => false
        };
    }

    static bool SupportsPrimitive(SemanticPrimitiveType primitive) => primitive is SemanticPrimitiveType.Text or SemanticPrimitiveType.Boolean or
        SemanticPrimitiveType.WholeNumber or SemanticPrimitiveType.DecimalNumber or SemanticPrimitiveType.Uuid or SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime;

    static bool HasCommandOutcome(SemanticCommand command) => !SemanticCommandEventEntries.For(command).IsEmpty || command.Response is not null;
}
