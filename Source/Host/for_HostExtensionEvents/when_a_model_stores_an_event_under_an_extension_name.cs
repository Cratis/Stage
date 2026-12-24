// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticSeeds.given;
using Cratis.Stage.Host.Published;
using Xunit;
using StoredEventType = Cratis.Chronicle.Contracts.Sequences.EventType;

namespace Cratis.Stage.Host.for_HostExtensionEvents;

public class when_a_model_stores_an_event_under_an_extension_name : a_seeded_model
{
    const string Shared = "GiverGaveNoteOnScreen";
    SemanticExecutionPlan _distinct = null!;
    Exception? _refusal;
    Exception? _distinctRefusal;
    bool _isFact;

    void Establish()
    {
        Compile(string.Empty);
        _distinct = _plan;
        Compile(string.Empty, Model.Replace("ProductListed", Shared, StringComparison.Ordinal));
    }

    void Because()
    {
        _refusal = Catch.Exception(() => HostExtensionEvents.EnsureDistinct(_plan));
        _distinctRefusal = Catch.Exception(() => HostExtensionEvents.EnsureDistinct(_distinct));
        _isFact = HostExtensionEvents.IsFact(_plan, new StoredEventType { Id = Shared, Generation = 1 });
    }

    [Fact] void should_be_a_name_the_extensions_use() => HostExtensionEvents.Ids.ShouldContain(Shared);
    [Fact] void should_refuse_the_model_while_the_extension_is_enabled() => _refusal.ShouldBeOfExactType<PublishedModeRefused>();
    [Fact] void should_name_the_event() => _refusal!.Message.ShouldContain(Shared);
    [Fact] void should_accept_a_model_with_other_names() => _distinctRefusal.ShouldBeNull();
    [Fact] void should_read_the_event_as_a_fact_of_the_model() => _isFact.ShouldBeTrue();
}
