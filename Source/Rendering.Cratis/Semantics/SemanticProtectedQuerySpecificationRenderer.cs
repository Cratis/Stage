// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Specifications;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Executes protected snapshot and observable queries through Arc's query pipeline and the fixture caller.
/// </summary>
internal static class SemanticProtectedQuerySpecificationRenderer
{
    internal static RenderedFile Render(SemanticSpecification specification, SemanticSpecificationQueryResult expected, SemanticApplicationContext context, bool liveCalendar = false)
    {
        var query = context.Queries[expected.Query];
        var readModel = context.ReadModels[query.ReadModel];
        var located = context.DeclaringSlice(specification.Id);
        var name = SemanticSpecificationClassNames.Queried(specification, query, allowThrough: query.Argument?.Source is null || specification.GivenReadModels.IsEmpty);

        var types = new SemanticTypeSystem(context) { SpecificationValues = new(context, specification) };
        var readModelName = types.SliceType(readModel.Id, readModel.Name);
        var builder = context.SpecificationBuilder()
            .Namespace($"{SliceNaming.Namespace(context.RootNamespace, located.Path)}.{name}")
            .Using("Cratis.Arc.Chronicle.Testing.Queries")
            .Using("Cratis.Specifications")
            .Using("Microsoft.Extensions.DependencyInjection");

        var foldReplay = specification.GivenEvents.Any(given => given.Route is not null) ||
            SemanticSpecificationRouteRendering.RoutesCommand(specification, context) ||
            SemanticSpecificationIdentityRendering.HasCommandReplayIdentity(specification);
        if (foldReplay)
        {
            builder.Using("Cratis.Chronicle.Testing.ReadModels");
        }
        context.Docs(specification.Id).Render(builder, $"Specifies {Identifiers.ToWords(specification.Name)}.")
            .OpenBlock($"public class {name} : global::Cratis.Specifications.Specification, global::System.IDisposable")
            .Line($"readonly global::Cratis.Arc.Testing.Queries.QueryScenario<{readModelName}> _scenario = new();")
            .Line(SemanticSpecificationValuesRenderer.Declarations);
        if (!liveCalendar)
        {
            builder.Line("readonly global::Cratis.Arc.Authorization.CurrentPrincipalAccessor _principalAccessor = new(new global::Cratis.Arc.Http.HttpRequestContextAccessor());");
        }
        builder.Line("global::Cratis.Arc.Queries.QueryResult _result = null!;");
        if (foldReplay)
        {
            builder.Line($"readonly global::Cratis.Chronicle.Testing.ReadModels.ReadModelScenario<{readModelName}> _readModelScenario = new();");
        }
        builder.BlankLine().OpenBlock(foldReplay ? "async global::System.Threading.Tasks.Task Establish()" : "void Establish()");
        RenderFixtureServices(builder, specification, query, context, liveCalendar);
        Write(builder, Seeds(specification, expected, foldReplay, context, types, liveCalendar));
        builder.EndBlock().BlankLine().OpenBlock("async global::System.Threading.Tasks.Task Because()");
        if (!liveCalendar) RenderPrincipal(builder, specification, query);
        builder.Line($"_result = await _scenario.Perform(nameof({readModelName}.{context.MemberNames.Query(query)}), new global::Cratis.Arc.Queries.QueryArguments {{ {Arguments(expected, context, types)} }});")
            .EndBlock().BlankLine();

        Write(builder, Assertions(specification, expected, readModelName, context, types, liveCalendar));
        RenderDispose(builder, foldReplay);
        builder.EndBlock();
        return new(Path.Combine([.. SliceNaming.FolderPath(located.Path), $"{name}.cs"]), types.SpecificationContent(builder));
    }

    static void RenderPrincipal(CSharpCodeBuilder builder, SemanticSpecification specification, SemanticKeyedQuery query)
    {
        var caller = specification.GivenCaller;
        var claims = caller is null ? [] : Policies.SemanticStatePolicyRendering.CallerClaims(caller, query.Argument?.Source is not null);
        var authentication = caller?.Authenticated == true ? "\"Screenplay\"" : "null";
        builder.Line($"var principal = new global::System.Security.Claims.ClaimsPrincipal(new global::System.Security.Claims.ClaimsIdentity([{string.Join(", ", claims)}], {authentication}));")
            .Line("using var scope = _principalAccessor.BeginScope(principal);");
    }

    static void RenderFixtureServices(CSharpCodeBuilder builder, SemanticSpecification specification, SemanticKeyedQuery query, SemanticApplicationContext context, bool liveCalendar)
    {
        if (!liveCalendar)
        {
            builder.Line($"global::{context.RootNamespace}.GeneratedPolicies.Registration.Register(_scenario.Services);")
                .Line("_scenario.Services.AddSingleton<global::Cratis.Arc.Authorization.ICurrentPrincipalAccessor>(_principalAccessor);");
            return;
        }
        if (SemanticSpecificationClock.TryGetQueryClock(specification, out var instant))
        {
            builder.Line($"_scenario.Services.AddSingleton<global::System.TimeProvider>(new global::Cratis.Chronicle.Testing.ScenarioTime(new global::System.DateTimeOffset({instant.Ticks}L, global::System.TimeSpan.Zero)));");
        }
        if (SemanticQueryCalendarSupport.ContextMember(query) is { } member)
        {
            builder.Line($"global::{context.RootNamespace}.GeneratedCommands.CommandCalendar.RegisterSpecification(_scenario.Services, {CSharpCodeBuilder.StringLiteral(member)}, {CSharpCodeBuilder.StringLiteral(specification.GivenTimeZone!)});");
        }
    }

    static string Key(SemanticSpecificationQueryResult expected, SemanticApplicationContext context, SemanticTypeSystem types)
    {
        var query = context.Queries[expected.Query];
        return query.Argument is { } argument ? types.Value(expected.Key, argument.Type) : string.Empty;
    }

    static string Arguments(SemanticSpecificationQueryResult expected, SemanticApplicationContext context, SemanticTypeSystem types)
    {
        var query = context.Queries[expected.Query];
        var key = query.Argument is { Source: null } argument
            ? new[] { $"[{CSharpCodeBuilder.StringLiteral(Identifiers.ToCamelCase(argument.Name))}] = {Key(expected, context, types)}" }
            : [];
        return string.Join(", ", key.Concat(query.Filters.Select(filter =>
            $"[{CSharpCodeBuilder.StringLiteral(Identifiers.ToCamelCase(filter.Name))}] = {types.Value(expected.Filters.SingleOrDefault(value => value.Filter == filter.Id)?.Value ?? SemanticValue.Null, filter.Type)}")));
    }

    static IReadOnlyList<(SemanticProducedEvent Produced, SemanticSpecificationEvent Expected)> Replay(SemanticSpecification specification, SemanticReadModel readModel, SemanticApplicationContext context) =>
        specification.When is { } when
            ? SemanticProjectionSpecificationEvents.Replay(context.Application, specification, context.Projections.Values.Single(projection => projection.ReadModel == readModel.Id), context.Commands[when.Command])
            : [];

    static IEnumerable<string> Seeds(SemanticSpecification specification, SemanticSpecificationQueryResult expected, bool foldReplay, SemanticApplicationContext context, SemanticTypeSystem types, bool liveCalendar)
    {
        var query = context.Queries[expected.Query];
        var key = query.Argument is { Source: { } callerSource } argument
            ? types.Value(SemanticValue.Text((callerSource == SemanticQueryArgumentSource.IdentityId ? specification.GivenCaller?.Id : specification.GivenCaller?.UserName) ?? string.Empty), argument.Type)
            : Key(expected, context, types);
        var seed = foldReplay ? "await _readModelScenario" : "_scenario";
        foreach (var given in specification.GivenReadModels)
        {
            yield return Pin(given, query, context, types, liveCalendar);
        }

        foreach (var given in specification.GivenEvents)
        {
            var @event = context.Events[given.EventContract];
            var arguments = @event.Properties.Select(property =>
                types.Value(given.Values.Single(value => value.TargetProperty == property.Id).Value, property.Type));
            yield return $"{seed}.Given.ForEventSource({SemanticSpecificationEventSources.Expression(context, types, given, specification)}){SemanticSpecificationRouteRendering.Seed(given.Route, context, types)}.Events(new {types.EventType(@event)}({string.Join(", ", arguments)}));";
        }

        foreach (var statement in ReplayEvents(specification, query, context, types, seed))
        {
            yield return statement;
        }

        if (foldReplay)
        {
            if (context.Queries[expected.Query].Cardinality == SemanticQueryCardinality.Many)
            {
                yield return "foreach (var instance in _readModelScenario.Instances)";
                yield return "{";
                yield return "    _scenario.Given.ForEventSource(instance.Key).ReadModel(instance.Value);";
                yield return "}";
            }
            else
            {
                yield return $"_scenario.Given.ForEventSource((global::Cratis.Chronicle.Events.EventSourceId){key}).ReadModel(_readModelScenario.InstanceForEventSourceId((global::Cratis.Chronicle.Events.EventSourceId){key})!);";
            }
        }
    }

    static IEnumerable<string> ReplayEvents(SemanticSpecification specification, SemanticKeyedQuery query, SemanticApplicationContext context, SemanticTypeSystem types, string seed)
    {
        if (specification.When is not { } action) yield break;

        var command = context.Commands[action.Command];
        var sequence = specification.GivenEvents.Length;
        foreach (var (produced, eventExpectation) in Replay(specification, context.ReadModels[query.ReadModel], context))
        {
            var @event = context.Events[produced.EventContract];
            var source = SemanticDestinations.ForSpecification(specification, command, produced);
            var eventSource = types.EventSourceExpression(types.Value(source.Value, source.Type), source.Type);
            var route = SemanticSpecificationRouteRendering.ForCommand(specification, context, produced);
            var arguments = @event.Properties.Select(property =>
                types.Value(eventExpectation.Values.Single(value => value.TargetProperty == property.Id).Value, property.Type));
            var payload = $"new {types.EventType(@event)}({string.Join(", ", arguments)})";
            yield return specification.GivenIdentity is { } identity
                ? SemanticSpecificationIdentityRendering.Replay(context, types, "_readModelScenario", identity, new(eventSource, route, @event, payload, sequence++))
                : $"{seed}.Given.ForEventSource({eventSource}){SemanticSpecificationRouteRendering.Seed(route, context, types)}.Events({payload});";
        }
    }

    static string Pin(SemanticSpecificationReadModel given, SemanticKeyedQuery query, SemanticApplicationContext context, SemanticTypeSystem types, bool liveCalendar)
    {
        var model = context.ReadModels[given.ReadModel];
        var type = types.SliceType(model.Id, model.Name);
        IEnumerable<SemanticProperty> properties = liveCalendar ? SemanticStateViewArtifactRenderer.OrderedProperties(model.Properties) : model.Properties;
        var arguments = properties.Select(property => types.Value(given.Values.Single(value => value.TargetProperty == property.Id).Value, property.Type));
        var eventSource = liveCalendar
            ? PinEventSource(given, model, types)
            : $"(global::Cratis.Chronicle.Events.EventSourceId){types.Value(given.Key, query.Argument!.Type)}";
        return $"_scenario.Given.ForEventSource({eventSource}).ReadModel(new {type}({string.Join(", ", arguments)}));";
    }

    static string PinEventSource(SemanticSpecificationReadModel given, SemanticReadModel model, SemanticTypeSystem types)
    {
        var keyType = model.Properties.Single(property => property.IsIdentifier).Type;
        return types.EventSourceExpression(types.Value(given.Key, keyType), keyType);
    }

    static IEnumerable<string> Assertions(SemanticSpecification specification, SemanticSpecificationQueryResult expected, string readModelName, SemanticApplicationContext context, SemanticTypeSystem types, bool liveCalendar)
    {
        if (specification.ThenDenied)
        {
            return
            [
                "[global::Xunit.FactAttribute] void should_be_unauthorized() => _result.IsAuthorized.ShouldBeFalse();",
                "[global::Xunit.FactAttribute] void should_return_no_data() => _result.Data.ShouldBeNull();"
            ];
        }

        var query = context.Queries[expected.Query];
        var readModel = context.ReadModels[query.ReadModel];
        if (query.Cardinality == SemanticQueryCardinality.Many)
        {
            var properties = SemanticQueryToneRendering.SpecificationResultProperties(readModel, query, liveCalendar);
            var assertions = CollectionAssertions(expected, properties, readModelName, context, types);
            return liveCalendar
                ? assertions.Prepend("[global::Xunit.FactAttribute] void should_execute_successfully() => _result.IsSuccess.ShouldBeTrue();")
                : assertions;
        }
        var comparisons = expected.Results.Single().Values.OrderBy(value => value.TargetProperty.ToString(), StringComparer.Ordinal).Select(value =>
        {
            var property = readModel.Properties.Single(candidate => candidate.Id == value.TargetProperty);
            return $"[global::Xunit.FactAttribute] void should_have_{Identifiers.ToSnakeCase(property.Name)}() => (({readModelName})_result.Data!).{context.MemberNames.Property(property)}.ShouldEqual({types.Value(value.Value, property.Type)});";
        });
        return
        [
            "[global::Xunit.FactAttribute] void should_be_authorized() => _result.IsAuthorized.ShouldBeTrue();",
            $"[global::Xunit.FactAttribute] void should_return_the_expected_read_model() => (_result.Data is {readModelName}).ShouldBeTrue();",
            .. comparisons
        ];
    }

    static IEnumerable<string> CollectionAssertions(SemanticSpecificationQueryResult expected, IReadOnlyList<SemanticProperty> properties, string readModelName, SemanticApplicationContext context, SemanticTypeSystem types)
    {
        yield return "[global::Xunit.FactAttribute] void should_be_authorized() => _result.IsAuthorized.ShouldBeTrue();";
        var models = $"global::System.Linq.Enumerable.Cast<{readModelName}>((global::System.Collections.Generic.IEnumerable<object>)_result.Data!)";
        yield return $"[global::Xunit.FactAttribute] void should_return_the_expected_count() => global::System.Linq.Enumerable.Count({models}).ShouldEqual({expected.Results.Length});";
        var key = properties.Single(property => property.IsIdentifier);
        foreach (var (result, index) in expected.Results.Select((result, index) => (result, index)))
        {
            var selection = $"global::System.Linq.Enumerable.Single({models}, model => model.{context.MemberNames.Property(key)} == {types.Value(result.Key, key.Type)})";
            yield return $"[global::Xunit.FactAttribute] void should_return_result_{index + 1}() => ({selection} is not null).ShouldBeTrue();";
            foreach (var value in result.Values.OrderBy(value => value.TargetProperty.ToString(), StringComparer.Ordinal))
            {
                var property = properties.Single(candidate => candidate.Id == value.TargetProperty);
                yield return $"[global::Xunit.FactAttribute] void should_return_result_{index + 1}_with_{Identifiers.ToSnakeCase(property.Name)}() => {selection}.{context.MemberNames.Property(property)}.ShouldEqual({types.Value(value.Value, property.Type)});";
            }
        }
    }

    static void Write(CSharpCodeBuilder builder, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            builder.Line(line);
        }
    }

    static void RenderDispose(CSharpCodeBuilder builder, bool foldReplay)
    {
        if (foldReplay)
        {
            builder.OpenBlock("public void Dispose()").Line("_readModelScenario.Dispose();").Line("_scenario.Dispose();").EndBlock();
            return;
        }

        builder.Line("public void Dispose() => _scenario.Dispose();");
    }
}
