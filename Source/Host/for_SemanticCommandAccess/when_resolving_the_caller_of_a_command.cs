// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Arc.Commands;
using Cratis.Execution;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticCommandAccess;

/// <summary>
/// The rendered counterpart is Rendering.Cratis' when_executing_caller_identity_mappings.
/// </summary>
public class when_resolving_the_caller_of_a_command
{
    [Fact]
    public void should_read_each_member_from_its_own_claim()
    {
        var occurrence = Occurrence(Identity("spec", ("sub", "subject-1"), (ClaimTypes.NameIdentifier, "identifier-1"), (ClaimTypes.Name, "Display Name"), ("preferred_username", "user-1")));

        Assert.Equal(("subject-1", "Display Name", "user-1"), (occurrence.Subject, occurrence.Name, occurrence.UserName));
    }

    [Fact]
    public void should_fall_back_to_the_name_identifier() =>
        Assert.Equal("identifier-1", Occurrence(Identity("spec", (ClaimTypes.NameIdentifier, "identifier-1"))).Subject);

    [Fact]
    public void should_not_read_an_unauthenticated_identity_next_to_an_authenticated_one() =>
        Assert.Equal("identifier-1", Occurrence(Identity("spec", (ClaimTypes.NameIdentifier, "identifier-1")), Identity(null, ("sub", "identifier-2"))).Subject);

    [Fact]
    public void should_not_pick_one_of_two_identities_that_disagree() =>
        Assert.Equal(string.Empty, Occurrence(Identity("spec", ("sub", "identifier-1")), Identity("spec", ("sub", "identifier-2"))).Subject);

    [Fact]
    public void should_have_no_values_for_an_anonymous_caller()
    {
        var occurrence = Occurrence(Identity(null, ("sub", "unverified"), (ClaimTypes.Name, "unverified"), ("preferred_username", "unverified")));

        Assert.Equal((string.Empty, string.Empty, string.Empty), (occurrence.Subject, occurrence.Name, occurrence.UserName));
    }

    static ClaimsIdentity Identity(string? authentication, params (string Type, string Value)[] claims) =>
        new(claims.Select(claim => new Claim(claim.Type, claim.Value)), authentication, "preferred_username", ClaimTypes.Role);

    static SemanticCommandOccurrence Occurrence(params ClaimsIdentity[] identities) =>
        SemanticCommandAccess.Occurrence(new CommandContext(CorrelationId.New(), typeof(object), new object(), [], []), new ClaimsPrincipal(identities));
}
