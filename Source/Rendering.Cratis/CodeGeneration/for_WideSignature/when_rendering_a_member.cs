// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Xunit;

namespace Cratis.Stage.Rendering.Cratis.CodeGeneration.for_WideSignature;

public class when_rendering_a_member
{
    [Fact] void should_leave_a_member_at_the_limit_alone() => Assert.DoesNotContain("ARC0036", Render(Required(6)));
    [Fact] void should_not_count_optional_parameters() => Assert.DoesNotContain("ARC0036", Render([.. Required(6), "string? search = null"]));

    [Fact]
    void should_exempt_only_the_member_that_exceeds_the_limit()
    {
        var directives = Render(Required(7)).ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.StartsWith("#pragma", StringComparison.Ordinal) || line.Contains("Handle(", StringComparison.Ordinal) || line.Contains("return;", StringComparison.Ordinal))
            .Select(line => line.Trim());

        Assert.Collection(
            directives,
            line => Assert.StartsWith("#pragma warning disable ARC0036", line),
            line => Assert.StartsWith("public void Handle(", line),
            line => Assert.Equal("return;", line),
            line => Assert.Equal("#pragma warning restore ARC0036", line));
    }

    static string[] Required(int count) => [.. Enumerable.Range(1, count).Select(number => $"IService{number} service{number}")];

    static string Render(string[] parameters) => new CSharpCodeBuilder()
        .Namespace("Shop.Orders")
        .OpenBlock("public class PlaceOrder")
        .BeginMember(parameters)
        .OpenBlock($"public void Handle({string.Join(", ", parameters)})")
        .Line("return;")
        .EndBlock()
        .EndMember(parameters)
        .EndBlock()
        .ToString();
}
