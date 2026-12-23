// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Naming;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_exporting_event_contracts : given.a_translation_application
{
    const string Project = "Contracts.Events.Contracts";
    const string ManifestPath = $"{Project}/{Project}.json";

    [Fact]
    void should_describe_only_the_origins_public_events_in_constructor_order()
    {
        var plan = Plan(_model);
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        var expected = _model.Application.Modules.Single().Features.Single().Slices.Single(slice => slice.Name == "PublishOrderShipped").Events.Single();
        var artifact = plan.Artifacts.Single(artifact => artifact.RelativePath == ManifestPath);
        using var document = JsonDocument.Parse(artifact.Bytes.AsMemory());
        var manifest = document.RootElement;
        var contract = manifest.GetProperty("events").EnumerateArray().Single();

        manifest.GetProperty("version").GetInt32().ShouldEqual(1);
        manifest.GetProperty("eventStore").GetString().ShouldEqual(_model.Application.Name);
        manifest.GetProperty("project").GetString().ShouldEqual($"{Project}.csproj");
        contract.GetProperty("id").GetString().ShouldEqual(expected.StoredName ?? Identifiers.ToPascalCase(expected.Name));
        Assert.Equal(expected.Revision.Value, contract.GetProperty("generation").GetUInt32());
        contract.GetProperty("type").GetString().ShouldEqual("Contracts.Integration.Translation.PublishOrderShipped.OrderShipped");
        Assert.Equal(expected.Properties.Select(property => property.Name), contract.GetProperty("properties").EnumerateArray().Select(property => property.GetProperty("name").GetString()));
    }

    [Fact]
    void should_omit_the_manifest_when_only_private_and_foreign_events_remain()
    {
        var consumer = Transform(_model, slice => slice, include: slice => slice.Name != "PublishOrderShipped");
        var plan = Plan(consumer);
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        plan.Artifacts.ShouldNotContain(artifact => artifact.RelativePath == ManifestPath);
    }
}
#endif
