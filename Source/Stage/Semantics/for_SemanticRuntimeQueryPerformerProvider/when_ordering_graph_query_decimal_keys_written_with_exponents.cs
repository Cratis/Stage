// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRuntimeQueryPerformerProvider;

// The graph fold writes decimal keys with G29, so 0.000001 is held as "1E-06". It must still order before 1.
public class when_ordering_graph_query_decimal_keys_written_with_exponents : Specification
{
    const string Source = """
        command reads protected

        concept PalletCode  : String
        concept CrateWeight : Decimal
        concept CrateName   : String

        type CrateSummary
          name CrateName

        type PalletSummary
          code PalletCode

        module Warehouse
          feature Storage
            slice StateView Loading
              event PalletPlaced
                code PalletCode
              event CratePlaced
                weight CrateWeight
                name   CrateName
              event CrateLoaded
                code   PalletCode
                weight CrateWeight

              graph Crates
                node Pallet
                  code PalletCode key
                node Crate
                  weight CrateWeight key
                  name   CrateName
                edge HOLDS source Pallet target Crate
                edge ON source Crate target Pallet

              projection CrateLayout => graph Crates
                node Pallet
                  from PalletPlaced key code
                    code = code
                node Crate
                  from CratePlaced key weight
                    weight = weight
                    name   = name
                edge HOLDS
                  from CrateLoaded source code target weight
                edge ON
                  from CrateLoaded source weight target code

              readmodel PalletWithCrates
                code   PalletCode key
                crates CrateSummary[]

              readmodel CrateWithPallets
                name    CrateName key
                pallets PalletSummary[]

              query PalletsWithCrates => PalletWithCrates[] graph Crates
                match pallet:Pallet
                return
                  code   = pallet.code
                  crates = collect pallet -holds:HOLDS-> crate:Crate
                    name = crate.name

              query CratesByWeight => CrateWithPallets[] graph Crates
                match crate:Crate
                return
                  name    = crate.name
                  pallets = collect crate -on:ON-> pallet:Pallet
                    code = pallet.code

              query LightestCrate => CrateWithPallets graph Crates
                match crate:Crate
                return
                  name    = crate.name
                  pallets = collect crate -on:ON-> pallet:Pallet
                    code = pallet.code
        """;

    SemanticRuntimeQueryPerformerProvider _provider = null!;
    string?[] _collected = [];
    string?[] _roots = [];
    string? _single;

    async Task Establish()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Warehouse"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("warehouse"), "warehouse", "Warehouse.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Warehouse", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics.Select(diagnostic => diagnostic.Message)));
        var compiled = SemanticExecutionPlan.Compile(compilation.Value.Model, []);
        Assert.True(compiled.Success, string.Join("; ", compiled.Issues.Select(issue => issue.Details)));
        var plan = compiled.Plan;
        var application = plan.Model.Application;
        var sources = 0;

        SemanticFact Fact(string name, params (string Property, SemanticValue Value)[] values)
        {
            var @event = application.Modules.SelectMany(module => module.Features).SelectMany(feature => feature.Slices).SelectMany(slice => slice.Events).Single(candidate => candidate.Name == name);
            var destination = SemanticValue.Text($"{++sources:x8}-0000-4000-8000-000000000000");
            return new SemanticFact(@event.Id, destination, [.. values.Select(value => new SemanticPropertyValue(@event.Properties.Single(property => property.Name == value.Property).Id, value.Value))])
            {
                Context = new SemanticEventContext(new SemanticEventSourceIdentity(SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Uuid), destination)),
                Occurred = DateTimeOffset.UnixEpoch
            };
        }

        // The heavier crate is placed and loaded first, so neither insertion order nor ordinal order ("1" < "1E-06") gives the expected order.
        var world = SemanticWorld.Create(
            [
                Fact("PalletPlaced", ("code", SemanticValue.Text("P1"))),
                Fact("CratePlaced", ("weight", SemanticValue.Number(1m)), ("name", SemanticValue.Text("one"))),
                Fact("CratePlaced", ("weight", SemanticValue.Number(0.000001m)), ("name", SemanticValue.Text("micro"))),
                Fact("CrateLoaded", ("code", SemanticValue.Text("P1")), ("weight", SemanticValue.Number(1m))),
                Fact("CrateLoaded", ("code", SemanticValue.Text("P1")), ("weight", SemanticValue.Number(0.000001m)))
            ],
            []);

        var runtime = new SemanticRuntime(plan, Substitute.For<IAppendSemanticFacts>(), world);
        _provider = new([runtime], [new DynamicTypeFactory()], [new HttpContextAccessor { HttpContext = new DefaultHttpContext() }]);
        var pallets = (await Rows("PalletsWithCrates")).Single();
        _collected = [.. pallets.Values["crates"].EnumerateArray().Select(crate => crate.GetProperty("name").GetString())];
        _roots = [.. (await Rows("CratesByWeight")).Select(row => row.Values["name"].GetString())];
        _single = ((DynamicReadModel)(await Perform("LightestCrate"))!).Values["name"].GetString();
    }

    [Fact] void should_collect_reached_nodes_in_numeric_key_order() => _collected.ShouldEqual(["micro", "one"]);
    [Fact] void should_return_roots_in_numeric_key_order() => _roots.ShouldEqual(["micro", "one"]);
    [Fact] void should_select_the_lowest_key_for_a_single_result() => _single.ShouldEqual("micro");

    async Task<DynamicReadModel[]> Rows(string query) => [.. ((IEnumerable<object>)(await Perform(query))!).Cast<DynamicReadModel>()];

    async Task<object?> Perform(string query)
    {
        var performer = _provider.Performers.Single(candidate => candidate.Name == query);
        return await performer.Perform(new QueryContext(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, []));
    }
}
