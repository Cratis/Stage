// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>
/// Completes the inputs of the command a specification runs.
/// </summary>
/// <remarks>
/// A specification retains only the inputs its author wrote, while running a command takes one value for every input. An optional input the author left out is absent,
/// which is null, exactly as the reference evaluator completes it. A required input that is left out stays missing, so it is still rejected.
/// </remarks>
public static class SemanticSpecificationInputs
{
    /// <summary>
    /// Supplies null for every optional input the specification's own command action leaves out.
    /// </summary>
    /// <param name="specification">The specification.</param>
    /// <param name="commands">The commands of the application.</param>
    /// <returns>The specification whose action has the omitted inputs; the specification itself when nothing optional is left out.</returns>
    public static SemanticSpecification WithOmittedInputs(this SemanticSpecification specification, IReadOnlyDictionary<SemanticId, SemanticCommand> commands)
    {
        if (specification.When is not { Values.IsDefault: false } action || !commands.TryGetValue(action.Command, out var command))
        {
            return specification;
        }

        var supplied = action.Values.Where(value => value is not null).Select(value => value.TargetProperty).ToHashSet();
        var omitted = command.Properties
            .Where(property => property.Type.IsOptional && !property.IsGenerated && !supplied.Contains(property.Id))
            .Select(property => new SemanticPropertyValue(property.Id, SemanticValue.Null))
            .ToArray();

        return omitted.Length == 0 ? specification : specification with { When = action with { Values = [.. action.Values, .. omitted] } };
    }
}
