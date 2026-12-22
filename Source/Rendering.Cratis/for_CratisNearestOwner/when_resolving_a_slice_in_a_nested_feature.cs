// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisNearestOwner;

public class when_resolving_a_slice_in_a_nested_feature : for_CratisSemanticInventory.given.an_inventory_request
{
    SemanticId _innerFeature;
    SemanticApplicationContext _context = null!;
    (SemanticId Id, ArtifactRenderConstructKind Kind) _owner;

    void Establish()
    {
        const string innerName = "Registration";
        var original = _request.Model;
        var application = original.Application;
        var module = application.Modules.Single();
        var outer = module.Features.Single();
        _innerFeature = SemanticId.Create(SemanticAddress.ForFeature(ApplicationIdentity.Create(application.Name), module.Name, [outer.Name, innerName]));
        var inner = outer with { Id = _innerFeature, Name = innerName, Slices = [_registration], Features = [] };
        var nested = outer with { Slices = [_renaming], Features = [inner] };
        var model = ExecutableSemanticModel.Create(original.LanguageVersion, original.SemanticVersion, application with
        {
            Modules = [module with { Features = [nested] }]
        });
        var request = _request with
        {
            Model = model,
            ExecutionPlan = SemanticExecutionPlan.Compile(model).Plan,
            Scope = new(ArtifactRenderScopeKind.Slice, _registration.Id)
        };
        _context = new(request, _options);
    }

    void Because() => _owner = CratisNearestOwner.Resolve(_context, _registration.Id);

    [Fact] void should_choose_the_innermost_feature_as_the_error_owner() => _owner.ShouldEqual((_innerFeature, ArtifactRenderConstructKind.Feature));
}
