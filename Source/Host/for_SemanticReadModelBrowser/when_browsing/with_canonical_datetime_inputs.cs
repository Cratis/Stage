// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticReadModelBrowser.given;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticReadModelBrowser.when_browsing;

public class with_canonical_datetime_inputs : a_browser
{
    const string Route = "/api/scheduling/windows/keep/keep";
    const string From = "2026-12-31T09:30:00.0000000Z";
    const string To = "2026-12-31T09:30:45.0000000Z";
    HttpStatusCode _status;
    HttpStatusCode _offsetlessStatus;
    string _stored = string.Empty;

    protected override string ModelSource => """
        module Scheduling
          feature Windows
            slice StateChange Keep
              command Keep
                id String identifier
                from DateTime
                to DateTime
                validate
                  require to >= from
                produces Kept
                  for id
                  from = from
                  to = to
              event Kept
                from DateTime
                to DateTime
        """;

    // The legacy engines refuse a chronological comparison; the semantic runtime under test executes it.
    protected override string LegacyModelSource => ModelSource.Replace("        validate\n          require to >= from\n", string.Empty, StringComparison.Ordinal);

    async Task Because()
    {
        var appended = new List<SemanticFact>();
        _ = _facts.Append(Arg.Do<IReadOnlyList<SemanticFact>>(appended.AddRange), Arg.Any<SemanticCommandOccurrence>());
        using var accepted = await Post($$"""{"id":"window","from":"{{From}}","to":"{{To}}"}""");
        _status = accepted.StatusCode;
        _stored = string.Join('|', appended.SelectMany(fact => fact.Values).Select(value => value.ToString()));
        _facts.ClearReceivedCalls();
        using var offsetless = await Post($$"""{"id":"window","from":"{{From}}","to":"2026-12-31T10:30"}""");
        _offsetlessStatus = offsetless.StatusCode;
    }

    Task<HttpResponseMessage> Post(string body) => _client.PostAsync(Route, new StringContent(body, Encoding.UTF8, "application/json"));

    [Fact] void should_accept_the_canonical_instants() => _status.ShouldEqual(HttpStatusCode.OK);
    [Fact] void should_store_the_exact_canonical_instant() => _stored.ShouldContain(To);
    [Fact] void should_reject_the_offsetless_instant() => _offsetlessStatus.ShouldEqual(HttpStatusCode.BadRequest);
    [Fact] void should_not_append_for_the_offsetless_instant() => _facts.DidNotReceive().Append(Arg.Any<IReadOnlyList<SemanticFact>>(), Arg.Any<SemanticCommandOccurrence>());
}
