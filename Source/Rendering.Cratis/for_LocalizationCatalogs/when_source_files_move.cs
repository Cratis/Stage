// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_source_files_move : given.a_localized_model
{
    Dictionary<string, string> _original = [];
    Dictionary<string, string> _moved = [];

    void Establish() => _original = Catalogs(Plan(Strings()));

    void Because() => _moved = Catalogs(Plan(
        new Dictionary<string, string>
        {
            ["moved/texts/renamed.en.strings"] = English,
            ["elsewhere/other.nb-no.strings"] = Norwegian
        },
        playPath: "moved/models/Renamed.play"));

    [Fact] void should_emit_catalogs() => _moved.ShouldNotBeEmpty();
    [Fact] void should_keep_every_catalog_path() => _moved.Keys.Order(StringComparer.Ordinal).ShouldContainOnly(_original.Keys.Order(StringComparer.Ordinal));
    [Fact] void should_keep_every_message_id_and_value() => _moved.All(catalog => _original[catalog.Key] == catalog.Value).ShouldBeTrue();
}
