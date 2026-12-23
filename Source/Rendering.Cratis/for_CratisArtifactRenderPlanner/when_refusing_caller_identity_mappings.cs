// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_refusing_caller_identity_mappings
{
    const string Source = """
        module Directory
          feature Registration
            slice StateChange RecordCaller
              command Record
                id String identifier
                produces Recorded
                  for id
                  actor = $identity.id
              event Recorded
                actor String
        """;

    [Fact]
    public void should_refuse_a_command_with_a_handler()
    {
        var source = Source.Replace(
            "        produces Recorded\n          for id\n",
            "        handler\n          implementation\n            hint \"Records\"\n        produces event Recorded\n          for id\n",
            StringComparison.Ordinal).Replace("          actor = $identity.id\n      event Recorded\n        actor String", "          actor String = $identity.id", StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));

        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-013" &&
            diagnostic.Message.Contains("$identity.id ($context.causedBy.subject)", StringComparison.Ordinal));
    }

    [Fact]
    public void should_refuse_a_command_invoked_by_a_reaction()
    {
        const string Reaction = """

                slice Automation Recording
                  command Start
                    id String identifier
                    produces Started
                      for id
                      id = id
                  event Started
                    id String
                  reaction Recorder
                    runs as system
                    when Started
                      invokes Record
                        id = id
            """;
        var plan = invoice_model.Plan(invoice_model.Compile(Source + Reaction));

        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-016" &&
            diagnostic.Message.Contains("cannot invoke command 'Record' because it reads the caller's identity", StringComparison.Ordinal));
    }

    // Screenplay binds a destination from command properties only.
    [Fact]
    public void should_not_bind_a_destination_from_the_caller() =>
        Assert.ThrowsAny<Exception>(() => invoice_model.Compile(Source.Replace("for id", "for $identity.id", StringComparison.Ordinal)));
}
