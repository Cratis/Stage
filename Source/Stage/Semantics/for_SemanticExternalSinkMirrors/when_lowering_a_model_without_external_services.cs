// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticExternalSinkMirrors;

public class when_lowering_a_model_without_external_services : Specification
{
    const string Source = """
        sink Reporting for readmodels

        concept PersonId : Uuid

        module Organization
          feature People
            slice StateView Directory
              event PersonRegistered
                personId PersonId
              readmodel Listing
                sink Reporting
                personId PersonId key
              projection BuildListing => Listing
                from PersonRegistered key personId
                  personId = personId
        """;

    ExternalSinkMirrors _result = null!;

    void Because()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Model"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "Model.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Model", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var model = ExecutableSemanticModel.Create(compilation.Value!.Model.LanguageVersion, compilation.Value.Model.SemanticVersion, compilation.Value.Model.Application);
        _result = SemanticExternalSinkMirrors.Lower(SemanticExecutionPlan.Compile(model).Plan, RealizedSinks.From(compilation.Value), name => throw new InvalidOperationException(name));
    }

    [Fact] void should_have_nothing_to_register() => _result.IsEmpty.ShouldBeTrue();
    [Fact] void should_leave_nothing_in_process() => _result.NotMirrored.ShouldBeEmpty();
}
