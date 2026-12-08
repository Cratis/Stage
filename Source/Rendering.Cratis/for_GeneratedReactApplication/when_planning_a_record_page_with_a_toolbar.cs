// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json.Nodes;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Files;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_GeneratedReactApplication;

/// <summary>
/// A record page whose header carries a toolbar button for a command on the shown record: the rendered application's scene
/// keeps the toolbar and the button, in the header slot the page's template offers.
/// </summary>
public class when_planning_a_record_page_with_a_toolbar : Specification
{
    const string Source = """
        domain Cratis.RecordPages

        concept CustomerId   : Uuid
        concept CustomerName : String
        concept City         : String

        policy IsAnyone
          require role "Anyone"

        persona Manager
          description "Looks after customers"
          policy IsAnyone

        layout AppShell
          category Shell
          topbar
          navigation
          outlet Navigation of navigation in navigation
          content
          footer

          outlet sidebar of navigation
            default customers title "Customers" icon users target Customers.Customers

          arrangement flow
            column
              topbar height 56
              row
                navigation width 240
                content grow
              footer height 32

        ui profile Desktop
          target platform web
          target size regular
          packages
            Cratis.Components
            PrimeReact
            Cratis.Blueprint.Default
          root template AppShell

        module Customers
          description "Customers"
          authorize IsAnyone

          feature Customers
            description "Every customer"

            slice StateChange RegisterCustomer
              command RegisterCustomer
                customerId CustomerId identifier
                name       CustomerName
                city       City

                produces CustomerRegistered
                  for customerId
                  name = name
                  city = city

              event CustomerRegistered
                name CustomerName
                city City

            slice StateChange RenameCustomer
              command RenameCustomer
                customerId CustomerId identifier
                name       CustomerName

                produces CustomerRenamed
                  for customerId
                  name = name

              event CustomerRenamed
                name CustomerName

              screen RenameCustomer
                fits dialog
                action RenameCustomer

            slice StateView CustomerDetail
              readmodel CustomerRow
                customerId CustomerId
                name       CustomerName
                city       City

              query CustomerById => CustomerRow optional
                by customerId CustomerId
                authorize IsAnyone

              projection CustomerRowProjection => CustomerRow
                from CustomerRegistered
                  customerId = $eventSourceId
                  name = name
                  city = city

              screen CustomerPage
                template blueprint Cratis.Blueprint.Default RecordPage version "^1.0"
                  header
                    toolbar actions
                      button rename title "Rename customer" slice RenameCustomer
                  summary
                    data CustomerRow via query CustomerById by customerId
                    summary CustomerRow
                      field name label "Name"

        """;

    string _folder = null!;
    JsonObject _toolbar = null!;

    void Establish()
    {
        _folder = Path.Combine(Path.GetTempPath(), "stage-record-page-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "customers.play"), Source);
    }

    async Task Because()
    {
        var loaded = await SemanticModelLoader.LoadFromPathAsync(_folder, null, "RecordPages");
        var compilation = new PlayFileCompiler().CompileFolder(_folder).Result;
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var scene = new ScreenplaySceneVisitor().Visit(compilation.Value);
        var options = new CratisRenderingOptions("RecordPages", "RecordPages");
        var profile = CratisRendering.CreateProfile("RecordPages", options, scene, null, null, null);
        var plan = new CratisArtifactRenderPlanner().Plan(new ArtifactRenderRequest(loaded.Model, loaded.Plan, profile, new(ArtifactRenderScopeKind.Application, loaded.Model.Application.Id))
        {
            ImplementationRequirements = loaded.ImplementationRequirements,
            ImplementationContents = loaded.ImplementationContents,
            AttachmentDiagnostics = loaded.AttachmentDiagnostics,
            TypedContextDescriptors = loaded.TypedContextDescriptors
        });
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics.Select(_ => $"{_.Code}: {_.Message}")));

        var document = JsonNode.Parse(Encoding.UTF8.GetString(plan.Artifacts.Single(artifact => artifact.RelativePath == StageSceneDocument.RelativePath).Bytes.AsSpan())).AsObject();
        var page = document["screens"].AsArray().Single(screen => screen["name"].GetValue<string>() == "CustomerPage");
        _toolbar = page["slotContent"]["header"].AsArray().Single().AsObject();
    }

    void Destroy() => Directory.Delete(_folder, true);

    [Fact] void should_keep_the_toolbar_as_an_outlet_of_actions() => _toolbar["properties"]["kind"].GetValue<string>().ShouldEqual("actions");
    [Fact] void should_keep_the_button_that_opens_the_command_of_the_slice() => _toolbar["properties"]["items"].AsArray().Single()["slice"].GetValue<string>().ShouldEqual("Customers.Customers.RenameCustomer");
}
