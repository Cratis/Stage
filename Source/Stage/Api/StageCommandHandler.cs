// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;
using System.Text.Json;
using Cratis.Arc.Commands;
using Cratis.Arc.Tenancy;
using Cratis.Arc.Validation;
using Cratis.Stage.Contracts.Commands;
using Cratis.Stage.Runtime;
using Cratis.Stage.Sensitivity;
using Cratis.Stage.Validation;

namespace Cratis.Stage.Api;

/// <summary>
/// An <see cref="ICommandHandler"/> for a modeled command. Evaluates the command's <c language="csharp">produces</c> declarations
/// against the incoming payload and appends the resulting events, then echoes the payload back as the response, without the properties typed as a secret concept.
/// </summary>
/// <param name="commandType">The emitted runtime command type.</param>
/// <param name="location">The route location segments for the command.</param>
/// <param name="definition">The modeled command being handled.</param>
/// <param name="appender">The system appending the produced events.</param>
/// <param name="identity">The system resolving the identity behind the command.</param>
/// <param name="tenants">The accessor for the command's current tenant.</param>
public sealed class StageCommandHandler(
    Type commandType,
    IReadOnlyList<string> location,
    CommandDefinition definition,
    IAppendProducedEvents appender,
    IProvideStageIdentity identity,
    ITenantIdAccessor tenants) : ICommandHandler
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StageCommandHandler"/> class that runs under the default tenant.
    /// </summary>
    /// <param name="commandType">The runtime type bound to the modeled command.</param>
    /// <param name="location">The location the command is exposed at.</param>
    /// <param name="definition">The modeled command being handled.</param>
    /// <param name="appender">The system appending the produced events.</param>
    /// <param name="identity">The system resolving the identity behind the command.</param>
    public StageCommandHandler(
        Type commandType,
        IReadOnlyList<string> location,
        CommandDefinition definition,
        IAppendProducedEvents appender,
        IProvideStageIdentity identity)
        : this(commandType, location, definition, appender, identity, DefaultTenantIdAccessor.Instance)
    {
    }

    /// <inheritdoc/>
    public IEnumerable<string> Location => location;

    /// <inheritdoc/>
    public Type CommandType => commandType;

    /// <inheritdoc/>
    public IEnumerable<Type> Dependencies => [];

    /// <inheritdoc/>
    public IEnumerable<ParameterInfo> Parameters => [];

    /// <inheritdoc/>
    public bool AllowsAnonymousAccess => true;

    /// <inheritdoc/>
    public async ValueTask<object?> Handle(CommandContext commandContext)
    {
        if (commandContext.Command is not DynamicCommand command)
        {
            return null;
        }

        await AppendProducedEvents(command.Data, commandContext.CancellationToken);

        return SensitiveValues.Payload(command.Data, definition.Schema);
    }

    static IEnumerable<string> RequiredProperties(string schema)
    {
        if (string.IsNullOrWhiteSpace(schema))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(schema);
            return document.RootElement.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array
                ? [.. required.EnumerateArray().Select(item => item.GetString()).OfType<string>()]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    async Task AppendProducedEvents(IDictionary<string, JsonElement> payload, CancellationToken cancellationToken)
    {
        if (definition.Produces.Count == 0)
        {
            return;
        }

        var values = payload.AsReadOnly();
        RequireValidInput(values);

        var caller = await ResolveCaller(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var tenant = tenants.Current;
        var events = ProducedEventPayloads.Build(
            definition.Produces,
            values,
            DateTimeOffset.UtcNow,
            caller.Values,
            tenant.IsDefault ? PortableTenantValues.Default : PortableTenantValues.Translate(tenant.Value, TenantId.Default.Value, TenantId.NotSet.Value));

        await Append(EventSourceId(values), events, caller.Values, cancellationToken);
    }

    // Appenders without cancellation support still append; the token was last checked before the payloads were built.
    Task Append(string eventSourceId, IReadOnlyList<ProducedEventPayload> events, IReadOnlyDictionary<string, string> caller, CancellationToken cancellationToken) =>
        appender is IAppendProducedEventsUnlessCancelled cancellable
            ? cancellable.Append(eventSourceId, events, caller, cancellationToken)
            : appender.Append(eventSourceId, events, caller);

    // Each command resolves its own caller; providers without asynchronous resolution are read synchronously.
    async ValueTask<StageIdentityDetails> ResolveCaller(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return identity is IResolveStageIdentity resolver
            ? await resolver.Resolve(cancellationToken)
            : new StageIdentityDetails(identity.Current());
    }

    // The model's own rules and the properties its schema requires are checked before anything is appended. Left to the
    // event store, a missing property surfaces as a schema failure from the kernel - a server error naming nothing the
    // caller can act on - and the modeled rules would never run at all.
    void RequireValidInput(IReadOnlyDictionary<string, JsonElement> values)
    {
        var problems = new List<(string Property, string Message)>();
        foreach (var property in RequiredProperties(definition.Schema))
        {
            if (CommandPayloadValues.Lookup(values, property) is not { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) })
            {
                problems.Add((property, $"'{property}' is required."));
            }
        }

        var missing = problems.Select(problem => problem.Property).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var valuesJson = JsonSerializer.Serialize(values);
        problems.AddRange(StageRuleEvaluator.Evaluate(definition.Rules, valuesJson)
            .Where(violation => !missing.Contains(violation.PropertyName))
            .Select(violation => (violation.PropertyName, SensitiveValues.IsSecretPath(definition.Schema, violation.PropertyName)
                ? $"'{violation.PropertyName}' is invalid."
                : violation.Message)));

        if (problems.Count == 0)
        {
            return;
        }

        throw new CommandInputRejected(ValidationResult.Error(
            string.Join(' ', problems.Select(problem => problem.Message)),
            problems.Select(problem => problem.Property).Distinct()));
    }

    // The model names the property carrying the event source id, so successive commands for the same entity land on
    // the same stream. A command that declares no identifier - or whose payload carries no value for it - has no
    // entity to continue, so it opens a stream of its own rather than appending to an empty one every other such
    // command would share.
    string EventSourceId(IReadOnlyDictionary<string, JsonElement> payload)
    {
        if (definition.Identifier is not { Length: > 0 } identifier)
        {
            return Guid.NewGuid().ToString();
        }

        var value = CommandPayloadValues.Text(CommandPayloadValues.Lookup(payload, identifier));

        return value.Length > 0 ? value : Guid.NewGuid().ToString();
    }
}
