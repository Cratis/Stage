// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

internal static class CratisScaffoldProtocolInputs
{
    static readonly HashSet<string> _names = [with(comparer: StringComparer.Ordinal),
        StringsCatalogInput.Name,
        ApplicationRealizationInput.Name,
        ModelAssetsInput.Name,
        PassiveReadModelsInput.Name,
        SinksInput.Name,
        RehearsalsInput.Name,
        OriginContractsInput.Name,
        AuthoringMetadataInput.Name,
        ExcludedReadModelsInput.Name,
        DomainPlacementInput.Name,
        ScreenPartitionsInput.Name,
        ReducerConventionInput.Name,
        ReducerMigrationInput.Name,
        RefusalModeInput.Name,
        StrictAcceptanceInput.Name,
        ArtifactFileHeader.InputName,
        FileHeaderInput.Name,
        "axon-render:file-header",
        ServiceLayoutInput.Name,
        SignedForwardedIdentityInput.Name,
        SourceLineMappingInput.Name,
        UserInterfaceInput.Name,
        UserInterfaceDomainsInput.Name
    ];

    internal static bool Contains(string name) => _names.Contains(name);
}
