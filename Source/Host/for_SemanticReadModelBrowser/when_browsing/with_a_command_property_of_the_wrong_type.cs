// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticReadModelBrowser.given;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticReadModelBrowser.when_browsing;

public class with_a_command_property_of_the_wrong_type : a_browser
{
    const string Received = "synthetic-received-1284";
    HttpStatusCode _status;
    string _body = string.Empty;
    string[] _members = [];
    string _message = string.Empty;

    protected override LogLevel CapturedLevel => LogLevel.Trace;

    async Task Because()
    {
        using var response = await _client.PostAsync(CommandRoute, new StringContent(Payload.Replace("\"count\":7", $"\"count\":\"{Received}\""), Encoding.UTF8, "application/json"));
        _status = response.StatusCode;
        _body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(_body);
        var result = document.RootElement.EnumerateObject().Single(property => property.Name.Equals("validationResults", StringComparison.OrdinalIgnoreCase)).Value[0];
        _members = [.. result.EnumerateObject().Single(property => property.Name.Equals("members", StringComparison.OrdinalIgnoreCase)).Value.EnumerateArray().Select(member => member.GetString()!)];
        _message = result.EnumerateObject().Single(property => property.Name.Equals("message", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
    }

    [Fact] void should_answer_bad_request() => _status.ShouldEqual(HttpStatusCode.BadRequest);
    [Fact] void should_name_the_property_as_the_member() => _members.ShouldContainOnly(["count"]);
    [Fact] void should_tell_the_caller_what_was_received() => _message.ShouldContain($"received '{Received}'");
    [Fact] void should_capture_the_request_in_the_server_log() => Logged.ShouldContain(entry => entry.Contains(CommandRoute, StringComparison.Ordinal));
    [Fact] void should_not_log_the_received_value() => Logged.ShouldNotContain(entry => entry.Contains(Received, StringComparison.Ordinal));
    [Fact] void should_not_append_an_event() => _facts.DidNotReceive().Append(Arg.Any<IReadOnlyList<SemanticFact>>(), Arg.Any<SemanticCommandOccurrence>());
}
