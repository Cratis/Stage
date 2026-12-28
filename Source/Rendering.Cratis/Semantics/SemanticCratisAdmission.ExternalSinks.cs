// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Scaffolding;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static partial class SemanticCratisAdmission
{
    /// <summary>
    /// A query over a read model stored in an external service that is not a snapshot lookup of one instance by its key. The service is the
    /// storage and nothing is materialized in Chronicle, so Chronicle can read one instance back through the service's read operation but
    /// cannot list, filter or observe the instances.
    /// </summary>
    internal const string QueryOverExternalSink = "STAGE-ESM-098";

    /// <summary>
    /// An operation of a gRPC external service that names no request field for the key of the instance, which Chronicle requires.
    /// </summary>
    internal const string ExternalServiceOperationWithoutKey = "STAGE-ESM-099";

    static void ValidateExternalSinks(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (context.Sinks.Declarations.IsDefaultOrEmpty) return;
        foreach (var query in slices.SelectMany(located => located.Slice.Queries).Where(query => context.Sinks.ExternalFor(query.ReadModel) is not null && !IsSnapshotLookup(query)))
        {
            var external = context.Sinks.ExternalFor(query.ReadModel)!;
            diagnostics.Add(Error(
                QueryOverExternalSink,
                $"Query '{query.Name}' reads read model '{context.ReadModels[query.ReadModel].Name}', which is stored in external service '{external.Service}'; only a snapshot lookup of one instance by its key can be answered through the service's read operation, not a list, a filter or a live query.",
                query.Id));
        }

        foreach (var service in ExternalServicesScaffold.Used(context.Sinks).Where(service => service.Protocol == SemanticServiceProtocol.Grpc))
        {
            foreach (var operation in service.Operations.Where(operation => string.IsNullOrWhiteSpace(operation.KeyField)))
            {
                diagnostics.Add(Error(
                    ExternalServiceOperationWithoutKey,
                    $"Operation '{operation.Name}' of gRPC external service '{service.Name}' names no key field; Chronicle needs the request field the key of the instance goes in, on every gRPC operation.",
                    context.Application.Id));
            }
        }
    }

    static bool IsSnapshotLookup(SemanticKeyedQuery query) =>
        query is { Cardinality: SemanticQueryCardinality.ZeroOrOne, Delivery: SemanticQueryDelivery.Snapshot, Argument: not null, Where: null, Tones: null } && query.Filters.IsDefaultOrEmpty;
}
