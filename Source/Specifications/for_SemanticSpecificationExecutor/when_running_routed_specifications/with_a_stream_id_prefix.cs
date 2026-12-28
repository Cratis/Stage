// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Specifications.for_SemanticSpecificationExecutor.given;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor.when_running_routed_specifications;

public class with_a_stream_id_prefix : a_routed_plan
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    async Task should_compare_typed_keys_without_the_prefix(bool composite, bool prefixInAssertion, bool passed)
    {
        const string Prefix = "p|%";
        var stream = _plan.Model.Application.EventSources.Single().Streams.Single() with { StreamIdPrefix = Prefix };
        var expected = SemanticValue.Text(prefixInAssertion ? Prefix + "2026-10" : "2026-10");
        var then = _specification.ThenEvents.Single();
        var typedRoute = _command.Route!;
        var fixtureRoute = then.Route! with { StreamId = expected };
        if (composite)
        {
            var year = SemanticValue.Text("2026");
            stream = stream with
            {
                StreamIdType = null,
                StreamIdParts = [new("period", Text), new("year", Text)]
            };
            typedRoute = typedRoute with { StreamId = null, StreamIdParts = [new("period", typedRoute.StreamId!), new("year", SemanticExpression.FromValue(year))] };
            fixtureRoute = fixtureRoute with { StreamId = null, StreamIdParts = [new("period", expected), new("year", year)] };
        }

        await Run(Prefixed(_specification with { ThenEvents = [then with { Route = fixtureRoute }] }, _command with { Route = typedRoute }, stream));

        AssertParity(passed);
        _result.Trace.Facts.Single().Route!.StreamId.ShouldEqual(composite ? "p|%2026-10|2026" : "p|%2026-10");
    }

    [Fact]
    async Task should_reject_a_noncanonical_join_without_appending()
    {
        var stream = _plan.Model.Application.EventSources.Single().Streams.Single() with { StreamIdPrefix = "e" };
        var period = _command.Properties.Single(property => property.Name == "period");
        var specification = _specification with
        {
            When = _specification.When! with { Values = [.. _specification.When.Values.Select(value => value.TargetProperty == period.Id ? value with { Value = SemanticValue.Text("\u0301x") } : value)] },
            ThenEvents = [],
            ThenErrors = [new(null, SemanticStreamIdFormatter.FailureMessage(StreamIdFormatFailure.NotNfc))]
        };

        await Run(Prefixed(specification, _command, stream));

        AssertParity(true);
        _result.Trace.Facts.ShouldBeEmpty();
    }
    SemanticExecutionPlan Prefixed(SemanticSpecification specification, SemanticCommand command, SemanticEventStream stream)
    {
        var application = _plan.Model.Application;
        var source = application.EventSources.Single();
        var module = application.Modules.Single();
        var feature = module.Features.Single();
        var slice = feature.Slices.Single();
        return SemanticExecutionPlan.Compile(ExecutableSemanticModel.Create(LanguageVersion.V89, SemanticVersion.V89, application with
        {
            EventSources = [source with { Streams = [stream] }],
            Modules = [module with { Features = [feature with { Slices = [slice with { Commands = [command], Specifications = [specification] }] }] }]
        })).Plan!;
    }
}
