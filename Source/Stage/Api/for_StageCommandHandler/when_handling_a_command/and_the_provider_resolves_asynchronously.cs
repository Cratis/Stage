// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Commands;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Commands;
using Cratis.Stage.Runtime;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Api.for_StageCommandHandler.when_handling_a_command;

public class and_the_provider_resolves_asynchronously : given.a_command_handler
{
    IProvideStageIdentity _provider = null!;
    IReadOnlyDictionary<string, string> _caller = null!;

    void Establish()
    {
        _provider = Substitute.For<IProvideStageIdentity, IResolveStageIdentity>();
#pragma warning disable CA2012 // NSubstitute configures the returned ValueTask; it is never consumed here.
        ((IResolveStageIdentity)_provider).Resolve(Arg.Any<CancellationToken>())
            .Returns(new ValueTask<StageIdentityDetails>(new StageIdentityDetails(new Dictionary<string, string> { ["id"] = "resolved-caller" })));
#pragma warning restore CA2012
        _identity = _provider;
        _appender
            .Append(Arg.Any<string>(), Arg.Any<IReadOnlyList<ProducedEventPayload>>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _caller = (IReadOnlyDictionary<string, string>)call[2];
                return Task.FromResult<CommandResult?>(null);
            });
    }

    async Task Because() => await HandlerFor("invoiceId").Handle(ContextFor("""{"invoiceId":"invoice"}"""));

    [Fact] void should_append_with_the_resolved_caller() => _caller["id"].ShouldEqual("resolved-caller");
    [Fact] void should_not_read_the_synchronous_identity() => _provider.DidNotReceive().Current();
}
