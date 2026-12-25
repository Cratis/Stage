// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Net;
using System.Text;
using System.Text.Json;
using Cratis.Arc.Commands;
using Cratis.Arc.Commands.ModelBound;
using Cratis.Chronicle.EventSequences;
using Cratis.Screenplay.Api;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests.given;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests;

// The whole v88 application is rendered, and Arc binds the request body to the generated command.
public class when_posting_to_the_generated_endpoint
{
    [Theory]
    [InlineData("String", "\"call back\"")]
    [InlineData("String", "\"\"")]
    [InlineData("NoteText", "\"\"")]
    [InlineData("Int", "0")]
    [InlineData("Bool", "false")]
    [InlineData("String[]", "[]")]
    public async Task should_record_a_value_and_treat_omitted_and_null_as_absent(string type, string note)
    {
        var source = "policy SignedIn\n  require authenticated\n" + a_rendered_presence_command.Source(type)
            .Replace("command AddNote\n", "command AddNote\n        authorize SignedIn\n", StringComparison.Ordinal);
        var (model, plan) = a_rendered_presence_command.Plan(source);
        var assembly = RenderedOutput.Load(member_collision_model.Files(plan));
        var command = assembly.GetTypes().Single(candidate => candidate.Name == "AddNote");
        var handler = new ModelBoundCommandHandler(command, command.GetMethod("Handle")!);
        var catalog = Substitute.For<ICommandHandlerProviders>();
        catalog.Handlers.Returns([handler]);
        catalog.TryGetHandlerFor(Arg.Any<object>(), out Arg.Any<ICommandHandler?>()).Returns(call =>
        {
            call[1] = handler;
            return true;
        });

        // Chronicle appends returned events through command response value handling, so this is what would be recorded.
        object[] recorded = [];
        var appends = Substitute.For<ICommandResponseValueHandlers>();
        appends.CanHandle(Arg.Any<CommandContext>(), Arg.Any<object>()).Returns(true);
        appends.Handle(Arg.Any<CommandContext>(), Arg.Any<object>()).Returns(call =>
        {
            recorded = [.. ((IEnumerable<EventForEventSourceId>)call.Arg<object>()).Select(entry => entry.Event)];
            return CommandResult.Success(call.Arg<CommandContext>().CorrelationId);
        });
        var builder = when_calling_an_unimplemented_query.CreateHost(plan, assembly);
        builder.Services.AddSingleton(catalog);
        builder.Services.AddSingleton(appends);
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseCratisArc();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.Add("X-Test-Caller", "clerk");
        var route = ApiDescription.For(model, ApiConventions.Cratis).Operations.Single(operation => operation.Name == "AddNote" && operation.Method == "POST").Route;

        (await Post($$"""{"id":"invoice-1","enabled":true,"note":{{note}}}""")).ShouldEqual(["NoteRequested", "NoteRecorded"]);
        var value = recorded[1].GetType().GetProperty("Note")!;
        JsonSerializer.Serialize(value.GetValue(recorded[1]), value.PropertyType, datetime_concept_model.Options).ShouldEqual(note);
        (await Post("""{"id":"invoice-1","enabled":true,"note":null}""")).ShouldEqual(["NoteRequested", "NoteOmitted"]);
        (await Post("""{"id":"invoice-1","enabled":true}""")).ShouldEqual(["NoteRequested", "NoteOmitted"]);

        async Task<string[]> Post(string payload)
        {
            recorded = [];
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(route, content);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200 but got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return [.. recorded.Select(@event => @event.GetType().Name)];
        }
    }
}
#endif
