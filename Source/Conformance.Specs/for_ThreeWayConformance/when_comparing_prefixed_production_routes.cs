// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_SpecificationRenderer.given;
using Xunit;
using Xunit.Abstractions;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_comparing_prefixed_production_routes(when_comparing_prefixed_production_routes.context fixture, ITestOutputHelper output) : IClassFixture<when_comparing_prefixed_production_routes.context>
{
    [Fact] void should_declare_a_prefix_on_the_simple_stream() => Assert.Contains("prefix \"txn:\"", context.PrefixedSource, StringComparison.Ordinal);
    [Fact] void should_declare_a_prefix_on_the_composite_stream() => Assert.Contains("prefix \"p|%\"", context.PrefixedSource, StringComparison.Ordinal);
    [Fact] void should_run_a_composite_override_from_a_literal() => Assert.Contains(fixture.Outcomes, outcome => outcome.Contains("LiteralOverride: Reference=Passed, Stage=Passed, Rendered=Passed", StringComparison.Ordinal));
    [Fact] void should_run_a_composite_override_from_a_property() => Assert.Contains(fixture.Outcomes, outcome => outcome.Contains("PropertyOverride: Reference=Passed, Stage=Passed, Rendered=Passed", StringComparison.Ordinal));
    [Fact] void should_fail_a_different_override_stream_identity_on_every_path() => Assert.Contains(fixture.Outcomes, outcome => outcome.Contains("WrongStream: Reference=Failed, Stage=Failed, Rendered=Failed", StringComparison.Ordinal));
    [Fact] void should_match_all_three_executions() => ThreeWayOutcomes.Report(fixture, output);

    public class context : a_three_way_application
    {
        internal static readonly string PrefixedSource = when_comparing_production_routes.context.Source
            .Replace("id \"stored-transactions\"\n    streamId String", "id \"stored-transactions\"\n    streamId String\n    prefix \"txn:\"", StringComparison.Ordinal)
            .Replace("id \"stored-archive\"\n    streamId String", "id \"stored-archive\"\n    streamId\n      month String\n      year String\n    prefix \"p|%\"", StringComparison.Ordinal)
            .Replace("streamId = \"archive-1\"", "streamId\n              month = \"archive-1\"\n              year = \"2026\"", StringComparison.Ordinal)
            .Replace("streamId = archive", "streamId\n              month = archive\n              year = \"2026\"", StringComparison.Ordinal)
            .Replace("streamId = \"2026-archive\"", "streamId\n              month = \"2026-archive\"\n              year = \"2026\"", StringComparison.Ordinal)
            .Replace("streamId = \"other-archive\"", "streamId\n              month = \"other-archive\"\n              year = \"2026\"", StringComparison.Ordinal);

        protected override string ApplicationName => "PrefixedRoutes";
        protected override string ProjectFile => "PrefixedRoutes.csproj";
        protected override bool ExpectFailedGeneratedTest => true;
        protected override bool RequireStageExecution => true;
        protected override IEnumerable<(string Form, ExecutableSemanticModel Model)> Models => [("prefixed-production-routes", routed_specifications.Compile(PrefixedSource))];
        Task Because() => Verify();
    }
}
#endif
