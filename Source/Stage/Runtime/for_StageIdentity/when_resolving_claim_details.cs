// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Specifications;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Runtime.for_StageIdentity;

public class when_resolving_claim_details : Specification
{
    StageIdentity _provider = null!;
    StageIdentityDetails _identity = null!;

    void Establish()
    {
        var claims = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "caller-id"),
                new Claim(ClaimTypes.Name, "Ada Lovelace"),
                new Claim("preferred_username", "ada"),
                new Claim("sub", "caller-subject")
            ],
            "spec",
            "preferred_username",
            ClaimTypes.Role);
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(claims) } };
        _provider = new StageIdentity(accessor);
    }

    async Task Because() => _identity = await _provider.Resolve(CancellationToken.None);

    [Fact] void should_use_the_name_identifier_as_the_id() => _identity.Id.ShouldEqual("caller-id");
    [Fact] void should_use_the_name_claim_as_the_display_name() => _identity.Name.ShouldEqual("Ada Lovelace");
    [Fact] void should_use_the_identity_name_as_the_user_name() => _identity.UserName.ShouldEqual("ada");
    [Fact] void should_prefer_the_subject_claim_to_the_name_identifier() => _identity.Subject.ShouldEqual("caller-subject");
    [Fact] void should_keep_modeled_identity_paths_case_insensitive() => _identity.Values["USERNAME"].ShouldEqual("ada");
}
