// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticCallers;

public class when_identifying_the_caller : Specification
{
    const string Subject = "urn:cratis:identity:subject";

    readonly Dictionary<string, string?> _identifiers = [];

    void Because()
    {
        _identifiers["differently cased"] = IdentifierOf(new ClaimsIdentity([new Claim("sub", "bob"), new Claim(Subject.ToUpperInvariant(), "alice")], "fixture"));
        _identifiers["blank"] = IdentifierOf(new ClaimsIdentity([new Claim(Subject.ToUpperInvariant(), " "), new Claim("sub", "alice")], "fixture"));
        _identifiers["one without"] = IdentifierOf(new ClaimsIdentity([], "fixture"), new ClaimsIdentity([new Claim("sub", "alice")], "fixture"));
    }

    [Fact] void should_let_the_preferred_claim_decide_in_any_casing() => _identifiers["differently cased"].ShouldEqual("alice");
    [Fact] void should_not_fall_back_from_a_blank_claim_in_any_casing() => _identifiers["blank"].ShouldBeNull();
    [Fact] void should_ignore_an_identity_without_an_identifier() => _identifiers["one without"].ShouldEqual("alice");

    static string? IdentifierOf(params ClaimsIdentity[] identities) => SemanticCallers.From(new ClaimsPrincipal(identities)).Id;
}
