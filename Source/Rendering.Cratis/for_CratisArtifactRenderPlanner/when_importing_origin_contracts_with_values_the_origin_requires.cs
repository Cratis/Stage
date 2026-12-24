// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_importing_origin_contracts_with_values_the_origin_requires : given.origin_contract_imports
{
    const string PackageType = "Shipping.Common.Package";
    static readonly SemanticTypeReference _optionalNote = SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Text) with { IsOptional = true };
    static readonly SemanticProperty _note = new(SemanticId.Create(SemanticKind.Property, "note"), "note", _optionalNote, false);
    static readonly SemanticCompositeType _package = new(
        SemanticId.Create(SemanticKind.CompositeType, "Package"),
        "Package",
        [new(SemanticId.Create(SemanticKind.Property, "Package.note"), "note", _optionalNote, false)]);
    static readonly SemanticProperty _parcel = new(
        SemanticId.Create(SemanticKind.Property, "parcel"),
        "parcel",
        SemanticTypeReference.ForCompositeType(_package.Id),
        false);
    static readonly SemanticValue _text = SemanticValue.Text("Fragile");
    string _manifest = null!;
    CratisPlanResult _absent = null!;
    CratisPlanResult _absentMember = null!;
    CratisPlanResult _complete = null!;

    void Establish()
    {
        var note = new OriginContractProperty("note", "primitive", nameof(SemanticPrimitiveType.Text), null, false);
        var manifest = Manifest("Uuid") with { Version = 2, Types = [PackageType], Definitions = [OriginContractDefinition.Create(PackageType, "composite", [], [note])] };
        _manifest = WithEventProperties(manifest, [.. manifest.Events.Single().Properties, note, new("parcel", "composite", null, PackageType, false)]).Write();
    }

    void Because()
    {
        _absent = PlanImport(ProjectPath, _manifest, Receiving(SemanticValue.Null, Parcel(_text)));
        _absentMember = PlanImport(ProjectPath, _manifest, Receiving(_text, SemanticValue.Composite([])));
        _complete = PlanImport(ProjectPath, _manifest, Receiving(_text, Parcel(_text)));
    }

    [Fact] void should_refuse_an_absent_event_property() => Refusal(_absent).ShouldContain("property 'note' has no value");
    [Fact] void should_refuse_an_absent_composite_member() => Refusal(_absentMember).ShouldContain("property 'parcel.note' has no value");
    [Fact] void should_render_when_every_required_value_is_given() => _complete.Diagnostics.ShouldNotContain(diagnostic => diagnostic.Code == "STAGE-ESM-011");
    [Fact] void should_succeed_when_every_required_value_is_given() => _complete.Success.ShouldBeTrue();

    static string Refusal(CratisPlanResult result) => result.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-011").Message;

    static SemanticValue Parcel(SemanticValue note) => SemanticValue.Composite([new(_package.Properties.Single().Id, note)]);

    ExecutableSemanticModel Receiving(SemanticValue note, SemanticValue parcel)
    {
        var foreign = ForeignEvent().Id;
        var application = TransformSlices(_model.Application, slice => slice with
        {
            Events = [.. slice.Events.Select(contract => contract.Id == foreign ? contract with { Properties = [.. contract.Properties, _note, _parcel] } : contract)],
            Specifications = [.. slice.Specifications.Select(specification => specification.WhenAppended is { } append && append.EventContract == foreign
                ? specification with { WhenAppended = append with { Values = [.. append.Values, new(_note.Id, note), new(_parcel.Id, parcel)] } }
                : specification)]
        });
        return ExecutableSemanticModel.Create(_model.LanguageVersion, _model.SemanticVersion, application with { Types = [.. application.Types, _package] });
    }
}
#endif
