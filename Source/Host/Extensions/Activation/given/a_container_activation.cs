// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Host.Extensions.Packages;
using Cratis.Stage.Host.Extensions.Packages.given;

namespace Cratis.Stage.Host.Extensions.Activation.given;

public abstract class a_container_activation : a_process_tier
{
    const string ContainerId = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    protected async Task<ExtensionActivator> Prepare(string inspectResult)
    {
        var docker = Script("docker", $$"""
            cd "{{_scripts}}" || exit 1
            case "$1" in
              create)
                while [ "$#" -gt 1 ] && [ "$1" != --publish ]; do shift; done
                printf '%s' "$2" > published
                : > owned
                echo {{ContainerId}} ;;
              start)
                test "$4" = {{ContainerId}} || exit 1
                : > attached
                exec sleep 300 ;;
              inspect)
                test "$7" = {{ContainerId}} || exit 1
                if [ -e attached ]; then {{inspectResult}}; fi ;;
              stop)
                test "$4" = {{ContainerId}} || exit 1
                : > stopped ;;
              ps)
                test "$6" = id={{ContainerId}} || exit 1
                if [ -e owned ]; then echo {{ContainerId}}; fi ;;
              rm)
                test "$4" = {{ContainerId}} || exit 1
                rm owned ;;
            esac
            """);
        _options.Execution.Containers["Mail"] = new() { Command = docker, Image = "mail:1" };
        await LoadBackend();
        var packages = new ExtensionPackages(_result, new Dictionary<string, string> { ["Mail"] = PackageFixtures.Reference });
        return new(new(packages, null, Options), [new ContainerBackendRuntime(Options, Logger<ContainerBackendRuntime>())], Options, TimeProvider.System, Logger<ExtensionActivator>());
    }
}
