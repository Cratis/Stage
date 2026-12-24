// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisRendering;

public class when_checking_origin_contracts : Specification
{
    static readonly OriginContractsImport _shipping = Import("Shipping");
    static readonly OriginContractsImport _warehouse = Import("Warehouse");

    [Theory]
    [InlineData("missing import", OriginContractsImportProblemKind.InvalidManifest)]
    [InlineData("malformed manifest", OriginContractsImportProblemKind.InvalidManifest)]
    [InlineData("oversized manifest", OriginContractsImportProblemKind.InvalidManifest)]
    [InlineData("missing path", OriginContractsImportProblemKind.InvalidProjectPath)]
    [InlineData("absolute path", OriginContractsImportProblemKind.InvalidProjectPath)]
    [InlineData("MSBuild expression", OriginContractsImportProblemKind.InvalidProjectPath)]
    [InlineData("current directory segment", OriginContractsImportProblemKind.InvalidProjectPath)]
    [InlineData("later parent segment", OriginContractsImportProblemKind.InvalidProjectPath)]
    [InlineData("other project", OriginContractsImportProblemKind.ProjectMismatch)]
    [InlineData("same event store", OriginContractsImportProblemKind.DuplicateEventStore)]
    public void should_name_the_import_and_cause(string failure, OriginContractsImportProblemKind kind)
    {
        var faulty = failure switch
        {
            "missing import" => null!,
            "malformed manifest" => _warehouse with { Manifest = "{ \"eventStore\": \"Warehouse\"" },
            "oversized manifest" => _warehouse with { Manifest = _warehouse.Manifest + new string(' ', OriginContractsManifest.MaxBytes) },
            "missing path" => _warehouse with { ProjectPath = null! },
            "absolute path" => _warehouse with { ProjectPath = "/Warehouse/Warehouse.Events.Contracts.csproj" },
            "MSBuild expression" => _warehouse with { ProjectPath = "$(Warehouse)/Warehouse.Events.Contracts.csproj" },
            "current directory segment" => _warehouse with { ProjectPath = "./Warehouse/Warehouse.Events.Contracts.csproj" },
            "later parent segment" => _warehouse with { ProjectPath = "Warehouse/../Warehouse.Events.Contracts.csproj" },
            "other project" => _warehouse with { ProjectPath = "../Warehouse/Other.csproj" },
            _ => _shipping
        };

        var problem = CratisRendering.CheckOriginContracts([_shipping, faulty]).Single();

        problem.Kind.ShouldEqual(kind);
        problem.Import.ShouldEqual(1);
        problem.Code.ShouldEqual("STAGE-PLAN-035");
        problem.Message.ShouldNotContain("Warehouse");
        problem.Message.ShouldNotContain("Shipping");
        problem.Message.ShouldNotContain("Other.csproj");
    }

    [Fact]
    void should_report_only_the_limit_for_too_many_imports()
    {
        var problem = CratisRendering.CheckOriginContracts([.. Enumerable.Repeat(_shipping with { Manifest = "{}" }, 17)]).Single();

        problem.Kind.ShouldEqual(OriginContractsImportProblemKind.TooManyImports);
        problem.Import.ShouldBeNull();
    }

    [Fact]
    void should_report_every_faulty_import_in_order()
    {
        var problems = CratisRendering.CheckOriginContracts([_shipping with { ProjectPath = "/Shipping.Events.Contracts.csproj" }, _warehouse, _shipping]);

        string.Join(", ", problems.Select(problem => $"{problem.Import}: {problem.Kind}")).ShouldEqual("0: InvalidProjectPath, 2: DuplicateEventStore");
    }

    [Fact]
    void should_accept_what_the_profile_accepts()
    {
        ImmutableArray<OriginContractsImport> imports = [.. Enumerable.Range(1, 16).Select(index => Import($"Origin{index}"))];
        var profile = CratisRendering.CreateProfile("Billing", new CratisRenderingOptions("Billing", "Billing"));

        CratisRendering.CheckOriginContracts(imports).ShouldBeEmpty();
        CratisRendering.WithOriginContracts(profile, imports).Inputs.Count(input => input.Name == OriginContractsInput.Name).ShouldEqual(1);
    }

    [Fact]
    void should_accept_no_imports() => CratisRendering.CheckOriginContracts(default).ShouldBeEmpty();

    static OriginContractsImport Import(string store)
    {
        var project = $"{store}.Events.Contracts.csproj";
        var manifest = new OriginContractsManifest(
            1, store, project, [], [new($"{store}Opened", 1, $"{store}.{store}Opened", OriginContractsManifest.Shape([]), [])]);
        return new($"../{store}/{project}", manifest.Write());
    }
}
