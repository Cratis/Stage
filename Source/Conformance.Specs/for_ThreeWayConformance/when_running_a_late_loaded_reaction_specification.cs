// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Text;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSources;
using Cratis.Chronicle.Testing;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_ThreeWayConformance;

public class when_running_a_late_loaded_reaction_specification
{
    [Fact]
    async Task should_deliver_the_trigger_and_pass_the_generated_assertions()
    {
        // Discover the host's referenced artifacts before the generated assembly exists.
        var hostArtifacts = Defaults.Instance.ClientArtifactsProvider;
        var model = an_observer_filter_model.Create();
        var plan = CratisRendering.Plan(model, SemanticExecutionPlan.Compile(model).Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("ObserverFilters", "ObserverFilters"));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        var files = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));
        var assembly = RenderedOutput.Load(files, clientOnly: true);
        var types = assembly.GetTypes();
        Assert.DoesNotContain(hostArtifacts.EventTypes, type => type.Assembly == assembly);
        var defaults = new Defaults(new InMemoryClientArtifactsProvider
        {
            EventTypes = [.. types.Where(type => type.IsDefined(typeof(EventTypeAttribute)))],
            EventSources = [.. types.Where(type => type.IsDefined(typeof(EventSourceAttribute)))]
        });
        var specification = Assert.Single(types, type => type.IsSubclassOf(typeof(Specification)));
        var factory = specification.GetMethod("WithReactorDefaults", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(factory);
        var fixture = Assert.IsType<Specification>(factory.Invoke(null, [defaults]), exactMatch: false);
        using var ownedFixture = Assert.IsType<IDisposable>(fixture, exactMatch: false);
        try
        {
            await fixture.InitializeAsync();
            var facts = specification.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.IsDefined(typeof(FactAttribute))).ToArray();
            Assert.NotEmpty(facts);
            foreach (var fact in facts)
            {
                fact.Invoke(fixture, null);
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }
}
#endif
