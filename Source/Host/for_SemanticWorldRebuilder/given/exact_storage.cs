// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.given;

internal static class exact_storage
{
    internal static SemanticStorageEvidence Of(SemanticExecutionPlan plan) => new(plan.Events.Values.Select(SemanticStoredEventNames.Of).ToHashSet())
    {
        StoredSchemas = plan.Events.Values.ToDictionary(
            SemanticStoredEventNames.Of,
            contract => new SemanticStoredSchema(SemanticStoredSchemaState.Stored, Schema(contract, plan.Model.Application)))
    };

    static JsonObject Schema(SemanticEventContract contract, SemanticApplication application) =>
        SemanticDateTimeSchemas.ForStorage(SemanticSchemas.WithDecimalFormats(JsonNode.Parse(SemanticSchemas.Schema(contract.Properties, application))!.AsObject(), null), null);
}
