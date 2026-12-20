// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_executing_query_tones(when_executing_query_tones.context fixture) : IClassFixture<when_executing_query_tones.context>
{
    [Fact] void should_build_without_warnings() => fixture.Warnings.ShouldEqual(string.Empty);
    [Fact] void should_decorate_rows_with_the_first_matching_case_and_leave_an_unmatched_row_empty() => fixture.Results.ShouldContain("Passed!");

    public class context : a_generated_application
    {
        public string Warnings { get; private set; } = string.Empty;
        public string Results { get; private set; } = string.Empty;

        protected override ArtifactRenderPlan CreatePlan() => invoice_model.Plan(invoice_model.Compile(a_query_tone_model.Source));

        async Task Because()
        {
            AddGeneratedSpecification("QueryTones.cs", a_query_tone_probe.Source);
            Warnings = BuildWarnings(await Run("query-tones-build.log", "build", "InvoiceApp.csproj", "-c", "Debug", "-warnaserror", "--nologo"));
            Results = await Run("query-tones-test.log", "test", "InvoiceApp.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo");
        }
    }
}
#endif
