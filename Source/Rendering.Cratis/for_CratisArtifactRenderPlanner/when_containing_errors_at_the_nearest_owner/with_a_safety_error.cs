// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_a_safety_error
{
    [Theory]
    [InlineData("STAGE-ESM-016", true)]
    [InlineData("STAGE-ESM-056", false)]
    public void should_keep_safety_reasons_plan_wide(string code, bool unsupportedVersion)
    {
        var loaded = generation_rule_model.Load();
        var model = loaded.Model;
        var contents = loaded.ImplementationContents;
        if (unsupportedVersion)
        {
            typeof(ExecutableSemanticModel).GetField("<LanguageVersion>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(model, new LanguageVersion(86, 0));
            typeof(ExecutableSemanticModel).GetField("<SemanticVersion>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(model, new SemanticVersion(86, 0));
        }
        else
        {
            contents = contents.SetItem(loaded.ImplementationRequirements.Single().RequirementId, "return \"changed\";");
        }

        var request = new ArtifactRenderRequest(model, loaded.Plan, CratisRendering.CreateProfile(model.Application.Name, new("InvoiceApp", "Invoices")), new(ArtifactRenderScopeKind.Application, model.Application.Id))
        {
            IdentityCatalog = loaded.IdentityCatalog,
            SemanticIdentities = loaded.SemanticIdentities,
            ImplementationRequirements = loaded.ImplementationRequirements,
            ImplementationContents = contents,
            AttachmentDiagnostics = loaded.AttachmentDiagnostics,
            TypedContextDescriptors = loaded.TypedContextDescriptors
        };
        var plan = new CratisArtifactRenderPlanner().Plan(request);

        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);
        plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == code && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
        Assert.NotNull(plan.Inventory);
        plan.Inventory.Constructs.SelectMany(construct => construct.RefusalReasons).ShouldNotContain(reason => reason.Code == code);
    }
}
#endif
