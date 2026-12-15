// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_querying_with_a_caller_sourced_argument
{
    [Theory]
    [InlineData("id", "subject")]
    [InlineData("userName", "alice")]
    public async Task should_select_the_callers_row_instead_of_the_asserted_key(string identityMember, string callerKey)
    {
        var source = $$"""
            module Accounts
              feature Directory
                slice StateView Profiles
                  readmodel Profile
                    reader String key
                  query MyProfile => Profile optional
                    by reader String from $identity.{{identityMember}}
                  specification ReadsCallerProfile
                    given caller
                      authenticated
                      id "subject"
                      userName "alice"
                    given readmodel Profile
                      reader = "{{callerKey}}"
                    given readmodel Profile
                      reader = "other"
                    then query MyProfile
                      result
                        reader = "{{callerKey}}"
                  specification DoesNotReadAnotherProfile
                    given caller
                      authenticated
                      id "subject"
                      userName "alice"
                    given readmodel Profile
                      reader = "other"
                    then query MyProfile
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Accounts"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("profiles"), "profiles", "Profiles.play", source);
        var compilation = new SemanticModelCompiler().Compile("Accounts", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var model = compilation.Value.Model;
        var module = model.Application.Modules.Single();
        var feature = module.Features.Single();
        var slice = feature.Slices.Single();
        var readsCaller = slice.Specifications.Single(specification => specification.Name == "ReadsCallerProfile");
        var ignoresKey = slice.Specifications.Single(specification => specification.Name == "DoesNotReadAnotherProfile");
        var assertion = ignoresKey.ThenQueries.Single() with { Key = SemanticValue.Text("other") };
        var updated = slice with { Specifications = [readsCaller, ignoresKey with { ThenQueries = [assertion] }] };
        var application = model.Application with { Modules = [module with { Features = [feature with { Slices = [updated] }] }] };
        var plan = SemanticExecutionPlan.Compile(ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, application)).Plan;

        var report = await new SemanticSpecificationExecutor().Run(plan, new([readsCaller.Id, ignoresKey.Id]), new());

        Assert.All<SemanticId>([readsCaller.Id, ignoresKey.Id], id =>
        {
            var result = Assert.Single(report.Results, result => result.SpecificationId == id.ToString());
            Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, string.Join(';', result.Failures));
        });
    }
}
