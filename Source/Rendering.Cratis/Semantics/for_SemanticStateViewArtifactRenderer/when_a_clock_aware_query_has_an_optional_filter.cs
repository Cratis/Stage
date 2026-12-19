// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Text;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_a_clock_aware_query_has_an_optional_filter
{
    const string Source = """
        module Work
          feature Tasks
            slice StateView List
              readmodel TaskView
                name String key
                owner String
                dueOn Date
              query Overdue => TaskView[]
                filter owner String optional
                filter dueOn < today
              query WatchOverdue => observable TaskView[]
                filter owner String optional
                filter dueOn < today
              query Classified => TaskView[]
                filter owner String optional
                tone dueState
                  danger "Overdue" when dueOn < today
                  otherwise success "Not due"
              query WatchClassified => observable TaskView[]
                filter owner String optional
                tone dueState
                  danger "Overdue" when dueOn < today
                  otherwise success "Not due"
              event TaskScheduled
                name String
                owner String
                dueOn Date
              projection TaskViewProjection => TaskView
                from TaskScheduled key name
                  name = name
                  owner = owner
                  dueOn = dueOn
        """;

    static readonly Lazy<Assembly> _application = new(() =>
    {
        var plan = invoice_model.Plan(invoice_model.Compile(Source));
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
        var files = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))).ToArray();
        return RenderedOutput.Load(files, clientOnly: true);
    });

    [Theory]
    [InlineData("Overdue")]
    [InlineData("WatchOverdue")]
    [InlineData("Classified")]
    [InlineData("WatchClassified")]
    public void should_put_every_optional_filter_last(string query)
    {
        var parameters = _application.Value.GetTypes().Single(type => type.Name == "TaskView")
            .GetMethod(query, BindingFlags.Public | BindingFlags.Static)!.GetParameters();
        var owner = Array.FindIndex(parameters, parameter => parameter.Name == "owner");
        Assert.True(parameters[owner].HasDefaultValue);
        Assert.Equal(parameters.Length - 1, owner);
    }
}
#endif
