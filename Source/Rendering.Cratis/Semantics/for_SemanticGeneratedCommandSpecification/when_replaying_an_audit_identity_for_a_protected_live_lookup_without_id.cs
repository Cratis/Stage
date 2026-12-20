// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticGeneratedCommandSpecification;

public class when_replaying_an_audit_identity_for_a_protected_live_lookup_without_id : Specification
{
    const string Source = """
        concept EntryId : String
        policy Clerks
          require role "Clerk"
        module Registry
          feature Registration
            slice StateChange Register
              command Register
                entryId EntryId identifier
                produces Registered
                  for entryId
              event Registered
              specification Registers
                given caller
                  authenticated
                  id "authorization-subject"
                  role "Clerk"
                given identity
                  subject "audit-subject"
                  name "Audit Clerk"
                when Register entryId = "entry"
                then Registered
                  for "entry"
                then query EntryByKey
                  arguments
                    entryId = "entry"
                  result
                    entryId = "entry"
                    actor = "audit-subject:Audit Clerk:"
            slice StateView Entries
              readmodel Entry
                entryId EntryId key
                actor String
              query EntryByKey => observable Entry optional
                by entryId EntryId
                authorize Clerks
              projection Entries => Entry
                no automap
                from Registered
                  entryId = $eventSourceId
                  actor = `${$causedBy.subject}:${$causedBy.name}:${$causedBy.userName}`
        """;

    ExecutableSemanticModel _model = null!;
    SemanticId _specification;
    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        _model = invoice_model.Compile(Source);
        _specification = _model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Specifications).Single().Id;
    }

    void Because() => _plan = invoice_model.Plan(_model);

    [Fact]
    void should_report_the_specification_refusal() => _plan.Refusals.ShouldContain(refusal =>
        refusal.Artifact == _specification && refusal.Codes.Contains("STAGE-ESM-011"));
}
