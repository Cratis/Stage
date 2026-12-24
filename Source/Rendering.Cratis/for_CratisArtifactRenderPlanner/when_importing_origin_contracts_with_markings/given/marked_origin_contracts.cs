// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_markings.given;

public class marked_origin_contracts : for_CratisArtifactRenderPlanner.given.origin_contract_imports
{
    protected const string MarkedConcept = "ShipmentOrderId";

    private protected static OriginContractsManifest MarkEventProperty(OriginContractsManifest manifest, string name, ImmutableArray<string> markings)
    {
        var properties = manifest.Events.Single().Properties;
        var property = properties.Single(item => item.Name == name);
        return WithEventProperties(manifest, properties.Replace(property, property with { Compliance = markings }));
    }

    private protected static OriginContractsManifest MarkCompositeMember(OriginContractsManifest manifest, string name, ImmutableArray<string> markings)
    {
        var composite = manifest.Definitions.Single(definition => definition.Kind == "composite");
        var member = composite.Properties.Single(property => property.Name == name);
        var marked = OriginContractDefinition.Create(composite.Type, composite.Kind, [], composite.Properties.Replace(member, member with { Compliance = markings }));
        return manifest with { Definitions = manifest.Definitions.Replace(composite, marked) };
    }

    protected static ExecutableSemanticModel MarkConcept(ExecutableSemanticModel model, SemanticConceptCompliance compliance) =>
        ExecutableSemanticModel.Create(LanguageVersion.V13, SemanticVersion.V13, model.Application with
        {
            Concepts = [.. model.Application.Concepts.Select(concept => concept.Name == MarkedConcept ? concept with { Compliance = compliance } : concept)]
        });
}
#endif
