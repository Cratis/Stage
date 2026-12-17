// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Diagnostics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.when_scanning;

public class with_malformed_content : given.stored_intents
{
    [Theory]
    [InlineData("{not json")]
    [InlineData("{\"slot\":{\"fact\":0,\"trigger\":0,\"invocation\":0},\"dispatchRef\":\"dispatch-ref-secret-1\"}")]
    [InlineData("{\"causeOccurrenceId\":\"cause-secret-1\",\"slot\":{\"fact\":0,\"trigger\":0,\"invocation\":0},\"dispatchRef\":\"\"}")]
    [InlineData("{\"causeOccurrenceId\":\"cause-secret-1\",\"slot\":{\"fact\":-1,\"trigger\":0,\"invocation\":0},\"dispatchRef\":\"dispatch-ref-secret-1\"}")]
    [InlineData("{\"causeOccurrenceId\":\"cause-secret-1\",\"slot\":{\"fact\":0,\"trigger\":1.5,\"invocation\":0},\"dispatchRef\":\"dispatch-ref-secret-1\"}")]
    [InlineData("{\"causeOccurrenceId\":\"cause-secret-1\",\"slot\":\"dispatch-ref-secret-1\",\"dispatchRef\":\"dispatch-ref-secret-1\"}")]
    [InlineData("""{"causeOccurrenceId":"\uD800","slot":{"fact":0,"trigger":1,"invocation":2},"dispatchRef":"dispatch-ref-secret-1"}""")]
    [InlineData("""{"causeOccurrenceId":"cause-secret-1","slot":{"fact":0,"trigger":1,"invocation":2},"dispatchRef":"dispatch-ref-secret-1","\uD800":0}""")]
    [InlineData("""{"causeOccurrenceId":"cause-secret-1","slot":{"fact":0,"trigger":1,"invocation":2,"\uD800":0},"dispatchRef":"dispatch-ref-secret-1"}""")]
    [InlineData("""{"\uD800":0,"causeOccurrenceId":"cause-secret-1","slot":{"fact":0,"trigger":1,"invocation":2},"dispatchRef":"dispatch-ref-secret-1"}""")]
    [InlineData("""{"causeOccurrenceId":"cause-secret-1","note":"\uDC00","slot":{"fact":0,"trigger":1,"invocation":2},"dispatchRef":"dispatch-ref-secret-1"}""")]
    void should_exclude_the_record_without_echoing_values(string content)
    {
        var inventory = SemanticDispatchIntents.Scan([Stored(0, content)]);
        inventory.Committed.ShouldBeEmpty();
        inventory.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["STAGE-ESM-096"]);
        inventory.Diagnostics[0].Severity.ShouldEqual(DiagnosticSeverity.Warning);
        inventory.Diagnostics[0].Message.ShouldNotContain(Reference);
        inventory.Diagnostics[0].Message.ShouldNotContain(Cause);
    }

    [Fact]
    void should_exclude_content_holding_an_unpaired_surrogate()
    {
        var inventory = SemanticDispatchIntents.Scan([Stored(0, Content(cause: $"cause{(char)0xD800}"))]);
        inventory.Committed.ShouldBeEmpty();
        inventory.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["STAGE-ESM-096"]);
    }
}
