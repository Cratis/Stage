// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.Naming.Imports;

/// <summary>
/// Records the Orleans test harness namespace from the optional lifecycle specification package. The baseline
/// scaffold does not restore this package, so its separate inventory only contributes names to specifications.
/// </summary>
internal static class LifecycleSpecificationCatalog
{
    internal const string Package = "OrleansTestKit10";
    internal const string Version = "10.0.0";

    const string Namespace = "Orleans.TestKit";
    const GeneratedProjects Projects = GeneratedProjects.Specifications;

    internal static FrameworkNameCatalogContent AddTo(FrameworkNameCatalogContent content) => content with
    {
        Packages = content.Packages.Add(new(Projects, Package, Version)),
        Scopes = content.Scopes.Add(Namespace),
        Namespaces = content.Namespaces.Add(new(Projects, Namespace)),
        Types =
        [
            .. content.Types,
            Type("GrainProbeExtensions", "static"),
            Type("ReminderExtensions", "static"),
            Type("StorageExtensions", "static"),
            Type("StreamExtensions", "static"),
            Type("TestGrainActivationContext", "class"),
            Type("TestGrainCreator", "class"),
            Type("TestGrainFactory", "class"),
            Type("TestGrainRuntime", "class"),
            Type("TestKitBase", "class"),
            Type("TestKitOptions", "class"),
            Type("TestKitSilo", "class"),
            Type("TestKitSiloGrainContextExtensions", "static"),
            Type("TestKitSiloGrainCreationExtensions", "static"),
            Type("TestServicesExtensions", "static"),
            Type("TimerExtensions", "static"),
            Type("TypeHelper", "static")
        ],
        Extensions = content.Extensions.Add(new(
            Projects,
            Namespace,
            [
                "AddGrainState", "AddKeyedService", "AddKeyedServiceProbe", "AddPersistentState", "AddPersistentStateStorage",
                "AddProbe", "AddService", "AddServiceProbe", "AddStreamProbe", "CreateGrainAsync", "FireAllReminders",
                "FireAllTimersAsync", "FireReminder", "FireTimerAsync", "GetOrAddGrainContext", "IsSubclassOfRawGeneric", "State", "StorageStats"
            ]))
    };

    static CatalogedType Type(string name, string kind) => new(Projects, Namespace, name, kind);
}
