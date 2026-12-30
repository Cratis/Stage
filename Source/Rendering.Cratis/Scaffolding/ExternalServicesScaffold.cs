// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding;

/// <summary>
/// Registers the external services of the model, with the write operations their sinks use, with the Chronicle kernel when the
/// rendered application starts, through the typed external service configuration of the Chronicle .NET client.
/// </summary>
/// <remarks>
/// The model declares what a service does, never where it is or who may call it. The base URL, and optionally a bearer token, are
/// read from <c language="text">ExternalServices:&lt;Name&gt;</c> in the application's configuration; <c language="text">appsettings.json</c> holds a
/// development placeholder for the base URL and no secret. The kernel refuses a read model whose external service is not
/// registered yet, and the client registers a refused read model again until the kernel accepts it, so the registration needs no ordering
/// against the client's own startup. A service is registered again at every start; the registration replaces the previous one.
/// </remarks>
internal static class ExternalServicesScaffold
{
    /// <summary>
    /// The folder of the generated registration.
    /// </summary>
    internal const string Folder = "GeneratedExternalServices";

    /// <summary>
    /// The configuration section the connection settings of each service are read from.
    /// </summary>
    internal const string Section = "ExternalServices";

    /// <summary>
    /// The base URL <c language="text">appsettings.json</c> holds for an HTTP service until the deployment configures its own.
    /// </summary>
    internal const string DevelopmentHttpUrl = "http://localhost:9000";

    /// <summary>
    /// The base URL <c language="text">appsettings.json</c> holds for a gRPC service until the deployment configures its own.
    /// </summary>
    internal const string DevelopmentGrpcUrl = "http://localhost:9001";

    const string ProvidesRegistration = ".GeneratedProvides.Registration.Register(builder.Services);";
    const string ReadmeMarker = "## Customize\n";

    static readonly JsonSerializerOptions _indented = new() { WriteIndented = true, NewLine = "\n" };

    /// <summary>
    /// Patches the scaffold files that wire the registration; any other artifact, and every artifact of a model without external
    /// services, passes through unchanged.
    /// </summary>
    /// <param name="artifact">The scaffold artifact.</param>
    /// <param name="sinks">The sinks, and the external services, of the application.</param>
    /// <param name="rootNamespace">The root namespace of the application.</param>
    /// <returns>The patched artifact, or the artifact itself.</returns>
    internal static PlannedArtifact Patch(PlannedArtifact artifact, RealizedSinks sinks, string rootNamespace)
    {
        var services = Used(sinks);
        if (services.Length == 0) return artifact;
        return artifact.RelativePath switch
        {
            "Program.cs" => Rewrite(artifact, text => Program(text, rootNamespace)),
            "appsettings.json" => Rewrite(artifact, text => AppSettings(text, services)),
            "README.md" => Rewrite(artifact, text => Readme(text, services)),
            _ => artifact
        };
    }

    /// <summary>
    /// Renders the registration, or nothing for a model whose sinks use no external service.
    /// </summary>
    /// <param name="sinks">The sinks, and the external services, of the application.</param>
    /// <param name="rootNamespace">The root namespace of the application.</param>
    /// <param name="sources">The semantic owners of the scaffold.</param>
    /// <returns>The generated files.</returns>
    internal static IEnumerable<PlannedArtifact> Render(RealizedSinks sinks, string rootNamespace, ImmutableArray<SemanticId> sources)
    {
        var services = Used(sinks);
        if (services.Length == 0) yield break;
        yield return PlannedArtifact.CreateText($"{Folder}/Registration.cs", Registration(services, rootNamespace), sources);
    }

    /// <summary>
    /// Gets the services an external sink that a read model chooses names, in declaration order. A service nothing stores to is not registered.
    /// </summary>
    /// <param name="sinks">The sinks of the application.</param>
    /// <returns>The services.</returns>
    internal static SemanticExternalService[] Used(RealizedSinks sinks)
    {
        var chosen = sinks.ReadModels.Values.ToHashSet(StringComparer.Ordinal);
        var named = sinks.Declarations.Where(sink => sink.External is not null && chosen.Contains(sink.Name)).Select(sink => sink.External!.Service).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. (sinks.ExternalServices.IsDefault ? [] : sinks.ExternalServices).Where(service => named.Contains(service.Name))];
    }

    /// <summary>
    /// Renders the typed client configuration of one service as the chain that follows the builder.
    /// </summary>
    /// <param name="service">The service.</param>
    /// <param name="urlExpression">The C# expression of the base URL.</param>
    /// <param name="indent">The indentation of each line.</param>
    /// <returns>The lines of the chain.</returns>
    internal static IEnumerable<string> Chain(SemanticExternalService service, string urlExpression, string indent)
    {
        var grpc = service.Protocol == SemanticServiceProtocol.Grpc;
        yield return $"{indent}.{(grpc ? "Grpc" : "Http")}({urlExpression})";
        yield return $"{indent}.AllowWrites()";
        foreach (var operation in service.Operations)
        {
            var name = CSharpCodeBuilder.StringLiteral(operation.Name);
            var role = operation.Role switch
            {
                SemanticServiceOperationRole.Remove => "Remove",
                SemanticServiceOperationRole.Read => "Read",
                _ => "Upsert"
            };
            if (grpc)
            {
                var method = CSharpCodeBuilder.StringLiteral(operation.Method);
                var key = CSharpCodeBuilder.StringLiteral(operation.KeyField ?? string.Empty);
                if (operation.Role == SemanticServiceOperationRole.Read)
                {
                    yield return $"{indent}.GrpcRead({name}, {method}, {key})";
                    continue;
                }

                // gRPC has no verb to default from: the client requires the choice, and an unstated operation is conservatively not idempotent.
                var idempotency = $"global::Cratis.Chronicle.ExternalServices.ExternalServiceIdempotency.{(operation.IsIdempotent ? "Idempotent" : "NotIdempotent")}";
                var body = operation.Role == SemanticServiceOperationRole.Upsert && !string.IsNullOrEmpty(operation.BodyField)
                    ? $", bodyField: {CSharpCodeBuilder.StringLiteral(operation.BodyField)}"
                    : string.Empty;
                yield return $"{indent}.Grpc{role}({name}, {method}, {key}, {idempotency}{body})";
                continue;
            }

            var headers = operation.Headers.OrderBy(header => header.Key, StringComparer.Ordinal)
                .Select(header => $".WithHeader({CSharpCodeBuilder.StringLiteral(header.Key)}, {CSharpCodeBuilder.StringLiteral(header.Value)})");

            // What the model states is rendered as stated, even when it equals the verb default, so the declaration says what the author said.
            var statement = operation.Idempotency switch
            {
                SemanticServiceOperationIdempotency.Idempotent => ".Idempotent()",
                SemanticServiceOperationIdempotency.NotIdempotent => ".NotIdempotent()",
                _ => string.Empty
            };
            var configuration = string.Concat(headers) + (operation.SendsBody ? string.Empty : ".WithoutBody()") + statement;
            var route = CSharpCodeBuilder.StringLiteral(operation.Route ?? string.Empty);
            var callback = configuration.Length == 0 ? string.Empty : $", operation => operation{configuration}";
            if (TypedVerb(operation.Role, operation.Method) is { } typed)
            {
                // The verb and its default are one decision: the typed builder carries the verb, so no HttpMethod is spelled out.
                yield return $"{indent}.{typed}({name}, {route}{callback})";
                continue;
            }

            var verb = $"new global::System.Net.Http.HttpMethod({CSharpCodeBuilder.StringLiteral(operation.Method)})";
            yield return $"{indent}.Http{role}({name}, {verb}, {route}{callback})";
        }
    }

    static string? TypedVerb(SemanticServiceOperationRole role, string method) => (role, method.ToUpperInvariant()) switch
    {
        (SemanticServiceOperationRole.Upsert, "PUT") => "HttpPutUpsert",
        (SemanticServiceOperationRole.Upsert, "POST") => "HttpPostUpsert",
        (SemanticServiceOperationRole.Upsert, "PATCH") => "HttpPatchUpsert",
        (SemanticServiceOperationRole.Remove, "DELETE") => "HttpDeleteRemove",
        (SemanticServiceOperationRole.Remove, "POST") => "HttpPostRemove",
        (SemanticServiceOperationRole.Read, "GET") => "HttpGetRead",
        (SemanticServiceOperationRole.Read, "POST") => "HttpPostRead",
        _ => null
    };

    static string Registration(SemanticExternalService[] services, string rootNamespace)
    {
        var builder = new CSharpCodeBuilder().Namespace($"{rootNamespace}.{Folder}")
            .Summary("Registers the external services of the Screenplay application, and the write operations their sinks use, with the Chronicle kernel.")
            .OpenBlock("public static class Registration")
            .Summary("Adds the hosted service that registers every external service once the Chronicle client is connected.")
            .Line("/// <param name=\"services\">The service collection.</param>")
            .Line("/// <returns>The same service collection.</returns>")
            .ExpressionMember(
                "public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection Register(global::Microsoft.Extensions.DependencyInjection.IServiceCollection services)",
                "global::Microsoft.Extensions.DependencyInjection.ServiceCollectionHostedServiceExtensions.AddHostedService<ExternalServicesRegistrar>(services)")
            .BlankLine()
            .Summary("Registers the external services with the kernel, again until every one is accepted, so that a kernel that starts later still gets them.")
            .Line("/// <param name=\"client\">The Chronicle client.</param>")
            .Line("/// <param name=\"options\">The Chronicle client options naming the event store.</param>")
            .Line("/// <param name=\"configuration\">The application configuration holding the base URL and token of each service.</param>")
            .Line("/// <param name=\"logger\">The logger.</param>")
            .OpenBlock("sealed class ExternalServicesRegistrar(global::Cratis.Chronicle.IChronicleClient client, global::Microsoft.Extensions.Options.IOptions<global::Cratis.Chronicle.ChronicleClientOptions> options, global::Microsoft.Extensions.Configuration.IConfiguration configuration, global::Microsoft.Extensions.Logging.ILogger<ExternalServicesRegistrar> logger) : global::Microsoft.Extensions.Hosting.BackgroundService")
            .Line("/// <inheritdoc/>")
            .OpenBlock("protected override async global::System.Threading.Tasks.Task ExecuteAsync(global::System.Threading.CancellationToken stoppingToken)")
            .Line("var eventStore = await client.GetEventStore(options.Value.EventStore);")
            .Line("await eventStore.Connection.Connect().WaitAsync(stoppingToken);")
            .Line("var pending = new global::System.Collections.Generic.Dictionary<string, global::System.Action<global::Cratis.Chronicle.ExternalServices.IExternalServiceBuilder>>");
        builder.Line("{");
        foreach (var service in services)
        {
            builder.Line($"    [{CSharpCodeBuilder.StringLiteral(service.Name)}] = Configure{Identifiers.ToPascalCase(service.Name)},");
        }

        builder.Line("};")
            .OpenBlock("while (pending.Count > 0 && !stoppingToken.IsCancellationRequested)")
            .OpenBlock("foreach (var (name, configure) in global::System.Linq.Enumerable.ToArray(pending))")
            .OpenBlock("try")
            .Line("await eventStore.ExternalServices.Register(name, configure);")
            .Line("pending.Remove(name);")
            .EndBlock()
            .OpenBlock("catch (global::System.Exception exception) when (exception is not global::System.OperationCanceledException)")
            .Line("global::Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(logger, exception, \"Could not register the external service {Service}; trying again\", name);")
            .EndBlock()
            .EndBlock()
            .OpenBlock("if (pending.Count > 0)")
            .Line("await global::System.Threading.Tasks.Task.Delay(global::System.TimeSpan.FromSeconds(5), stoppingToken);")
            .EndBlock()
            .EndBlock()
            .EndBlock();

        foreach (var service in services)
        {
            var section = $"{Section}:{service.Name}";
            var fallback = service.Protocol == SemanticServiceProtocol.Grpc ? DevelopmentGrpcUrl : DevelopmentHttpUrl;
            builder.BlankLine()
                .Summary($"Describes {service.Name}: its connection settings from <c>{section}</c> and the operations the model declares.")
                .Line("/// <param name=\"service\">The builder.</param>")
                .OpenBlock($"void Configure{Identifiers.ToPascalCase(service.Name)}(global::Cratis.Chronicle.ExternalServices.IExternalServiceBuilder service)")
                .Line($"var url = configuration[{CSharpCodeBuilder.StringLiteral(section + ":BaseUrl")}] ?? {CSharpCodeBuilder.StringLiteral(fallback)};")
                .Line("service");
            var chain = Chain(service, "url", "    ").ToArray();
            for (var index = 0; index < chain.Length; index++)
            {
                builder.Line(index == chain.Length - 1 ? $"{chain[index]};" : chain[index]);
            }

            builder.Line($"if (configuration[{CSharpCodeBuilder.StringLiteral(section + ":BearerToken")}] is {{ Length: > 0 }} token)")
                .Line("{")
                .Line("    service.WithBearerToken(token);")
                .Line("}")
                .EndBlock();
        }

        return builder.EndBlock().EndBlock().ToString();
    }

    static string Program(string text, string rootNamespace)
    {
        var marker = $"{rootNamespace}{ProvidesRegistration}";
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0 || text.IndexOf(marker, index + marker.Length, StringComparison.Ordinal) >= 0)
        {
            throw UnsupportedSemanticRendering.For(nameof(ExternalServicesScaffold), $"scaffold marker '{marker}'");
        }

        var end = index + marker.Length;
        var indent = text[(text.LastIndexOf('\n', index) + 1)..index];
        return text.Insert(end, $"\n{indent}{rootNamespace}.{Folder}.Registration.Register(builder.Services);");
    }

    static string AppSettings(string text, SemanticExternalService[] services)
    {
        var root = JsonNode.Parse(text)!.AsObject();
        var section = new JsonObject();
        foreach (var service in services)
        {
            section[service.Name] = new JsonObject { ["BaseUrl"] = service.Protocol == SemanticServiceProtocol.Grpc ? DevelopmentGrpcUrl : DevelopmentHttpUrl };
        }

        root[Section] = section;
        var trailing = text.EndsWith('\n') ? "\n" : string.Empty;
        return root.ToJsonString(_indented) + trailing;
    }

    static string Readme(string text, SemanticExternalService[] services)
    {
        var index = text.IndexOf(ReadmeMarker, StringComparison.Ordinal);
        if (index < 0 || text.IndexOf(ReadmeMarker, index + ReadmeMarker.Length, StringComparison.Ordinal) >= 0)
        {
            throw UnsupportedSemanticRendering.For(nameof(ExternalServicesScaffold), $"scaffold marker '{ReadmeMarker.Trim()}'");
        }

        var readme = new StringBuilder()
            .Append("## External services\n\n")
            .Append("The model stores read models in external services, so Chronicle does not materialize them. `").Append(Folder).Append("/Registration.cs` registers\n")
            .Append("each service and its write operations with the Chronicle kernel when the application starts. Where the service is comes from\n")
            .Append("configuration, not from the model: `appsettings.json` holds a development placeholder for `").Append(Section).Append(":<Name>:BaseUrl`.\n")
            .Append("Set `").Append(Section).Append(":<Name>:BearerToken` from your secret store when the service needs one; nothing writes a secret.\n\n")
            .Append("| Service | Protocol | Base URL setting |\n")
            .Append("| --- | --- | --- |\n");
        foreach (var service in services)
        {
            readme.Append("| ").Append(service.Name).Append(" | ").Append(service.Protocol == SemanticServiceProtocol.Grpc ? "gRPC" : "HTTP")
                .Append(" | `").Append(Section).Append(':').Append(service.Name).Append(":BaseUrl` |\n");
        }

        return text.Insert(index, readme.Append('\n').ToString());
    }

    static PlannedArtifact Rewrite(PlannedArtifact artifact, Func<string, string> patch) =>
        PlannedArtifact.CreateText(artifact.RelativePath, patch(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources);
}
