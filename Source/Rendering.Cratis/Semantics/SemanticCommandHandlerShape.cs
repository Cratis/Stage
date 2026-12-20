// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Describes the C# body boundary using the same names and types as the generated handler.</summary>
internal static class SemanticCommandHandlerShape
{
    internal static bool HasUnconditionalOutputs(SemanticCommand command) =>
        SemanticCommandEventEntries.IsResultV2(command) || (!command.Produces.IsEmpty && command.Produces.All(produced => produced.When is null && produced.Condition is null));

    internal static bool HasCompositeSnapshot(SemanticCommand command) =>
        command.Properties.Any(property => property.Type.Kind == SemanticTypeReferenceKind.CompositeType);

    internal static string Describe(SemanticCommand command, SemanticApplicationContext context, bool includeAlternative = false)
    {
        if (HasCompositeSnapshot(command) || !HasDeclaredUnconditionalOutputs(command, context))
        {
            return $"This command cannot use a C# handler body. {BodyDiagnostics.DeclarativeCommandProductions}";
        }

        var alternative = includeAlternative ? $" {BodyDiagnostics.DeclarativeCommandProductions}" : string.Empty;
        try
        {
            var types = new SemanticTypeSystem(context);
            var members = string.Join(", ", command.Properties.Select(property =>
                $"{SemanticCommandHandlerRendering.SnapshotPropertyType(property, types)} {context.MemberNames.Property(property)}"));
            var snapshot = members.Length == 0 ? "context.Command snapshot" : $"context.Command snapshot ({members})";
            var parameter = SemanticCommandHandlerRendering.ContextParameter(command, context);
            if (SemanticCommandEventEntries.IsResultV2(command))
            {
                var overloads = string.Join(", ", SemanticCommandEventEntries.For(command).Select(entry => SemanticCommandHandlerResultRendering.AddSignature(entry, command, context)));
                return $"Expected C# handler shape in a generated Cratis app (CommandContext, result v2): {parameter}; emit via result.Add(...) overloads ({overloads}); return no value; read only the immutable {snapshot}. {BodyDiagnostics.CommandHandlerUnavailableMembers}{alternative}";
            }

            var returnType = SemanticCommandHandlerRendering.ReturnType(command, context);
            var result = command.Produces.Length == 1 ? $"one {returnType} instance" : $"a {returnType} tuple in produces order";
            return $"Expected C# handler shape in a generated Cratis app (CommandContext, result v1): {parameter}; return {result}; read only the immutable {snapshot}. {BodyDiagnostics.CommandHandlerUnavailableMembers}{alternative}";
        }
        catch (Exception exception) when (exception is UnsupportedSemanticRendering or KeyNotFoundException)
        {
            // Malformed models may not resolve generated types. Guidance must not replace the original refusal.
            return BodyDiagnostics.ExpectedCommandHandler + alternative;
        }
    }

    static bool HasDeclaredUnconditionalOutputs(SemanticCommand command, SemanticApplicationContext context) =>
        HasUnconditionalOutputs(command) && SemanticCommandEventEntries.For(command).All(produced => context.Events.ContainsKey(produced.EventContract));
}
