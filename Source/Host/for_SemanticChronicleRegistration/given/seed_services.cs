// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Occurrences;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration.given;

// Castle cannot substitute the default interface implementation of IServices.Occurrences.
static class seed_services
{
    internal static Services WithOccurrences(IServices services, IOccurrences occurrences) => new(
        services.Compliance,
        services.EventStores,
        services.Namespaces,
        services.Recommendations,
        services.Patterns,
        services.Identities,
        services.Sequences,
        services.EventTypes,
        services.Constraints,
        services.Observers,
        services.FailedPartitions,
        services.Reactors,
        services.Reducers,
        services.Projections,
        services.Webhooks,
        services.ExternalServices,
        services.Captures,
        services.EventStoreSubscriptions,
        services.ReadModels,
        services.MaterializedReadModels,
        services.ReadModelExplorer,
        services.Jobs,
        services.Seeding,
        services.Users,
        services.Applications,
        services.Server,
        services.Connections,
        services.EventSources)
    {
        Occurrences = occurrences
    };
}
