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

public class when_ordering_graph_query_roots_by_key : Specification
{
    const string Source = """
        command reads protected

        concept ShelfCode  : String
        concept ShelfName  : String
        concept RackNumber : WholeNumber
        concept RackName   : String
        concept BookId     : Uuid

        type BookSummary
          id BookId

        module Library
          feature Storage
            slice StateView Layout
              event ShelfPlaced
                code ShelfCode
                name ShelfName
              event RackPlaced
                number RackNumber
                name   RackName
              event BookShelved
                code ShelfCode
              event BookRacked
                number RackNumber

              graph Shelves
                node Shelf
                  code ShelfCode key
                  name ShelfName
                node Book
                  bookId BookId key
                edge HOLDS source Shelf target Book

              graph Racks
                node Rack
                  number RackNumber key
                  name   RackName
                node Book
                  bookId BookId key
                edge HOLDS source Rack target Book

              projection ShelfLayout => graph Shelves
                node Shelf
                  from ShelfPlaced key code
                    code = code
                    name = name
                node Book
                  from BookShelved key $eventSourceId
                    bookId = $eventSourceId
                edge HOLDS
                  from BookShelved source code target $eventSourceId

              projection RackLayout => graph Racks
                node Rack
                  from RackPlaced key number
                    number = number
                    name   = name
                node Book
                  from BookRacked key $eventSourceId
                    bookId = $eventSourceId
                edge HOLDS
                  from BookRacked source number target $eventSourceId

              readmodel ShelfWithBooks
                name  ShelfName key
                books BookSummary[]

              readmodel RackWithBooks
                name  RackName key
                books BookSummary[]

              query ShelvesWithBooks => ShelfWithBooks[] graph Shelves
                match shelf:Shelf
                return
                  name  = shelf.name
                  books = collect shelf -holds:HOLDS-> book:Book
                    id = book.bookId

              query RacksWithBooks => RackWithBooks[] graph Racks
                match rack:Rack
                return
                  name  = rack.name
                  books = collect rack -holds:HOLDS-> book:Book
                    id = book.bookId
        """;

    SemanticRuntimeQueryPerformerProvider _provider = null!;
    string?[] _shelves = [];
    string?[] _racks = [];

    async Task Establish()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Library"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("library"), "library", "Library.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Library", SemanticDocumentSet.Create([document], catalog));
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

        // "9" < "10" numerically, "10" < "5x" and "5x" < "9" ordinally: only one rule may apply to a text key.
        var world = SemanticWorld.Create(
            [
                Fact("ShelfPlaced", ("code", SemanticValue.Text("9")), ("name", SemanticValue.Text("nine"))),
                Fact("ShelfPlaced", ("code", SemanticValue.Text("5x")), ("name", SemanticValue.Text("five-x"))),
                Fact("ShelfPlaced", ("code", SemanticValue.Text("10")), ("name", SemanticValue.Text("ten"))),
                Fact("RackPlaced", ("number", SemanticValue.Number(10)), ("name", SemanticValue.Text("ten"))),
                Fact("RackPlaced", ("number", SemanticValue.Number(9)), ("name", SemanticValue.Text("nine")))
            ],
            []);

        var runtime = new SemanticRuntime(plan, Substitute.For<IAppendSemanticFacts>(), world);
        _provider = new([runtime], [new DynamicTypeFactory()], [new HttpContextAccessor { HttpContext = new DefaultHttpContext() }]);
        _shelves = await Names("ShelvesWithBooks");
        _racks = await Names("RacksWithBooks");
    }

    [Fact] void should_order_text_keys_ordinally() => _shelves.ShouldEqual(["ten", "five-x", "nine"]);
    [Fact] void should_order_number_keys_numerically() => _racks.ShouldEqual(["nine", "ten"]);

    async Task<string?[]> Names(string query)
    {
        var performer = _provider.Performers.Single(candidate => candidate.Name == query);
        var result = await performer.Perform(new QueryContext(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, []));
        return [.. ((IEnumerable<object>)result!).Cast<DynamicReadModel>().Select(row => row.Values["name"].GetString())];
    }
}
