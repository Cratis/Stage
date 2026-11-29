// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;
using System.Security.Claims;
using System.Text;
using Cratis.Arc.Authorization;
using Cratis.Arc.Chronicle.Testing.Queries;
using Cratis.Arc.Http;
using Cratis.Arc.Queries;
using Cratis.Arc.Testing.Queries;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_anonymous_policies_controls
{
    const string Source = """
        concept InvoiceId : String
        policy Anyone
          require anonymous
        module Billing
          feature Invoicing
            slice StateChange Issue
              command IssueInvoice
                authorize Anyone
                invoiceId InvoiceId identifier
                description String
                produces InvoiceIssued
                  for invoiceId
                  invoiceId = invoiceId
                  description = description
              event InvoiceIssued
                invoiceId InvoiceId
                description String
            slice StateView Lookup
              readmodel InvoiceSummary
                invoiceId InvoiceId key
                description String
              query InvoiceById => InvoiceSummary?
                by invoiceId InvoiceId
                authorize Anyone
              projection InvoiceSummaryProjection => InvoiceSummary
                from InvoiceIssued key invoiceId
                  invoiceId = invoiceId
                  description = description
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_share_the_stateless_named_policy_between_command_and_query(bool declaresReads)
    {
        var source = declaresReads
            ? Source.Replace("  require anonymous", "  reads InvoiceSummary as summary by invoiceId\n  require anonymous", StringComparison.Ordinal)
            : Source;
        var files = Files(invoice_model.Plan(invoice_model.Compile(source)));
        var policy = files.Single(file => file.RelativePath.EndsWith("/AnyonePolicy.cs", StringComparison.Ordinal));
        policy.Content.ShouldContain("ValueTask.FromResult(true)");
        policy.Content.ShouldContain("evaluatesAnonymous: true");
        var assembly = RenderedOutput.Load(files);
        var registration = Registrations(assembly).Single();
        registration.EvaluatesAnonymous.ShouldBeTrue();
        using var services = new ServiceCollection().BuildServiceProvider();
        Assert.IsType<IAuthorizationPolicy>(ActivatorUtilities.CreateInstance(services, registration.PolicyType), exactMatch: false);
        CommandPolicyName(assembly, "IssueInvoice").ShouldEqual(registration.Name);
        var query = assembly.GetTypes().Single(type => type.Name == "InvoiceSummary").GetMethod("InvoiceById")!;
        query.GetCustomAttributes<AllowAnonymousAttribute>().ShouldBeEmpty();
        query.GetCustomAttributes<AuthorizeAttribute>().Single().Policy.ShouldEqual(registration.Name);
    }

    [Fact]
    void should_keep_absent_authorization_anonymous_without_inventing_a_named_gate()
    {
        var model = invoice_model.Compile(Source.Replace("authorize Anyone", string.Empty, StringComparison.Ordinal));
        var assembly = RenderedOutput.Load(Files(invoice_model.Plan(model)));
        var command = assembly.GetTypes().Single(type => type.Name == "IssueInvoice");
        var query = assembly.GetTypes().Single(type => type.Name == "InvoiceSummary").GetMethod("InvoiceById")!;
        command.GetCustomAttributes<AllowAnonymousAttribute>().Count().ShouldEqual(1);
        command.GetCustomAttributes<AuthorizeAttribute>().ShouldBeEmpty();
        query.GetCustomAttributes<AllowAnonymousAttribute>().Count().ShouldEqual(1);
        query.GetCustomAttributes<AuthorizeAttribute>().ShouldBeEmpty();
        Registrations(assembly).ShouldBeEmpty();
    }

    [Fact]
    void should_refuse_colliding_generated_anonymous_policy_class_names()
    {
        var model = invoice_model.Compile(Source);
        var module = model.Application.Modules.Single();
        var feature = module.Features.Single();
        typeof(SemanticModule).GetProperty(nameof(SemanticModule.Name))!.SetValue(module, "GeneratedPolicies");
        typeof(SemanticFeature).GetProperty(nameof(SemanticFeature.Name))!.SetValue(feature, "AnyonePolicy");
        var plan = invoice_model.Plan(model);
        plan.Success.ShouldBeFalse();
        plan.CanPublishArtifacts.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task should_run_an_explicitly_anonymous_query_through_the_real_arc_pipeline(bool authenticated)
    {
        var assembly = RenderedOutput.Load(Files(invoice_model.Plan(invoice_model.Compile(Source))), clientOnly: true);
        var readModel = assembly.GetTypes().Single(type => type.Name == "InvoiceSummary");
        return (Task)typeof(when_rendering_anonymous_policies_controls).GetMethod(nameof(ExecuteQuery), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(readModel).Invoke(null, [assembly, authenticated])!;
    }

    internal static ExecutableSemanticModel Model(string fixture) => fixture switch
    {
        "AnonymousPoliciesCorpus.V31" => SemanticModelSerializer.Deserialize(AnonymousPoliciesCorpus.V31.EsmBytes.AsSpan()),
        "EsmGoldenVectors.V31" => SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(31).Bytes.AsSpan()),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture))
    };

    internal static RenderedFile[] Files(ArtifactRenderPlan plan) =>
    [
        .. plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal))
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())))
    ];

    internal static AuthorizationPolicyRegistration[] Registrations(Assembly assembly)
    {
        var services = new ServiceCollection();
        Register(assembly, services);
        return [.. services.Select(service => service.ImplementationInstance).OfType<AuthorizationPolicyRegistration>()];
    }

    internal static string CommandPolicyName(Assembly assembly, string command)
    {
        var type = assembly.GetTypes().Single(type => type.Name == command);
        type.GetCustomAttributes<AllowAnonymousAttribute>().ShouldBeEmpty();
        return type.GetCustomAttributes<AuthorizeAttribute>().Single().Policy!;
    }

    static void Register(Assembly assembly, IServiceCollection services) => assembly.GetTypes()
        .Single(type => type.Name == "Registration" && type.Namespace!.EndsWith(".GeneratedPolicies", StringComparison.Ordinal))
        .GetMethod("Register")!.Invoke(null, [services]);

    static async Task ExecuteQuery<TReadModel>(Assembly assembly, bool authenticated)
    {
        var accessor = new CurrentPrincipalAccessor(new HttpRequestContextAccessor());
        using var scope = accessor.BeginScope(new ClaimsPrincipal(authenticated ? new ClaimsIdentity([], "fixture") : new ClaimsIdentity()));
        await using var scenario = new QueryScenario<TReadModel>();
        Register(assembly, scenario.Services);
        scenario.Services.AddSingleton<ICurrentPrincipalAccessor>(accessor);
        var id = Activator.CreateInstance(assembly.GetTypes().Single(type => type.Name == "InvoiceId"), "invoice-one")!;
        var constructor = typeof(TReadModel).GetConstructors().Single();
        var row = (TReadModel)constructor.Invoke([.. constructor.GetParameters().Select(parameter => parameter.Name?.ToUpperInvariant() switch
        {
            "INVOICEID" => id,
            "DESCRIPTION" => "North",
            _ => throw new InvalidOperationException($"Unexpected read model member {parameter.Name} on {typeof(TReadModel).Name}.")
        })]);
        scenario.Given.ForEventSource((global::Cratis.Chronicle.Events.EventSourceId)"invoice-one").ReadModel(row);
        var result = await scenario.Perform("InvoiceById", new QueryArguments { ["invoiceId"] = id });
        Assert.False(result.HasExceptions, string.Join("; ", result.ExceptionMessages));
        result.IsAuthorized.ShouldBeTrue();
        Assert.IsType<TReadModel>(result.Data);
        result.Data!.GetType().GetProperty("Description")!.GetValue(result.Data).ShouldEqual("North");
    }
}
