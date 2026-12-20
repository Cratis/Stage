// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Contracts;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Host.for_StageEndpointMapper.given;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHttpBinding.when_querying;

public class with_a_modeled_id : a_routed_model
{
    (int Status, string Body, string? EndpointName) _implicit;
    (int Status, string Body, string? EndpointName) _explicit;

    async Task Establish()
    {
        var appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        var tail = (ISemanticFactTail)appender;
        tail.Tail().Returns(ulong.MaxValue);
        MapSemanticModel(EventModelLoader.LoadFromSource(Source), compiled_plan.From(Source), appender);
        var registered = await Request("POST", "/api/library/catalog/register-book/register-book", $$"""
            {"id":"{{BookId}}","title":"Screenplay"}
            """);
        registered.Status.ShouldEqual(200);
        tail.Tail().Returns(0UL);
    }

    async Task Because()
    {
        _implicit = await Request("GET", "/api/library/catalog/implicit-key/books");
        _explicit = await Request("GET", "/api/library/catalog/explicit-key/books");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_return_the_row_without_duplicate_properties(bool explicitMapping)
    {
        var response = explicitMapping ? _explicit : _implicit;
        response.Status.ShouldEqual(200);
        using var document = JsonDocument.Parse(response.Body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var row = Assert.Single(document.RootElement.GetProperty("data").EnumerateArray());
        row.GetProperty("id").GetString().ShouldEqual(BookId);
        row.GetProperty("title").GetString().ShouldEqual("Screenplay");
    }

    const string BookId = "4651c04d-b8c6-4945-b556-b621383eb6dd";

    const string Source = """
        concept BookId : Uuid
        module Library
          feature Catalog
            slice StateChange RegisterBook
              command RegisterBook
                id BookId identifier
                title String
                produces BookRegistered
                  for id
                  title = title
              event BookRegistered
                title String
            slice StateView ImplicitKey
              readmodel ImplicitBook
                id BookId key
                title String
              projection BuildImplicitBook => ImplicitBook
                from BookRegistered key $eventSourceId
                  title = title
              query Books => ImplicitBook[]
            slice StateView ExplicitKey
              readmodel ExplicitBook
                id BookId key
                title String
              projection BuildExplicitBook => ExplicitBook
                from BookRegistered key $eventSourceId
                  id = $eventSourceId
                  title = title
              query Books => ExplicitBook[]
        """;
}
