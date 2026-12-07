---
title: Scaffold package pins
description: Keep rendered NuGet pins stable when you verify Stage against locally built Arc packages instead of the released versions in the central package catalog.
---

A normal Stage build gives the Cratis scaffold its NuGet versions from the same evaluated central package catalog that Stage uses for restore. No opt-in is needed for normal builds.

For a local Arc verification build that uses a package overlay, export `StageUseRepositoryScaffoldPins=true` in the build environment. The renderer then takes scaffold NuGet versions from the repository’s central package catalog before the overlay replaces any entries. The opt-in does not change restore or which assemblies Stage builds and runs against. Unset it when you return to normal builds.

The rendered project still names the stable repository package versions. Restoring that project alone does not verify the local Arc changes. A local round trip must compile and run the rendered application against the locally built Arc assemblies.
