// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Registers an admitted semantic plan without making the implementation discoverable by unrelated Cratis hosts.
/// </summary>
public static class SemanticRuntimeHosting
{
    /// <summary>
    /// Registers the in-process runtime and Chronicle fact appender for one Stage session.
    /// </summary>
    /// <param name="services">The host service collection.</param>
    /// <param name="plan">The admitted plan.</param>
    public static void Add(IServiceCollection services, SemanticExecutionPlan plan) => Add(services, plan, SemanticWorld.Empty);

    /// <summary>
    /// Registers an admitted plan with a validated reconstructed world.
    /// </summary>
    /// <param name="services">The host service collection.</param>
    /// <param name="plan">The admitted plan.</param>
    /// <param name="world">The reconstructed world.</param>
    public static void Add(IServiceCollection services, SemanticExecutionPlan plan, SemanticWorld world) => Add(services, plan, () => world);

    /// <summary>
    /// Registers a world supplied after Chronicle registration and before serving requests.
    /// </summary>
    /// <param name="services">The host service collection.</param>
    /// <param name="plan">The admitted plan.</param>
    /// <param name="world">The validated world provider.</param>
    public static void Add(IServiceCollection services, SemanticExecutionPlan plan, Func<SemanticWorld> world) => Add(services, plan, world, null);

    /// <summary>Registers a runtime with source-bound, renderer-admitted body execution.</summary>
    /// <param name="services">The host services.</param>
    /// <param name="plan">The admitted plan.</param>
    /// <param name="world">The validated world provider.</param>
    /// <param name="bodies">The optional compiled bodies.</param>
    public static void Add(IServiceCollection services, SemanticExecutionPlan plan, Func<SemanticWorld> world, SemanticBodyExecution? bodies) =>
        Add(services, plan, () => SemanticRebuiltWorld.FromFacts(world()), bodies);

    /// <summary>
    /// Creates a runtime with a supplied atomic fact appender for an isolated session.
    /// </summary>
    /// <param name="plan">The admitted plan.</param>
    /// <param name="appender">The fact appender.</param>
    /// <returns>An isolated runtime.</returns>
    public static ISemanticRuntime Create(SemanticExecutionPlan plan, IAppendSemanticFacts appender) => new SemanticRuntime(plan, appender);

    /// <summary>Creates an isolated runtime with host-supplied context calendar zones.</summary>
    /// <param name="plan">The admitted plan.</param>
    /// <param name="appender">The fact appender.</param>
    /// <param name="zones">The host-supplied calendar zones.</param>
    /// <returns>An isolated runtime.</returns>
    public static ISemanticRuntime Create(SemanticExecutionPlan plan, IAppendSemanticFacts appender, SemanticCalendarZones zones) => new SemanticRuntime(plan, appender) { Zones = zones };

    /// <summary>
    /// Creates a runtime from a previously validated world.
    /// </summary>
    /// <param name="plan">The admitted plan.</param>
    /// <param name="appender">The fact appender.</param>
    /// <param name="world">The reconstructed world.</param>
    /// <returns>An isolated runtime.</returns>
    public static ISemanticRuntime Create(SemanticExecutionPlan plan, IAppendSemanticFacts appender, SemanticWorld world) => new SemanticRuntime(plan, appender, world);

    /// <summary>Creates an isolated runtime with renderer-admitted body execution.</summary>
    /// <param name="plan">The admitted plan.</param>
    /// <param name="appender">The atomic fact appender.</param>
    /// <param name="world">The validated initial world.</param>
    /// <param name="bodies">The optional compiled bodies.</param>
    /// <returns>The isolated runtime.</returns>
    public static ISemanticRuntime Create(SemanticExecutionPlan plan, IAppendSemanticFacts appender, SemanticWorld world, SemanticBodyExecution? bodies) => new SemanticRuntime(plan, appender, world, bodies);

    internal static void Add(IServiceCollection services, SemanticExecutionPlan plan, Func<SemanticRebuiltWorld> world, SemanticBodyExecution? bodies)
    {
        services.AddSingleton(plan);
        services.AddSingleton<IAppendSemanticFacts, SemanticFactAppender>();
        services.AddSingleton<ISemanticRuntime>(provider => new SemanticRuntime(plan, provider.GetRequiredService<IAppendSemanticFacts>(), world, bodies)
        {
            FactReader = provider.GetService<ISemanticFactReader>(),
            PersonalFacts = provider.GetService<ISemanticPersonalFactReader>(),
            Zones = provider.GetService<SemanticCalendarZones>() ?? SemanticCalendarZones.Empty,
            QueryTime = provider.GetService<TimeProvider>() ?? TimeProvider.System
        });
    }
}
