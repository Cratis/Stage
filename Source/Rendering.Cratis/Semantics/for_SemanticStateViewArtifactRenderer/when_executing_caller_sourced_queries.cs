// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Cratis.Arc.Authorization;
using Cratis.Arc.Chronicle.Testing.Queries;
using Cratis.Arc.Http;
using Cratis.Arc.Queries;
using Cratis.Arc.Queries.ModelBound;
using Cratis.Arc.Testing.Queries;
using Cratis.Chronicle.ReadModels;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_executing_caller_sourced_queries
{
    internal const string Source = """
        policy MatchesReader
          require claim "profile" matches reader

        module Directory
          feature People
            slice StateView Profiles
              readmodel ProfileRow
                reader String key
              query MyProfile => ProfileRow optional
                by reader String from $identity.id
                authorize MatchesReader
              query MyNamedProfile => ProfileRow optional
                by reader String from $identity.userName
              specification MyOwnProfile
                given caller
                  authenticated
                  userName "alice"
                given readmodel ProfileRow
                  reader = "alice"
                then query MyNamedProfile
                  result
                    reader = "alice"
              specification MissingUserName
                given caller
                  authenticated
                  id "subject"
                then query MyNamedProfile
                then denied
        """;

    static readonly Lazy<Assembly> _application = new(() =>
    {
        var plan = invoice_model.Plan(invoice_model.Compile(Source));
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
        var files = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))).ToArray();
        return RenderedOutput.Load(files);
    });

    [Theory]
    [InlineData("MyProfile")]
    [InlineData("MyNamedProfile")]
    public void should_expose_no_client_parameters(string method)
    {
        var model = _application.Value.GetTypes().Single(type => type.Name == "ProfileRow");
        var services = Substitute.For<IServiceProviderIsService>();
        services.IsService(typeof(IReadModels)).Returns(true);
        services.IsService(typeof(IQueryContextManager)).Returns(true);
        services.IsService(typeof(ICurrentPrincipalAccessor)).Returns(true);
        var performer = new ModelBoundQueryPerformer(model, model.FullName!, model.GetMethod(method)!, services, Substitute.For<IAuthorizationEvaluator>());

        Assert.Empty(performer.Parameters);
    }

    [Theory]
    [InlineData("MyProfile", true, "alice", null, null, "alice", true)]
    [InlineData("MyProfile", true, "alice", null, null, "bob", false)]
    [InlineData("MyProfile", true, null, null, null, "bob", false)]
    [InlineData("MyNamedProfile", true, null, "alice", "bob", null, true)]
    [InlineData("MyNamedProfile", true, null, null, "alice", null, true)]
    [InlineData("MyNamedProfile", true, null, null, null, null, false)]
    [InlineData("MyNamedProfile", false, null, "alice", "alice", null, false)]
    public async Task should_use_only_the_authorized_caller_key(string method, bool authenticated, string? id, string? name, string? preferred, string? policyClaim, bool allowed)
    {
        var assembly = _application.Value;
        var model = assembly.GetTypes().Single(type => type.Name == "ProfileRow");
        var claims = new[] { (ClaimTypes.NameIdentifier, id), (ClaimTypes.Name, name), ("preferred_username", preferred), ("profile", policyClaim) }
            .Where(claim => claim.Item2 is not null).Select(claim => new Claim(claim.Item1, claim.Item2!));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "spec" : null));
        var run = typeof(when_executing_caller_sourced_queries).GetMethod(nameof(Perform), BindingFlags.NonPublic | BindingFlags.Static)!;
        var result = await (Task<QueryResult>)run.MakeGenericMethod(model).Invoke(null, [assembly, method, principal])!;

        Assert.False(result.HasExceptions, string.Join("; ", result.ExceptionMessages));
        Assert.Equal(allowed, result.IsAuthorized);
        if (allowed)
        {
            Assert.NotNull(result.Data);
            Assert.Equal("alice", model.GetProperty("Reader")!.GetValue(result.Data));
        }
        else
        {
            Assert.Null(result.Data);
        }
    }

    static async Task<QueryResult> Perform<T>(Assembly assembly, string method, ClaimsPrincipal principal)
    {
        await using var scenario = new QueryScenario<T>();
        var accessor = new CurrentPrincipalAccessor(new HttpRequestContextAccessor());
        scenario.Services.AddSingleton<ICurrentPrincipalAccessor>(accessor);
        assembly.GetTypes().Single(type => type.Name == "Registration" && type.Namespace!.EndsWith(".GeneratedPolicies", StringComparison.Ordinal))
            .GetMethod("Register")!.Invoke(null, [scenario.Services]);
        foreach (var reader in new[] { "alice", "bob" })
        {
            scenario.Given.ForEventSource(reader).ReadModel((T)Activator.CreateInstance(typeof(T), reader)!);
        }
        using var scope = accessor.BeginScope(principal);
        return await scenario.Perform(method, new QueryArguments { ["reader"] = "bob" });
    }
}
#endif
