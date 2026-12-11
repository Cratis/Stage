// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.when_refusing_authproxy_back_channel_paths;

public class when_emitting_the_host_pipeline : for_CratisBackendApplicationScaffold.given.a_current_scaffold
{
    string _program = null!;

    void Because() => _program = Content("Program.cs");

    [Fact] void should_emit_the_reservation_the_specifications_run() => _program.ShouldContain(given.an_emitted_host_pipeline.ReservationLine);
    [Fact] void should_reserve_before_the_single_page_fallback() => _program.IndexOf(given.an_emitted_host_pipeline.ReservationLine, StringComparison.Ordinal).ShouldBeLessThan(_program.IndexOf("app.MapFallbackToFile", StringComparison.Ordinal));
}
