// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_publishing_a_scoped_render : given.a_localized_model
{
    const string Slice = "RegisterProject";
    const string Path = "Projects/Registration/RegisterProject/messages.en.json";
    const string WithoutSliceReference = "name not empty message \"Required\"";
    const string WithSliceReference = "name not empty message $strings.project.name";
    Dictionary<string, string> _destination = [];
    string _sharedSource = null!;

    void Establish()
    {
        _destination = Catalogs(Plan(Strings()));
        _sharedSource = Source.Replace(WithSliceReference, WithoutSliceReference, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_require_application_scope_when_the_slice_catalog_would_be_added_or_changed(bool alreadyExists)
    {
        var destination = alreadyExists ? _destination : Catalogs(Plan(Strings(), source: _sharedSource));
        var strings = Strings();
        strings["projects.en.strings"] = English.Replace("Project name is required", "Provide a project name", StringComparison.Ordinal);
        var plan = Plan(strings, slice: Slice);

        plan.Success.ShouldBeTrue();
        var check = CratisRendering.CheckPublication(plan, path => destination.GetValueOrDefault(path));
        Assert.IsType<CratisPublicationCheck.RequiresApplicationScope>(check).Paths.ShouldContainOnly(Path);
    }

    [Fact]
    void should_require_application_scope_when_the_slice_no_longer_has_a_catalog()
    {
        var plan = Plan(Strings(), source: _sharedSource, slice: Slice);

        plan.Success.ShouldBeTrue();
        Catalogs(plan).ShouldBeEmpty();
        Assert.IsType<CratisPublicationCheck.RequiresApplicationScope>(Check(plan)).Paths.ShouldContainOnly(Path);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    void should_allow_a_scoped_render_when_catalog_text_only_differs_in_line_endings(string lineEnding)
    {
        var plan = Plan(Strings(), slice: Slice);
        CratisRendering.CheckPublication(plan, path => _destination.GetValueOrDefault(path)?.Replace("\n", lineEnding, StringComparison.Ordinal))
            .ShouldBeOfExactType<CratisPublicationCheck.Compatible>();
    }

    [Fact]
    void should_allow_an_application_render_to_change_catalog_ownership() =>
        Check(Plan(Strings(), source: _sharedSource)).ShouldBeOfExactType<CratisPublicationCheck.Compatible>();

    CratisPublicationCheck Check(ArtifactRenderPlan plan) =>
        CratisRendering.CheckPublication(plan, path => _destination.GetValueOrDefault(path));
}
