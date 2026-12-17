// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Scene.for_SceneCommandReferences.given;

public class two_modules_sharing_a_command_name : two_modules_declaring_commands
{
    internal SemanticApplicationContext _context = null!;
    protected List<ArtifactRenderDiagnostic> _diagnostics = [];

    void Establish()
    {
        var model = Model();
        var options = new CratisRenderingOptions("InvoiceApp", "Invoices");
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan!, CratisRendering.CreateProfile(model.Application.Name, options), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        _context = new SemanticApplicationContext(request, options);
    }

    // The model both modules declare their shared command in; a specification may rename that command.
    protected virtual ExecutableSemanticModel Model() => invoice_model.Compile(Source("Issue", "Issue"));

    protected static JsonObject InvoicingScreen(params JsonNode[] content) => new()
    {
        ["name"] = "Invoices",
        ["path"] = new JsonArray("Billing", "Invoicing"),
        ["owner"] = "Billing.Invoicing.IssueInvoice",
        ["slotContent"] = new JsonObject { ["main"] = new JsonArray(content) }
    };

    protected static JsonObject Component(string name, string command) => new()
    {
        ["componentName"] = name,
        ["properties"] = new JsonObject { ["command"] = command }
    };

    protected JsonNode Resolve(JsonObject screen) =>
        JsonNode.Parse(SceneCommandReferences.Resolve(
            new JsonObject { ["screens"] = new JsonArray(screen) }.ToJsonString(),
            SceneCommandKeys.Allocate(_context),
            _context,
            _diagnostics))!["screens"]![0]!;
}
#endif
