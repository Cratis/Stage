// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Specifications.Commands;
using Cratis.Stage.Specifications.Types;
using NSubstitute;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_placing_a_sourceless_given_for_a_rejected_command : Specification
{
    // The renderer specification of the same name places this given on the same stream.
    const string Source = """
        module Scheduling
          feature Windows
            slice StateChange Keep
              command Keep
                id String identifier
                other String
                to DateTime
                produces when to >= "2026-01-01T00:00:00Z"
                  Kept
                    for other
              event Kept
              event Opened
              specification MissingOffset
                given Opened
                when Keep
                  id = "window"
                  other = "elsewhere"
                  to = "2026-01-02T00:00:00.0000000"
                then error "DateTime command property 'to' requires an explicit offset or Z."
        """;

    readonly List<EventSourceId> _sources = [];

    async Task Because()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("SourcelessPlacement"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "app.play", Source);
        var compilation = new SemanticModelCompiler().Compile("SourcelessPlacement", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value!.Model).Plan!;
        var specification = plan.Specifications.Values.Single();
        var log = Substitute.For<IEventLog>();
        log.Append(new EventSourceId("any"), new object(), occurred: null).ReturnsForAnyArgs(call =>
        {
            _sources.Add(call.Arg<EventSourceId>());
            return AppendResult.Success(CorrelationId.New(), EventSequenceNumber.First);
        });
        await using var context = new SemanticRunContext(typeof(object), plan.Commands[specification.When!.Command], specification, new(), new SemanticRuntimeTypes(plan), log, plan);

        await context.Append(specification.GivenEvents.Single(), CancellationToken.None);
    }

    // A rejected command takes no production, so the given is not placed on the first production's destination.
    [Fact] void should_place_it_where_no_action_source_applies() => _sources.ShouldContainOnly(new EventSourceId(SemanticSourcelessGivens.NoActionSourceValue));
}
