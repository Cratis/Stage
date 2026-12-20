// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Specifications;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Runtime.for_StageIdentity;

public class when_the_caller_is_anonymous : Specification
{
    StageIdentity _provider = null!;
    StageIdentityDetails _identity = null!;

    void Establish()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "untrusted-id")]));
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } };
        _provider = new StageIdentity(accessor);
    }

    async Task Because() => _identity = await _provider.Resolve(CancellationToken.None);

    [Fact] void should_not_expose_any_identity_values() => _identity.Values.ShouldBeEmpty();
}
