// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Specifications;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Runtime.for_StageIdentity;

public class when_resolving_two_sequential_requests : Specification
{
    readonly HttpContextAccessor _accessor = new();
    StageIdentityDetails _first = null!;
    StageIdentityDetails _second = null!;

    async Task Because()
    {
        var provider = new StageIdentity(_accessor);
        _accessor.HttpContext = Request(new Claim("sub", "first-subject"), new Claim(ClaimTypes.Name, "First Caller"));
        _first = await provider.Resolve(CancellationToken.None);

        _accessor.HttpContext = Request(new Claim(ClaimTypes.NameIdentifier, "second-id"));
        _second = await provider.Resolve(CancellationToken.None);
        _accessor.HttpContext = null;
    }

    [Fact] void should_not_change_the_first_requests_result() => _first.Subject.ShouldEqual("first-subject");
    [Fact] void should_resolve_the_second_requests_own_identifier_as_the_subject() => _second.Subject.ShouldEqual("second-id");
    [Fact] void should_not_carry_the_first_requests_name_into_the_second() => _second.Name.ShouldBeNull();

    static DefaultHttpContext Request(params Claim[] claims) => new()
    {
        User = new ClaimsPrincipal(new ClaimsIdentity(claims, "spec"))
    };
}
