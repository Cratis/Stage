// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticGraphQueryPerformer.given;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticGraphQueryPerformer;

/// <summary>
/// State that cannot be read is not missing state: the query is refused as unsupported, without the words of the store or anything recorded.
/// </summary>
public class when_recorded_state_cannot_be_read : owned_groups
{
    const string StoreFailure = "store-secret-detail";

    public enum Failure
    {
        TailRead,
        SuffixRead,
        Fault,
        Rebuild
    }

    [Theory]
    [InlineData(Failure.TailRead)]
    [InlineData(Failure.SuffixRead)]
    [InlineData(Failure.Fault)]
    [InlineData(Failure.Rebuild)]
    async Task should_refuse_the_owner_without_saying_why_the_read_failed(Failure failure)
    {
        var http = Request("alice");
        var performer = Performer(await Unreadable("IsOwner", failure), http);

        performer.IsAuthorized(Context(performer)).ShouldBeTrue();
        var refusal = await Catch.Exception(async () => await performer.Perform(Context(performer)));
        refusal.ShouldBeOfExactType<SemanticQueryUnsupported>();
        http.Response.Headers["Stage-Unsupported-Capability"].ToString().ShouldEqual("Authorization");
        var disclosed = Disclosed(refusal!, http);
        disclosed.ShouldNotContain(StoreFailure);
        disclosed.ShouldNotContain("alice");
        disclosed.ShouldNotContain("engineering");
    }

    // What the caller's claims settle is still decided, but no answer is given from a world that was not read.
    [Theory]
    [InlineData("IsReader and IsOwner", "other", false, typeof(SemanticQueryRejected), "")]
    [InlineData("IsReader and IsOwner", "reader", true, typeof(SemanticQueryUnsupported), "Authorization")]
    [InlineData("IsReader or IsOwner", "reader", true, typeof(SemanticQueryUnsupported), "World")]
    async Task should_give_no_rows_whatever_another_policy_decides(string authorization, string access, bool authorized, Type refused, string capability)
    {
        var http = Request("alice", new Claim("access", access));
        var performer = Performer(await Unreadable(authorization, Failure.TailRead), http);

        performer.IsAuthorized(Context(performer)).ShouldEqual(authorized);
        var refusal = await Catch.Exception(async () => await performer.Perform(Context(performer)));
        refusal!.GetType().ShouldEqual(refused);
        http.Response.Headers["Stage-Unsupported-Capability"].ToString().ShouldEqual(capability);
        Disclosed(refusal, http).ShouldNotContain(StoreFailure);
    }

    static string Disclosed(Exception refusal, HttpContext http) =>
        string.Join('\n', [refusal.ToString(), .. http.Response.Headers.Select(header => $"{header.Key}: {header.Value}"), .. http.Items.Values.Select(value => value?.ToString())]);

    async Task<SemanticRuntime> Unreadable(string authorization, Failure failure)
    {
        var current = Runtime(authorization);
        await Record("engineering", "alice");
        if (failure == Failure.Rebuild) return new(_plan, _log, new Func<SemanticRebuiltWorld>(() => throw new IOException(StoreFailure)));
        if (failure == Failure.Fault)
        {
            _log.BeforeAppend = () => throw new IOException(StoreFailure);
            await current.Execute(
                _plan.Commands.Values.Single(),
                new Dictionary<string, JsonElement>
                {
                    ["groupId"] = JsonSerializer.SerializeToElement("sales"),
                    ["name"] = JsonSerializer.SerializeToElement("sales"),
                    ["owner"] = JsonSerializer.SerializeToElement("bob")
                },
                new ClaimsPrincipal(),
                new(DateTimeOffset.UtcNow, "subject", "name", "user"),
                false);
            current.FaultReason.ShouldNotBeNull();
            return current;
        }

        var appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        ((ISemanticFactTail)appender).Tail().Returns(_ => failure == Failure.TailRead ? Task.FromException<ulong>(new IOException(StoreFailure)) : Task.FromResult(0UL));
        return new(_plan, appender, SemanticWorld.Empty) { FactReader = new an_unreadable_log() };
    }

    sealed class an_unreadable_log : ISemanticFactReader
    {
        public Task<SemanticLogSuffix> Read(ulong from, ulong through) => Task.FromException<SemanticLogSuffix>(new SemanticFactReadFailed(new IOException(StoreFailure)));
    }
}
