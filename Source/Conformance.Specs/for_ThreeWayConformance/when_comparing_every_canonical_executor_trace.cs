// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance.given;
using Cratis.Stage.Conformance.Specs.for_ThreeWayConformance.given;
using Cratis.Stage.Specifications;
using Xunit;
using Xunit.Abstractions;

namespace Cratis.Stage.Conformance.Specs.for_ThreeWayConformance;

public class when_comparing_every_canonical_executor_trace(when_comparing_every_canonical_executor_trace.context fixture, ITestOutputHelper output) : Specification, IClassFixture<when_comparing_every_canonical_executor_trace.context>
{
    [Fact] void should_compare_accepted_traces() => Assert.True(fixture.ComparedAccepted > 0);
    [Fact] void should_compare_rejected_traces() => Assert.True(fixture.ComparedRejected > 0);

    [Fact]
    void should_match_the_reference_for_every_executed_specification()
    {
        output.WriteLine($"ComparedAccepted={fixture.ComparedAccepted}, ComparedRejected={fixture.ComparedRejected}, Skipped={fixture.Skipped}; fixture elapsed: {fixture.Elapsed}.");
        Assert.True(fixture.Divergences.Count == 0, string.Join(Environment.NewLine, fixture.Divergences));
    }

    public class context : IAsyncLifetime
    {
        public IReadOnlyList<string> Divergences { get; private set; } = [];

        public int ComparedAccepted { get; private set; }

        public int ComparedRejected { get; private set; }

        public int Skipped { get; private set; }

        public TimeSpan Elapsed { get; private set; }

        public async Task InitializeAsync()
        {
            var stopwatch = Stopwatch.StartNew();
            var divergences = new List<string>();
            foreach (var vector in canonical_corpus_vectors.All)
            {
                if (canonical_corpus_vectors.Replacements.ContainsKey(vector.Name) || SemanticExecutionPlan.Compile(vector.Model, []).Plan is not { } plan)
                {
                    continue;
                }

                var report = await new SemanticSpecificationExecutor().Run(plan, new([.. plan.Specifications.Keys]), new());
                var results = report.Results.ToDictionary(result => result.SpecificationId, StringComparer.Ordinal);
                foreach (var (id, specification) in plan.Specifications)
                {
                    var reference = new SemanticSpecificationRunner().Run(plan, id);
                    var differences = executor_trace_parity.Compare(results[id.ToString()], reference, out var skipped);
                    if (skipped)
                    {
                        Skipped++;
                        continue;
                    }

                    if (reference.Execution is SemanticAccepted)
                    {
                        ComparedAccepted++;
                    }
                    else if (reference.Execution is SemanticRejected)
                    {
                        ComparedRejected++;
                    }

                    divergences.AddRange(differences.Select(difference => $"{vector.Name}/{specification.Name}: {difference}"));
                }
            }

            Divergences = divergences;
            Elapsed = stopwatch.Elapsed;
        }

        public Task DisposeAsync() => Task.CompletedTask;
    }
}
