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

        if (CallerIdentityError(context, command) is { } callerError)
        {
            return callerError;
        }

        return null;
    }

    static ArtifactRenderDiagnostic? CallerIdentityError(SemanticApplicationContext context, SemanticCommand command)
    {
        foreach (var produced in SemanticCommandEventEntries.For(command))
        {
            foreach (var mapping in produced.Mappings)
            {
                if (mapping.Source is not SemanticEventContextExpression { Value: not SemanticEventContextValueKind.Occurred } source) continue;
                var target = context.Events.TryGetValue(produced.EventContract, out var @event)
                    ? @event.Properties.FirstOrDefault(property => property.Id == mapping.TargetProperty)
                    : null;
                if (SemanticIdentityDetailSupport.IsCausedBy(source) && command.Handler is null &&
                    target is not null && SupportsCallerTarget(context, target.Type))
                {
                    continue;
                }

                return Error(
                    "STAGE-ESM-013",
                    SemanticIdentityDetailSupport.IsCausedBy(source)
                        ? $"Command '{command.Name}' cannot render {SemanticIdentityDetailSupport.MemberName(source.Value)} in event property '{target?.Name}'. The caller's identity needs a command without a handler and a required text or uuid property, or an open concept over one."
                        : $"Produced event of command '{command.Name}' maps an unsupported command occurrence value ($context, {source.Value}) in event property '{target?.Name}'; only $context.occurred and the caller's identity can be captured at the command boundary.",
                    command.Id);
            }
        }

        return null;
    }

    static bool SupportsCallerTarget(SemanticApplicationContext context, SemanticTypeReference type) =>
        !type.IsOptional && SupportsClaimTarget(context, type) &&
        (type.Kind == SemanticTypeReferenceKind.Concept ? context.Concepts[type.Target].Primitive : type.Primitive) is SemanticPrimitiveType.Text or SemanticPrimitiveType.Uuid;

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
