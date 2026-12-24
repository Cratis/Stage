// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reflection;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_CratisEsmSupport;

public class when_accounting_for_registered_versions : Specification
{
    static readonly ImmutableArray<SemanticVersion> _refused =
    [
        new(37, 1), new(42, 0), new(50, 0), new(51, 0), new(52, 0),

        // Time is refused until storage preserves all seven fractional digits.
        new(86, 0),

        // $identity.userName in a policy is refused until Stage resolves the caller's user name (Cratis/Stage#1547).
        new(87, 0),

        // Presence tests in a production condition are refused until Stage evaluates and renders them (Cratis/Stage#1552).
        new(88, 0)
    ];

    SemanticVersion[] _registered = [];

    void Because() => _registered = [.. typeof(SemanticVersion)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => field.GetValue(null))
        .OfType<SemanticVersion>()];

    [Fact] void should_read_registered_versions() => _registered.ShouldNotBeEmpty();

    [Fact]
    void should_account_for_every_registered_version() =>
        string.Join(Environment.NewLine, _registered
            .Where(version => !IsAudited(version) && !_refused.Contains(version))
            .Select(version => $"ESM version {version} is not audited. Audit it and add it to CratisEsmSupport. If Stage should refuse it for now, add it to the refused list in this spec with the reason."))
            .ShouldEqual(string.Empty);

    [Fact] void should_only_list_registered_versions_as_refused() => _refused.Except(_registered).ShouldBeEmpty();

    [Fact] void should_not_list_audited_versions_as_refused() => _refused.Where(IsAudited).ShouldBeEmpty();

    static bool IsAudited(SemanticVersion version) =>
        CratisEsmSupport.Descriptor.Audited.Any(pair => pair.Semantics == version);
}
