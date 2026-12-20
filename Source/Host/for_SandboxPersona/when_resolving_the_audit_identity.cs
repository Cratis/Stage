// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Runtime;
using Xunit;

namespace Cratis.Stage.Host.for_SandboxPersona;

public class when_resolving_the_audit_identity : given.a_persona_model
{
    StageIdentityDetails _identity = null!;

    void Establish() => _principal = Create(Personas + "\n" + Menu);

    async Task Because()
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = _principal } };
        _identity = await new StageIdentity(accessor).Resolve(CancellationToken.None);
    }

    [Fact] void should_have_a_stable_subject() => _identity.Subject.ShouldEqual("persona:Shopper");
    [Fact] void should_have_the_display_name() => _identity.Name.ShouldEqual("Ada Lovelace");
}
