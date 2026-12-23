// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Diagnostics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Contracts.Semantics;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_reporting_an_unpopulated_item_action_form : given.a_model_path
{
    JsonDocument _status = null!;

    Task Establish() => File.WriteAllTextAsync(_path, """
        module Library
          form EditBookForm for EditBook
            field title label "Title"
            columns manual
              column title label "Title"
          feature Books
            screen Books
              table Book as AllBooks
                column title label "Title"
              action EditBook for item
                with id from item.id
            slice StateChange EditBook
              command EditBook
                id Uuid identifier
                title String
                edition String
                produces BookEdited
                  for id
                  title = title
              event BookEdited
                title String
            slice StateView Books
              readmodel Book
                id Uuid key
                title String
              query AllBooks => Book[]
              uses screen Books
              projection BooksProjection => Book
                from BookEdited
                  id = $eventSourceId
                  title = title
        """);

    async Task Because()
    {
        var notes = new List<SemanticModelLoadDiagnostic>();
        var issues = new List<StageUnsupportedIssue>();
        var (model, _) = await SemanticHost.LoadModel(_path, issues, notes);
        Assert.True(model is not null && issues.Count == 0, string.Join("; ", issues));

        await using var app = WebApplication.CreateBuilder().Build();
        SemanticHost.MapStatus(app, () => new("ready", new(model.Model.Application.Name), null), notes);
        var pipeline = new ApplicationBuilder(app.Services);
        pipeline.UseRouting();
        pipeline.UseEndpoints(endpoints =>
        {
            foreach (var source in ((IEndpointRouteBuilder)app).DataSources) endpoints.DataSources.Add(source);
        });
        await using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.Request.Method = "GET";
        context.Request.Path = "/stage/status";
        context.Response.Body = body;
        await pipeline.Build()(context);
        _status = JsonDocument.Parse(body.ToArray());
    }

    void Destroy() => _status?.Dispose();

    [Fact]
    void should_expose_the_warning_without_refusing_the_model()
    {
        _status.RootElement.GetProperty("state").GetString().ShouldEqual("ready");
        var warning = Assert.Single(_status.RootElement.GetProperty("notes").EnumerateArray(), note => note.GetProperty("code").GetString() == UnpopulatedItemForms.DiagnosticCode);
        warning.GetProperty("severity").GetInt32().ShouldEqual((int)DiagnosticSeverity.Warning);
    }

    [Fact]
    void should_expose_a_warning_for_the_unsupplied_required_input_on_the_adopted_screen()
    {
        var warning = Assert.Single(_status.RootElement.GetProperty("notes").EnumerateArray(), note => note.GetProperty("code").GetString() == UnpopulatedItemForms.MissingInputDiagnosticCode);
        warning.GetProperty("severity").GetInt32().ShouldEqual((int)DiagnosticSeverity.Warning);
    }
}
