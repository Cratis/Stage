// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Globalization;
using System.Reflection;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_validating_with_icu_quoted_messages : given.a_localized_model
{
    Assembly _assembly = null!;

    void Establish()
    {
        var source = Source
            .Replace("projectId ProjectId", "projectId String", StringComparison.Ordinal)
            .Replace("name ProjectName", "name String", StringComparison.Ordinal);
        var strings = new Dictionary<string, string>
        {
            ["projects.en.strings"] = "project.name = \"Don''t omit '{PropertyName}'\"\nshared.required = \"It''s required\"\n",
            ["projects.nb.strings"] = "project.name = \"Bruk '{PropertyName}'\"\n"
        };
        _plan = Plan(strings, source: source);
        Assert.True(_plan.Success, opaque_policy_model.Errors(_plan));
        _assembly = opaque_policy_model.Compile(_plan);
    }

    [Theory]
    [InlineData("RegisterProject", "en", "Don't omit {PropertyName}", "$strings.project.name")]
    [InlineData("RegisterProject", "nb", "Bruk {PropertyName}", "$strings.project.name")]
    [InlineData("RegisterProject", "nb-NO", "Bruk {PropertyName}", "$strings.project.name")]
    [InlineData("RegisterProject", "fr-FR", "Don't omit {PropertyName}", "$strings.project.name")]
    [InlineData("RenameProject", "nb-NO", "It's required", "$strings.shared.required")]
    public void should_report_plain_text_and_keep_the_key(string command, string locale, string message, string key)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
            var result = validation_body_model.Validate(_assembly, command, "project", string.Empty);
            var failure = Assert.Single(result.Errors);
            failure.ErrorMessage.ShouldEqual(message);
            failure.CustomState.ShouldEqual(key);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
#endif
