// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles;

/// <summary>Replays authored facts against the generated projection and activated lifecycle grain, without running the reference evaluator.</summary>
internal static class SemanticLifecycleSpecificationRenderer
{
    internal static IEnumerable<RenderedFile> Render(SemanticApplicationContext context, IReadOnlyList<LifecycleSpecificationCoverage> examples)
    {
        var behaviors = Behaviors(examples);
        return examples.Select((example, index) => Render(context, example, behaviors[index]));
    }

    // Authored names that differ only in case or separators normalise to the same class and file, so a repeated name takes the first free
    // ordinal; every name already unique keeps its normalised form, and the first occurrence of a repeated one keeps it too.
    static string[] Behaviors(IReadOnlyList<LifecycleSpecificationCoverage> examples)
    {
        var normalised = examples.Select(Behavior).ToArray();
        var behaviors = new string[examples.Count];
        foreach (var machine in Enumerable.Range(0, examples.Count).GroupBy(index => examples[index].Identity.Owner, StringComparer.Ordinal))
        {
            var reserved = machine.Select(index => normalised[index]).ToHashSet(StringComparer.Ordinal);
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            foreach (var index in machine)
            {
                behaviors[index] = assigned.Add(normalised[index]) ? normalised[index] : Unclaimed(normalised[index], reserved, assigned);
            }
        }

        return behaviors;
    }

    static string Unclaimed(string behavior, HashSet<string> reserved, HashSet<string> assigned)
    {
        var ordinal = 2;
        string candidate;
        do
        {
            candidate = string.Create(CultureInfo.InvariantCulture, $"{behavior}_{ordinal++}");
        }
        while (reserved.Contains(candidate) || !assigned.Add(candidate));
        return candidate;
    }

    static string Behavior(LifecycleSpecificationCoverage example) =>
        $"when_{Identifiers.ToSnakeCase(example.Identity.Example)}{(example.Identity.Ordinal > 1 ? "_" + example.Identity.Ordinal.ToString(CultureInfo.InvariantCulture) : string.Empty)}";

    static RenderedFile Render(SemanticApplicationContext context, LifecycleSpecificationCoverage example, string behavior)
    {
        var machine = example.Machine!;
        var model = context.ReadModels[machine.ReadModel];
        var lifecycleNamespace = SemanticLifecycleArtifactRenderer.Namespace(context);
        var machineName = Identifiers.ToPascalCase(machine.Name);

        // The machine lives in the application project, outside the slice inventory, so the specification names it explicitly.
        var builder = new CSharpCodeBuilder(
                GeneratedProjects.Specifications,
                [.. context.GeneratedTypes, new GeneratedTypeName(lifecycleNamespace, machineName)],
                context.Request.Scope.Kind == ArtifactRenderScopeKind.Application)
            .Namespace($"{lifecycleNamespace}.Specifications.{machineName}")
            .Using("Cratis.Chronicle.Events")
            .Using("NSubstitute")
            .Using("Orleans.TestKit");
        var types = new SemanticTypeSystem(context, builder);
        var modelType = types.SliceType(model.Id, model.Name);
        var grainType = $"global::{lifecycleNamespace}.{machineName}";
        var append = example.Specification.WhenAppended!;
        var subject = Source(types, append);

        builder.Summary($"Replays {example.Identity.Owner}: {example.Identity.Example}.")
            .OpenBlock($"public class {behavior} : global::Cratis.Specifications.Specification")
            .Line("global::System.Type? _state;")
            .BlankLine()
            .OpenBlock("async global::System.Threading.Tasks.Task Because()")
            .Line($"global::Cratis.Chronicle.Events.EventSourceId subject = {subject};")
            .Line($"using var projection = new global::Cratis.Chronicle.Testing.ReadModels.ReadModelScenario<{modelType}>();")
            .Line("var silo = new global::Orleans.TestKit.TestKitSilo();")
            .Line("var eventStores = global::NSubstitute.Substitute.For<global::Cratis.Choreography.Chronicle.StateMachines.IStateMachineEventStores>();")
            .Line("var eventStore = global::NSubstitute.Substitute.For<global::Cratis.Chronicle.IEventStore>();")
            .Line("var readModels = global::NSubstitute.Substitute.For<global::Cratis.Chronicle.ReadModels.IReadModels>();")
            .Line("eventStores.Get(\"specification\", \"default\").Returns(global::System.Threading.Tasks.Task.FromResult(eventStore));")
            .Line("eventStore.ReadModels.Returns(readModels);")
            .Line($"readModels.GetInstanceById<{modelType}>(subject).Returns(_ => global::System.Threading.Tasks.Task.FromResult(projection.InstanceForEventSourceId(subject)!));")
            .Line("silo.AddService(eventStores);")
            .Line("var key = new global::Cratis.Choreography.Chronicle.StateMachines.StateMachineKey(\"specification\", \"default\", subject);")
            .Line($"{grainType}? machine = null;")
            .BlankLine()
            .OpenBlock("try");
        var activate = $"machine ??= await silo.CreateGrainAsync<{grainType}>(key.ToString());";
        RenderFacts(builder, context, types, example, activate);
        builder.Line(activate)
            .Line("_state = (await machine.GetCurrentState()).GetType();")
            .EndBlock()
            .OpenBlock("finally")
            .Line("if (machine is not null) await silo.DeactivateAsync(machine);")
            .EndBlock()
            .EndBlock();

        RenderExpectations(builder, context, example, grainType);
        builder.EndBlock();
        var relativePath = $"{SemanticLifecycleArtifactRenderer.Folder(context)}/Specifications/{machineName}/{behavior}.cs";
        return new(relativePath, $"#if DEBUG\n{types.SpecificationContent(builder)}#endif\n") { Sources = [context.Application.Id] };
    }

    static void RenderExpectations(CSharpCodeBuilder builder, SemanticApplicationContext context, LifecycleSpecificationCoverage example, string grainType)
    {
        var machine = example.Machine!;
        var mapping = SourceLineMappingInput.TryRead(context.Request.Profile, out var read) ? read : null;
        for (var index = 0; index < example.Specification.Then.Length; index++)
        {
            var expected = example.Specification.Then[index].Target!;

            // States are nested in the machine; their metadata names prove the state without a qualified nested reference.
            var expectedType = CSharpCodeBuilder.StringLiteral(Identifiers.ToPascalCase(expected));
            var message = CSharpCodeBuilder.StringLiteral($"Expected state '{expected}', but '{machine.Name}' is in '");
            builder.BlankLine().Line("[global::Xunit.FactAttribute]");
            var location = context.Request.LifecycleExampleOrigins.GetValueOrDefault(example.Identity with { ExpectationOrdinal = index + 1 });
            var path = MappedPath(mapping, location);
            if (path is not null)
            {
                builder.Line(string.Create(CultureInfo.InvariantCulture, $"#line {location!.Line} {CSharpCodeBuilder.StringLiteral(path)}"));
            }

            builder.Line(string.Create(CultureInfo.InvariantCulture, $"void should_be_in_the_expected_state_{index + 1}() => global::Xunit.Assert.True(_state?.DeclaringType == typeof({grainType}) && _state.Name == {expectedType}, {message} + StateName() + \"'.\");"));
            if (path is not null) builder.Line("#line default");
        }

        builder.BlankLine().OpenBlock("string? StateName()");
        foreach (var state in machine.States)
        {
            builder.Line($"if (_state?.DeclaringType == typeof({grainType}) && _state.Name == {CSharpCodeBuilder.StringLiteral(Identifiers.ToPascalCase(state.Name))}) return {CSharpCodeBuilder.StringLiteral(state.Name)};");
        }

        builder.Line("return _state?.Name;").EndBlock();
    }

    // Like spliced inline bodies, a fact maps to its .play line only when the host opted into source line mapping and declared the document's display path.
    static string? MappedPath(SourceLineMappingInput.Mapping? mapping, global::Cratis.Screenplay.Diagnostics.SourceLocation? location)
    {
        if (mapping is null || location?.Path is not { } path) return null;
        var display = path.Replace('\\', '/');
        if (!mapping.Documents.Values.Contains(display, StringComparer.Ordinal)) return null;
        return mapping.Root.Length == 0 ? display : $"{mapping.Root}/{display}";
    }

    // The generated reactor delivers an event only after the followed read model has handled it, and only when the projection or a transition
    // consumes it. The first delivery activates the grain, so the state it starts in comes from the read model after that event.
    static void RenderFacts(CSharpCodeBuilder builder, SemanticApplicationContext context, SemanticTypeSystem types, LifecycleSpecificationCoverage example, string activate)
    {
        var specification = example.Specification;
        var delivered = DeliveredEvents(context, example.Machine!);
        var sequence = 0;
        foreach (var fact in specification.Given.Add(specification.WhenAppended!))
        {
            var contract = context.Events[fact.EventContract];
            var eventType = types.EventType(contract);
            var arguments = contract.Properties.Select(property => types.Value(fact.Values.Single(value => value.TargetProperty == property.Id).Value, property.Type));
            var source = string.Create(CultureInfo.InvariantCulture, $"source{sequence}");
            builder.Line($"global::Cratis.Chronicle.Events.EventSourceId {source} = {Source(types, fact)};")
                .Line($"await projection.Given.ForEventSourceId({source}).Events(new {eventType}({string.Join(", ", arguments)}));");
            if (!delivered.Contains(null) && !delivered.Contains(fact.EventContract))
            {
                sequence++;
                continue;
            }

            builder.OpenBlock($"if ({source} == subject)")
                .Line(activate)
                .Line($"var context = global::Cratis.Chronicle.Events.EventContext.From(\"specification\", \"default\", typeof({eventType}).GetEventType(), global::Cratis.Chronicle.Events.EventSourceType.Default, subject, global::Cratis.Chronicle.Events.EventStreamType.All, global::Cratis.Chronicle.Events.EventStreamId.Default, {sequence.ToString(System.Globalization.CultureInfo.InvariantCulture)}UL, global::Cratis.Execution.CorrelationId.New());")
                .Line($"await machine.Refresh(global::Cratis.Choreography.Chronicle.StateMachines.StateMachineRefresh.For(typeof({eventType}), context));")
                .EndBlock();
            sequence++;
        }
    }

    // A null contract is a projection that consumes every event.
    static HashSet<SemanticId?> DeliveredEvents(SemanticApplicationContext context, SemanticStateMachine machine) =>
        context.Projections.Values
            .Where(projection => projection.Target == SemanticProjectionTargetKind.ReadModel && projection.ReadModel == machine.ReadModel)
            .SelectMany(projection => projection.GetAffectedInstances())
            .Select(affected => affected.EventContract)
            .Concat(machine.Transitions.Select(transition => (SemanticId?)transition.Event))
            .ToHashSet();

    static string Source(SemanticTypeSystem types, SemanticSpecificationEvent fact)
    {
        var source = fact.EventSource!;
        return types.EventSourceExpression(types.Value(source.Value, source.Type), source.Type);
    }
}
