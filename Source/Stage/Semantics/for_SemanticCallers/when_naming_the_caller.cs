// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticCallers;

public class when_naming_the_caller : Specification
{
    const string Fallback = "preferred_username";

    readonly Dictionary<string, string?> _names = [];

    void Because()
    {
        _names["named"] = NameOf(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice"), new Claim(Fallback, "bob")], "fixture"));
        _names["fallback"] = NameOf(new ClaimsIdentity([new Claim(Fallback, "alice")], "fixture"));
        _names["conflicting"] = NameOf(new ClaimsIdentity([new Claim(ClaimTypes.Name.ToUpperInvariant(), "bob"), new Claim(ClaimTypes.Name, "alice")], "fixture"));
        _names["conflicting fallback"] = NameOf(new ClaimsIdentity([new Claim(Fallback, "alice"), new Claim(Fallback.ToUpperInvariant(), "bob")], "fixture"));
        _names["disagreeing identities"] = NameOf(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "fixture"), new ClaimsIdentity([new Claim(Fallback, "bob")], "fixture"));
        _names["empty"] = NameOf(new ClaimsIdentity([new Claim(ClaimTypes.Name, string.Empty), new Claim(Fallback, "alice")], "fixture"));
        _names["borrowing"] = NameOf(new ClaimsIdentity([], "fixture"), new ClaimsIdentity([new Claim(Fallback, "alice")]));
    }

    [Fact] void should_use_the_name_of_the_identity() => _names["named"].ShouldEqual("alice");
    [Fact] void should_use_the_preferred_user_name_without_a_name() => _names["fallback"].ShouldEqual("alice");
    [Fact] void should_have_no_name_when_differently_cased_name_claims_disagree() => _names["conflicting"].ShouldBeNull();
    [Fact] void should_have_no_name_when_differently_cased_fallback_claims_disagree() => _names["conflicting fallback"].ShouldBeNull();
    [Fact] void should_have_no_name_when_authenticated_identities_disagree() => _names["disagreeing identities"].ShouldBeNull();
    [Fact] void should_not_fall_back_from_an_empty_name() => _names["empty"].ShouldBeNull();
    [Fact] void should_not_take_the_name_of_an_unauthenticated_identity() => _names["borrowing"].ShouldBeNull();

    static string? NameOf(params ClaimsIdentity[] identities) => SemanticCallers.From(new ClaimsPrincipal(identities)).UserName;
}
