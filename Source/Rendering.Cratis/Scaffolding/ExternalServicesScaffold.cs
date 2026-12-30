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
using Cratis.Stage.Rendering.Cratis.Realization;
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

    /// <summary>
    /// The prefix of the environment key of a stored secret.
    /// </summary>
    internal const string StoredSecretPrefix = "storedSecrets.";

    /// <summary>
    /// The configuration section the environment values of the application are read from when no secrets directory holds them.
    /// </summary>
    internal const string EnvironmentConfiguration = "Cratis:Environment";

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
    /// <param name="environmentApplication">The name of the application, to write <c language="text">.runtime/environment.json</c> for the stored secrets with; null when the realization of authentication writes that file.</param>
    /// <returns>The generated files.</returns>
    internal static IEnumerable<PlannedArtifact> Render(RealizedSinks sinks, string rootNamespace, ImmutableArray<SemanticId> sources, string? environmentApplication = null)
    {
        var services = Used(sinks);
        if (services.Length == 0) yield break;
        yield return PlannedArtifact.CreateText($"{Folder}/Registration.cs", Registration(services, rootNamespace), sources);
        if (environmentApplication is not null && SecretKeys(sinks) is { Length: > 0 } keys)
        {
            yield return PlannedArtifact.CreateText(RuntimeConfigurationFiles.EnvironmentPath, RuntimeConfigurationFiles.Environment(keys, environmentApplication), sources);
        }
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
        if (service.ManagedIdentity is { } identity)
        {
            // Authorizes with the identity of the platform Chronicle runs on: the declaration holds a scope and an optional client id, never a credential.
            var scope = CSharpCodeBuilder.StringLiteral(identity.Scope);
            yield return identity.ClientId is { Length: > 0 } client
                ? $"{indent}.WithManagedIdentity({scope}, {CSharpCodeBuilder.StringLiteral(client)})"
                : $"{indent}.WithManagedIdentity({scope})";
        }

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

            // A secret is named, never carried: the kernel resolves the stored secret when it builds the request.
            var secrets = operation.SecretHeaders.OrderBy(header => header.Key, StringComparer.Ordinal)
                .Select(header => $".WithSecretHeader({CSharpCodeBuilder.StringLiteral(header.Key)}, {CSharpCodeBuilder.StringLiteral(header.Value)})")
                .Concat(operation.BodySecrets.OrderBy(property => property.Key, StringComparer.Ordinal)
                    .Select(property => $".WithSecretValue({CSharpCodeBuilder.StringLiteral(property.Key)}, {CSharpCodeBuilder.StringLiteral(property.Value)})"));

            // What the model states is rendered as stated, even when it equals the verb default, so the declaration says what the author said.
            var statement = operation.Idempotency switch
            {
                SemanticServiceOperationIdempotency.Idempotent => ".Idempotent()",
                SemanticServiceOperationIdempotency.NotIdempotent => ".NotIdempotent()",
                _ => string.Empty
            };
            var configuration = string.Concat(headers) + string.Concat(secrets) + (operation.SendsBody ? string.Empty : ".WithoutBody()") + statement;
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

    /// <summary>
    /// Gets the names of the stored secrets the operations of a service use, each once, in ordinal order, including the names that hold a
    /// <c language="text">{key}</c> placeholder (one secret per instance).
    /// </summary>
    /// <param name="service">The service.</param>
    /// <returns>The secret names.</returns>
    internal static string[] StoredSecrets(SemanticExternalService service) =>
        [.. service.Operations.SelectMany(operation => operation.SecretHeaders.Values.Concat(operation.BodySecrets.Values)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Gets whether the name of a stored secret stands for one secret per instance, so it cannot be provisioned before the instances exist.
    /// </summary>
    /// <param name="name">The secret name.</param>
    /// <returns>Whether the name holds a placeholder.</returns>
    internal static bool IsPerInstance(string name) => name.Contains('{', StringComparison.Ordinal);

    /// <summary>
    /// Gets the environment key a stored secret is supplied with, <c language="text">storedSecrets.&lt;name&gt;</c>.
    /// </summary>
    /// <param name="name">The secret name.</param>
    /// <returns>The key.</returns>
    internal static string EnvironmentKey(string name) => $"{StoredSecretPrefix}{name}";

    /// <summary>
    /// Gets the environment keys of the stored secrets the registered services need, each once, as secrets. A secret that can be provisioned names the
    /// application and the configuration its value is read from; a per-instance secret names neither.
    /// </summary>
    /// <param name="sinks">The sinks, and the external services, of the application.</param>
    /// <returns>The environment keys.</returns>
    internal static RealizedEnvironmentKey[] SecretKeys(RealizedSinks sinks) =>
        [.. Used(sinks).SelectMany(StoredSecrets).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(name => IsPerInstance(name)
                ? new RealizedEnvironmentKey(EnvironmentKey(name), true)
                : new RealizedEnvironmentKey(EnvironmentKey(name), true) { Target = RealizedEnvironmentKey.ApplicationTarget, Configuration = $"{EnvironmentConfiguration}:{EnvironmentKey(name)}" })];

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

        builder.Line("};");
        AppendSecretsMap(builder, services);
        builder.OpenBlock("while (pending.Count > 0 && !stoppingToken.IsCancellationRequested)")
            .OpenBlock("foreach (var (name, configure) in global::System.Linq.Enumerable.ToArray(pending))")
            .OpenBlock("try")
            .Line("await ProvideSecrets(eventStore, secrets[name]);")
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
        AppendProvideSecrets(builder);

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

    static void AppendSecretsMap(CSharpCodeBuilder builder, SemanticExternalService[] services)
    {
        builder.Line("var secrets = new global::System.Collections.Generic.Dictionary<string, string[]>")
            .Line("{");
        foreach (var service in services)
        {
            var names = StoredSecrets(service).Where(name => !IsPerInstance(name)).Select(CSharpCodeBuilder.StringLiteral);
            builder.Line($"    [{CSharpCodeBuilder.StringLiteral(service.Name)}] = [{string.Join(", ", names)}],");
        }

        builder.Line("};");
    }

    // The kernel refuses a service that names a stored secret it does not hold, so the secrets a deployment supplies are stored first. A value is only ever
    // read from the deployment's environment and sent to the kernel; it is never written to a file, a log line or a message.
    static void AppendProvideSecrets(CSharpCodeBuilder builder) => builder.BlankLine()
        .Summary("Stores the secrets the deployment supplies for a service with the kernel, which keeps them write-only.")
        .Line("/// <param name=\"eventStore\">The event store.</param>")
        .Line("/// <param name=\"names\">The names of the secrets the service uses.</param>")
        .Line("/// <returns>Awaitable task.</returns>")
        .OpenBlock("async global::System.Threading.Tasks.Task ProvideSecrets(global::Cratis.Chronicle.IEventStore eventStore, string[] names)")
        .OpenBlock("foreach (var name in names)")
        .Line($"var value = ReadSecret({CSharpCodeBuilder.StringLiteral(StoredSecretPrefix)} + name);")
        .OpenBlock("if (value is null)")
        .Line("global::Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(logger, \"No value was supplied for the stored secret {Secret}; leaving it as the kernel holds it\", name);")
        .Line("continue;")
        .EndBlock()
        .Line("await eventStore.Secrets.Set(name, value);")
        .EndBlock()
        .EndBlock()
        .BlankLine()
        .Summary("Reads the value of an environment key: a file named by the key in the secrets directory, otherwise the configuration under the environment section.")
        .Line("/// <param name=\"key\">The environment key.</param>")
        .Line("/// <returns>The value, or null when the deployment supplies none.</returns>")
        .OpenBlock("string? ReadSecret(string key)")
        .OpenBlock("if (global::System.Environment.GetEnvironmentVariable(\"CRATIS_SECRETS_DIRECTORY\") is { Length: > 0 } directory)")
        .Line("var file = global::System.IO.Path.Combine(directory, key);")
        .Line("if (global::System.IO.File.Exists(file))")
        .Line("{")
        .Line("    return global::System.IO.File.ReadAllText(file).TrimEnd('\\r', '\\n');")
        .Line("}")
        .EndBlock()
        .BlankLine()
        .Line($"return configuration[{CSharpCodeBuilder.StringLiteral(EnvironmentConfiguration + ":")} + key] is {{ Length: > 0 }} value ? value : null;")
        .EndBlock();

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

        AppendReadmeAuthorization(readme, services);
        return text.Insert(index, readme.Append('\n').ToString());
    }

    static void AppendReadmeAuthorization(StringBuilder readme, SemanticExternalService[] services)
    {
        foreach (var service in services.Where(service => service.ManagedIdentity is not null))
        {
            readme.Append("\n`").Append(service.Name).Append("` is authorized with the managed identity of the platform Chronicle runs on (scope `")
                .Append(service.ManagedIdentity!.Scope).Append("`). No secret is stored for it, but the Chronicle operator must approve the scope, the identity and the host in the kernel's `ExternalServices` options, or registration is refused.\n");
        }

        var secrets = services.SelectMany(StoredSecrets).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (secrets.Length == 0) return;
        readme.Append("\n### Stored secrets\n\n")
            .Append("Operations name stored secrets instead of carrying a value. Chronicle keeps them write-only and refuses a service that names a secret it does not hold, so the registration stores each secret the deployment supplies first, with `eventStore.Secrets.Set`. ")
            .Append("Supply a value as the environment key `storedSecrets.<name>`: a file of that name in the directory `CRATIS_SECRETS_DIRECTORY` names, or the configuration `Cratis:Environment:storedSecrets.<name>`. ")
            .Append("`.runtime/environment.json` lists the keys. No value is rendered or logged; a secret without a supplied value is left as the kernel holds it.\n\n")
            .Append("| Secret | Provisioned by |\n| --- | --- |\n");
        foreach (var name in secrets)
        {
            readme.Append("| `").Append(name).Append("` | ")
                .Append(IsPerInstance(name) ? "the operator, one secret per instance, with the Chronicle secret store (Workbench, CLI or `Secrets.Set`)" : "the registration at startup, from `" + EnvironmentKey(name) + "`")
                .Append(" |\n");
        }
    }

    static PlannedArtifact Rewrite(PlannedArtifact artifact, Func<string, string> patch) =>
        PlannedArtifact.CreateText(artifact.RelativePath, patch(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources);
}
