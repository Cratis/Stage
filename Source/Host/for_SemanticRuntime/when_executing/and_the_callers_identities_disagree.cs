// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Arc.Commands;
using Cratis.Arc.Validation;
using Cratis.Execution;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_executing;

public class and_the_callers_identities_disagree : a_semantic_runtime
{
    CommandResult _result = null!;

    async Task Because()
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new([new ClaimsIdentity([new Claim("sub", "alice")], "fixture"), new ClaimsIdentity([new Claim("sub", "bob")], "fixture")])
            }
        };
        var type = new SemanticRuntimeCommandHandlerProvider([_runtime], [new DynamicTypeFactory()], [accessor]).Handlers.Single().CommandType;
        var command = (DynamicCommand)Activator.CreateInstance(type)!;
        command.Data["projectId"] = JsonSerializer.SerializeToElement("3fa85f64-5717-4562-b3fc-2c963f66afa6");
        command.Data["name"] = JsonSerializer.SerializeToElement("Stage");

        _result = await new SemanticRuntimeCommandFilter([_runtime], [accessor]).OnExecution(new(CorrelationId.New(), type, command, [], []));
    }

    [Fact] void should_refuse_the_request_as_malformed() => _result.ValidationResults.Single().Reason.ShouldEqual(ValidationResultReason.MalformedRequest);
    [Fact] void should_name_the_member() => _result.ValidationResults.Single().Message.ShouldContain("$identity.id");
    [Fact] void should_not_disclose_the_claims() => _result.ValidationResults.Single().Message.ShouldNotContain("alice");
}
