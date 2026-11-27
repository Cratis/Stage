// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using Cratis.Arc.Chronicle.Testing.Commands;
using Cratis.Arc.Commands;
using Cratis.Arc.Screenplay;
using Cratis.Arc.Testing.Commands;
using Cratis.Chronicle;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.Testing;
using Cratis.Chronicle.Transactions;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance.given;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Types;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using ChronicleDefaults = Cratis.Chronicle.Testing.Defaults;
using ModelBoundCommandHandlerProvider = Cratis.Arc.Commands.ModelBound.CommandHandlerProvider;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;

// Deliberately bypass only the ledger exclusions, not corpus attachments, planning or admission.
internal static class anonymous_policy_fixtures
{
    static readonly string[] _names = ["AnonymousPoliciesCorpus.V31", "EsmGoldenVectors.V31"];
    static readonly Lazy<round_trip_fixture[]> _fixtures = new(Load);

    public static round_trip_fixture Get(string name) => _fixtures.Value.Single(fixture => fixture.Name == name);

    public static SemanticSlice Slice(ExecutableSemanticModel model) =>
        model.Application.Modules.Single().Features.Single().Slices.Single();

    public static RenderedFile[] Files(round_trip_fixture fixture) =>
    [
        .. fixture.Plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal))
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())))
    ];

    public static void Register(Assembly assembly, IServiceCollection services) =>
        assembly.GetTypes().Single(type => type.Name == "Registration" && type.Namespace!.EndsWith(".GeneratedPolicies", StringComparison.Ordinal))
            .GetMethod("Register")!.Invoke(null, [services]);

    public static ChronicleDefaults DefaultsFor(Assembly assembly) => new(new InMemoryClientArtifactsProvider
    {
        EventTypes = [Assert.Single(assembly.GetTypes(), type => type.Name == "InterestRegistered")]
    });

    public static IDisposable Configure<TCommand>(CommandScenario<TCommand> scenario, Assembly assembly, ChronicleDefaults defaults)
        where TCommand : class
    {
        var types = Substitute.For<ITypes>();
        types.All.Returns(assembly.GetTypes());
        scenario.Services.AddSingleton<IInstancesOf<ICommandHandlerProvider>>(new KnownInstancesOf<ICommandHandlerProvider>([new ModelBoundCommandHandlerProvider(types)]));
        var store = defaults.EventStore;
        var log = store.EventLog;
        scenario.Services.AddSingleton<IEventStore>(store);
        scenario.Services.AddSingleton<IUnitOfWorkManager>(store.UnitOfWorkManager);
        scenario.Services.AddSingleton<IEventTypes>(defaults.EventTypes);
        scenario.Services.AddSingleton<IEventSerializer>(defaults.EventSerializer);
        scenario.Services.AddSingleton<IEventLog>(log);
        scenario.Services.AddSingleton<IEventSequence>(log);
        var appended = (List<AppendedEventWithResult>)scenario.Context[ChronicleCommandScenarioExtender.AppendedEventsKey];
        return log.AppendOperations.Subscribe(appended.AddRange);
    }

    public static ExecutableSemanticModel Recompile(string applicationName, string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create(applicationName));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("roundtrip"), "roundtrip", "RoundTrip.play", source);
        var compilation = new SemanticModelCompiler().Compile(applicationName, SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        return compilation.Value!.Model;
    }

    public static ScreenplayGenerationResult GenerateControl(round_trip_fixture fixture, string control)
    {
        var properties = fixture.Plan.Artifacts.Single(artifact => artifact.RelativePath == "Directory.Build.props");
        var protection = XDocument.Parse(Encoding.UTF8.GetString(properties.Bytes.AsSpan())).Descendants("CratisReadProtection").Single().Value;
        Assert.Contains(protection, new[] { "Off", "Measure", "On" });
        var assemblyInfo = new RenderedFile("GeneratedReadProtection.AssemblyInfo.g.cs",
            $"[assembly: global::Cratis.Arc.Commands.ReadProtectionAttribute(global::Cratis.Arc.Commands.ReadProtectionMode.{protection})]");
        var compilation = RenderedOutput.CreateCompilation(Control(Files(fixture), control).Append(assemblyInfo));
        compilation = compilation.WithReferences(compilation.References.Select(reference => Path.GetFileName(reference.Display) == "Cratis.Chronicle.Core.dll"
            ? reference.WithAliases(["ChronicleKernel"]) : reference));
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var module = fixture.Model.Application.Modules.Single().Name;
        return new ScreenplayGenerator().Generate(compilation, new() { Domain = module, Module = module, AuthoringOnlyConstructs = false, SegmentsToSkip = 1 });
    }

    // Mutate emitted C# only. Every control must start with real named metadata from the exact authored model.
    public static RenderedFile[] Control(IEnumerable<RenderedFile> files, string control)
    {
        var sources = files.ToArray();
        var policy = Assert.Single(sources, file => file.RelativePath.EndsWith("/AnyonePolicy.cs", StringComparison.Ordinal));
        var name = PolicyName(sources);
        if (control == "missing") return [.. sources.Where(file => file != policy)];

        var registeredName = control switch
        {
            "protected" => "ProtectedControl",
            "collision" => name,
            "case-collision" => name.ToUpperInvariant(),
            _ => throw new ArgumentOutOfRangeException(nameof(control))
        };
        var declaration = CSharpSyntaxTree.ParseText(policy.Content).GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single().Name;
        var registrationNamespace = CSharpSyntaxTree.ParseText(sources.Single(file => file.RelativePath == "GeneratedPolicyRegistration.cs").Content)
            .GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single().Name;
        var extra = new RenderedFile("GeneratedPolicies/ControlPolicy.cs", $$"""
            namespace {{declaration}}
            {
                public sealed class ControlPolicy : global::Cratis.Arc.Authorization.IAuthorizationPolicy
                {
                    public global::System.Threading.Tasks.ValueTask<bool> IsAuthorized(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, global::System.Threading.CancellationToken cancellationToken)
                        => global::System.Threading.Tasks.ValueTask.FromResult(context.Principal.IsInRole("Staff"));
                    [global::System.Runtime.CompilerServices.ModuleInitializer]
                    public static void Initialize() => global::{{registrationNamespace}}.Registration.Add("{{registeredName}}", services =>
                        global::Cratis.Arc.Authorization.AuthorizationPolicyServiceCollectionExtensions.AddArcAuthorizationPolicy<ControlPolicy>(services, "{{registeredName}}"));
                }
            }
            """);
        return [.. sources.Select(file => control == "protected" ? WithProtectedConjunct(file) : file), extra];
    }

    static round_trip_fixture[] Load()
    {
        var fixtures = round_trip_fixtures.Fixtures(expected_conformance_table.Load(), []).Where(fixture => _names.Contains(fixture.Name, StringComparer.Ordinal)).ToArray();
        Assert.Equal(2, fixtures.Length);
        Assert.Equal(_names.Order(StringComparer.Ordinal), fixtures.Select(fixture => fixture.Name).Order(StringComparer.Ordinal));
        foreach (var fixture in fixtures)
        {
            Assert.True(fixture.Plan.Success, string.Join(Environment.NewLine, fixture.Plan.Diagnostics));
            var policy = Assert.Single(fixture.Model.Application.Policies);
            Assert.Equal("Anyone", policy.Name);
            Assert.IsType<SemanticAnonymousCondition>(policy.Condition);
            var slice = Slice(fixture.Model);
            Assert.Equal("Catalog", fixture.Model.Application.Modules.Single().Name);
            Assert.Equal("Browsing", fixture.Model.Application.Modules.Single().Features.Single().Name);
            Assert.Equal("RegisterInterest", slice.Name);
            var command = Assert.Single(slice.Commands);
            Assert.Equal("RegisterInterest", command.Name);
            Assert.Equal(policy.Name, Assert.IsType<SemanticPolicyReference>(command.Authorization).Name);
        }
        return fixtures;
    }

    static string PolicyName(IEnumerable<RenderedFile> files)
    {
        var command = files.Select(file => CSharpSyntaxTree.ParseText(file.Content).GetRoot())
            .SelectMany(root => root.DescendantNodes().OfType<TypeDeclarationSyntax>()).Single(type => type.Identifier.ValueText == "RegisterInterest");
        var attributes = command.AttributeLists.SelectMany(list => list.Attributes).ToArray();
        Assert.DoesNotContain(attributes, attribute => attribute.Name.ToString().Contains("AllowAnonymous", StringComparison.Ordinal));
        return attributes.Single(attribute => attribute.Name.ToString().EndsWith("Authorize", StringComparison.Ordinal) || attribute.Name.ToString().EndsWith("AuthorizeAttribute", StringComparison.Ordinal))
            .ArgumentList!.Arguments.Single(argument => argument.NameEquals?.Name.Identifier.ValueText == "Policy")
            .Expression.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>().Single().Token.ValueText;
    }

    static RenderedFile WithProtectedConjunct(RenderedFile file)
    {
        var root = CSharpSyntaxTree.ParseText(file.Content).GetRoot();
        var command = root.DescendantNodes().OfType<TypeDeclarationSyntax>().SingleOrDefault(type => type.Identifier.ValueText == "RegisterInterest");
        if (command is null) return file;
        var attribute = CSharpSyntaxTree.ParseText("[global::Cratis.Arc.Authorization.AuthorizeAttribute(Policy = \"ProtectedControl\")] class Control { }")
            .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single().AttributeLists.Single();
        return file with { Content = root.ReplaceNode(command, command.AddAttributeLists(attribute)).NormalizeWhitespace().ToFullString() };
    }
}
#endif
