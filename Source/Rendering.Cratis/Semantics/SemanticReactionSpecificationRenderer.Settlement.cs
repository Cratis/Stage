// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static partial class SemanticReactionSpecificationRenderer
{
    /// <summary>
    /// The most facts a settlement appends after its trigger before the run counts as unsettled, as the reference executor bounds it.
    /// </summary>
    const int MaximumSettledFacts = 1_000;

    /// <summary>
    /// Delivers every fact the invocation appended, in log order, to the reactions it sets off, until no fact is left undelivered.
    /// </summary>
    /// <param name="builder">The builder inside the settlement's Because.</param>
    /// <param name="specification">The specification.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="prelude">The selected reaction.</param>
    /// <param name="types">The type system.</param>
    static void RenderCascade(CSharpCodeBuilder builder, SemanticSpecification specification, SemanticApplicationContext context, SemanticReactionSpecificationPrelude prelude, SemanticTypeSystem types)
    {
        if (!SemanticSpecificationAdmission.UsesSettlementScenario(context, specification, prelude.Selection)) return;
        var cascade = SemanticSpecificationAdmission.SettlementCascade(context, specification, prelude.Selection);
        if (cascade.Count == 0) return;

        builder.Line("// Facts the invocation appended set off further reactions. Each fact is delivered in log order, the way the reference executor settles a cascade.");
        foreach (var ((reaction, _), index) in cascade.Select((entry, index) => (entry, index)))
        {
            builder.Line($"var cascade{index} = new {ReactorType(reaction, context)}();");
        }

        builder.Line("var delivered = initial;")
            .OpenBlock("while (_settled)")
            .Line("var log = await _scenario.EventLog.GetFromSequenceNumber(global::Cratis.Chronicle.Events.EventSequenceNumber.First);")
            .Line("if (log.Count == delivered) break;")
            .OpenBlock($"if (log.Count - initial > {MaximumSettledFacts})")
            .Line("_settled = false;")
            .Line("break;")
            .EndBlock().BlankLine()
            .Line("var fact = log[delivered++];");
        foreach (var ((reaction, sources), index) in cascade.Select((entry, index) => (entry, index)))
        {
            foreach (var source in sources.Select(source => context.Events[source]))
            {
                var name = Identifiers.ToPascalCase(source.Name);
                builder.Line($"if (_settled && fact.Content is {types.EventType(source)} cascade{index}{name}) _settled = await Append(cascade{index}, cascade{index}.{name}(cascade{index}{name}, fact.Context), fact.Context);");
            }
        }

        builder.EndBlock().BlankLine()
            .Line("// Mirrors Chronicle's reactor side effect: a production-only reaction's returned events are appended as one batch.")
            .OpenBlock("async global::System.Threading.Tasks.Task<bool> Append(object cascade, global::System.Collections.Generic.IEnumerable<object> produced, global::Cratis.Chronicle.Events.EventContext occurrence)")
            .Line("var batch = produced.ToList();")
            .Line("if (batch.Count == 0) return true;")
            .Line("var handler = new global::Cratis.Chronicle.Reactors.SideEffects.EventsForEventSourceIdResultHandler();")
            .Line("return (await handler.Handle(new global::Cratis.Chronicle.Reactors.SideEffects.ReactorContext(occurrence, cascade, new()), eventStore, batch)).IsSuccess;")
            .EndBlock();
    }
}
