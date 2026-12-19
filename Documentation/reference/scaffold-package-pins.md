---
title: Scaffold package pins
description: Keep rendered NuGet pins stable when you verify Stage against locally built Arc packages instead of the released versions in the central package catalog.
---

A normal Stage build gives the Cratis scaffold its NuGet versions from the same evaluated central package catalog that Stage uses for restore. No opt-in is needed for normal builds.

For a local Arc verification build that uses a package overlay, export `StageUseRepositoryScaffoldPins=true` in the build environment. The renderer then takes scaffold NuGet versions from the repository’s central package catalog before the overlay replaces any entries. The opt-in does not change restore or which assemblies Stage builds and runs against. Unset it when you return to normal builds.

The rendered project still names the stable repository package versions. Restoring that project alone does not verify the local Arc changes. A local round trip must compile and run the rendered application against the locally built Arc assemblies.

## How pins are resolved

The `Rendering.Cratis` project generates an internal `ScaffoldPackageVersions` class before it compiles. Each constant in it is the version the scaffold writes into the rendered `Directory.Packages.props` or frontend `package.json`. The generator is the `GenerateScaffoldPackageVersions` target in `Source/Rendering.Cratis/Rendering.Cratis.csproj`, and it reads versions from three places:

| Source | Used for |
| --- | --- |
| `PackageVersion` items from the evaluated central package catalog (`Directory.Packages.props`) | Most pins, such as `Cratis.Arc.MongoDB`, `Cratis.Chronicle`, `xunit` and `NSubstitute` |
| The `TelemetryAbstractionsVersionNet10` and `TelemetryAbstractionsVersionNet11` properties | `Microsoft.Extensions.Telemetry.Abstractions`, which must match the target framework of the rendered application |
| The Stage `Version` property | The `@cratis/stage.runtime` npm package, so a rendered frontend uses the release that rendered it |

In a normal build the target reads the live `PackageVersion` items. When `StageUseRepositoryScaffoldPins` is `true`, `Directory.Packages.props` copies its `PackageVersion` items into a separate `_StageRepositoryScaffoldPin` list at the end of the file, for the `Rendering.Cratis` project only. The target then reads that list instead. A package overlay that later replaces or changes `PackageVersion` entries therefore does not change what the scaffold renders. The repository does not contain the overlay itself, so how you apply one depends on your own verification setup.

## Example

Set the variable for the shell session or CI job that builds Stage, and only for that job:

```shell
export StageUseRepositoryScaffoldPins=true
dotnet build Source/Rendering.Cratis/Rendering.Cratis.csproj
unset StageUseRepositoryScaffoldPins
```

In a GitHub Actions job, scope it to the build step:

```yaml
- name: Build renderer against local Arc packages
  env:
    StageUseRepositoryScaffoldPins: "true"
  run: dotnet build Source/Rendering.Cratis/Rendering.Cratis.csproj
```

## What fails without the opt-in, and what fails with it

Without the opt-in, an overlay that changes `PackageVersion` entries also changes the versions the renderer writes. The rendered project then names the overlay versions, which may exist only in your local feed, so restoring the rendered project elsewhere can fail. The opt-in keeps the rendered versions at the stable repository values.

With the opt-in, the build validates the catalog and stops with one of these errors:

| Error code | Cause |
| --- | --- |
| `STAGE-MISSING-SCAFFOLD-PIN` | A required package has no version. Check `Directory.Packages.props`, or the Stage `Version` property for `@cratis/stage.runtime`. |
| `STAGE-DUPLICATE-SCAFFOLD-PIN` | A required package has more than one entry in `Directory.Packages.props`. |
| `STAGE-INVALID-SCAFFOLD-PIN` | A version is not an exact stable `major.minor.patch` number. Prerelease suffixes, ranges and floating versions are rejected. |

`STAGE-MISSING-SCAFFOLD-PIN` is raised in normal builds too. The other two checks run only with the opt-in.

## Keeping the scaffold and the catalog aligned

The spec `when_following_the_central_package_pins` in `Source/Rendering.Cratis/for_CratisBackendApplicationScaffold` compares the versions in the rendered `Directory.Packages.props` with the repository's own catalog. If you add a package to the scaffold, add its `_ScaffoldPackage` entry to the target and a matching `PackageVersion` to `Directory.Packages.props`, or the build reports a missing pin.
