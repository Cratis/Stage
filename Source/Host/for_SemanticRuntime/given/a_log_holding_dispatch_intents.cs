// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.for_SemanticRuntime.given;

public class a_log_holding_dispatch_intents : a_semantic_runtime
{
    protected const string ProjectId = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
    protected const string NextProjectId = "4fa85f64-5717-4562-b3fc-2c963f66afa6";
    private protected a_record_log _log = null!;
    protected SemanticAccepted _first = null!;

    async Task Establish()
    {
        _first = (SemanticAccepted)await Register(_runtime, ProjectId, validateOnly: true);
        _log = new();
    }

    protected Task<SemanticExecutionResult> Register(ISemanticRuntime runtime, string projectId, bool validateOnly = false) => runtime.Execute(
        _command,
        new Dictionary<string, JsonElement>
        {
            ["projectId"] = JsonSerializer.SerializeToElement(projectId),
            ["name"] = JsonSerializer.SerializeToElement("Project " + projectId)
        },
        new ClaimsPrincipal(),
        new(DateTimeOffset.UnixEpoch, "owner", "Owner", "owner"),
        validateOnly);

    private protected sealed class a_record_log : IAppendSemanticFacts, IAppendSemanticFactsAtTail, ISemanticFactTail, ISemanticFactReader
    {
        /// <summary>Gets the records of the log; a null entry is a dispatch intent, which is not a fact.</summary>
        internal List<SemanticFact?> Records { get; } = [];

        internal List<ulong> ExpectedTails { get; } = [];

        public Task<ulong> Tail() => Task.FromResult(Records.Count == 0 ? ulong.MaxValue : (ulong)Records.Count - 1);

        public Task<SemanticLogSuffix> Read(ulong from, ulong through)
        {
            var records = Records.Skip((int)from).Take((int)(through - from + 1)).ToArray();
            return Task.FromResult(new SemanticLogSuffix([.. records.OfType<SemanticFact>()], (ulong)records.Length));
        }

        public Task Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence) => Append(facts, occurrence, Records.Count == 0 ? ulong.MaxValue : (ulong)Records.Count - 1);

        public Task Append(IReadOnlyList<SemanticFact> facts, SemanticCommandOccurrence occurrence, ulong expectedTail)
        {
            ExpectedTails.Add(expectedTail);
            if (expectedTail != (Records.Count == 0 ? ulong.MaxValue : (ulong)Records.Count - 1))
            {
                throw new SemanticFactTailChanged(Records.Count == 0 ? ulong.MaxValue : (ulong)Records.Count - 1);
            }

            Records.AddRange(facts);
            return Task.CompletedTask;
        }
    }
}
