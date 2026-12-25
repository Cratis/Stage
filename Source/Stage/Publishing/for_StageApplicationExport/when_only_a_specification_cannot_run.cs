// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport;

public class when_only_a_specification_cannot_run : given.an_exportable_model
{
    const string WithBrokenSpecification = """
        module Projects
          feature Registration
            slice StateChange RegisterProject
              command RegisterProject
                projectId String identifier
                name String
                produces ProjectRegistered
                  for projectId
                  name = name
              event ProjectRegistered
                name String
              specification BrokenExpectation
                when RegisterProject
                  projectId = "second"
                  name = "Screenplay"
                then NoSuchEvent
                  for "second"
        """;

    StageApplicationPackage _package = null!;

    void Because() =>
        _package = StageApplicationExport.Export(Request() with { ModelFiles = new Dictionary<string, string> { ["shop.play"] = Secured, ["projects.play"] = WithBrokenSpecification } });

    [Fact] void should_report_only_specifications() => _package.UnsupportedParts.Select(part => part.Kind).Distinct().ShouldContainOnly("specification");
    [Fact] void should_name_the_specification() => _package.UnsupportedParts.Select(part => part.Name).ShouldContainOnly("BrokenExpectation");
    [Fact] void should_not_expect_the_published_host_to_run_it() => _package.UnsupportedParts.Any(part => part.MayRunWhenPublished).ShouldBeFalse();
}
