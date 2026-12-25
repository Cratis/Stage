// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using Cratis.Arc.Authorization;
using Cratis.Arc.Commands;
using Cratis.Arc.Http;
using Cratis.Arc.Testing.Commands;
using Cratis.Arc.Validation;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.Identities;
using Cratis.Chronicle.Testing;
using Cratis.Chronicle.Testing.EventSequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Api;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Semantics;
using Cratis.Stage.Specifications.Commands;
using Cratis.Stage.Specifications.Comparison;
using Cratis.Stage.Specifications.Types;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Stage.Specifications;

/// <summary>
/// Executes admitted specifications and event reactions against an isolated in-memory event log.
/// </summary>
public sealed partial class SemanticSpecificationExecutor : ISemanticSpecificationExecutor
{
    static readonly SemaphoreSlim _processGate = new(1, 1);
    static readonly ConcurrentDictionary<SemanticRevision, SemanticRuntimeTypes> _types = [];

    // Observe the actual retained world, including facts accepted before a reaction's refusal.
    // Kept internal so conformance can check counts without changing the public report schema.
    internal Action<SemanticId, int>? ObserveWorldFacts { private get; init; }

    /// <inheritdoc/>
    public async Task<SemanticSpecificationRunReport> Run(SemanticExecutionPlan plan, SemanticSpecificationSelection selection, SemanticSpecificationRunOptions options, CancellationToken cancellationToken = default)
    {
        var results = new List<SemanticSpecificationRunRecord>();
        var selected = Select(plan.Model.Application, selection).Select(item => (item.Slice, Specification: item.Specification.WithOmittedInputs(plan.Commands))).ToArray();
        foreach (var scope in selection.Scopes.IsDefault ? [] : selection.Scopes)
        {
            if (!ContainsScope(plan.Model.Application, scope))
            {
                results.Add(new(scope.ToString(), scope.ToString(), string.Empty, string.Empty, SemanticSpecificationOutcome.Unsupported, null, new(StageExecutionCapability.Specification, scope.ToString(), "The requested semantic scope is not in the plan."), [], null));
            }
        }

        for (var index = 0; index < selected.Length; index++)
        {
            var (slice, specification) = selected[index];
            if (cancellationToken.IsCancellationRequested)
            {
                results.AddRange(selected.Skip(index).Select(item => Cancelled(item.Slice, item.Specification)));
                break;
            }

            var blocker = options.DefaultCaller is null ? SemanticSpecificationAdmission.Check(plan, specification, options.BodyExecution) : new SemanticUnsupportedCapability(StageExecutionCapability.Authorization, specification.Id.ToString(), "Explicit caller context is not admitted.");
            if (blocker is not null)
            {
                results.Add(Unsupported(slice, specification, blocker));
                continue;
            }

            try
            {
                await _processGate.WaitAsync(cancellationToken);
                try
                {
                    results.Add(await Execute(specification, slice, plan, options, ObserveWorldFacts, cancellationToken));
                }
                finally
                {
                    _processGate.Release();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                results.AddRange(selected.Skip(index).Select(item => Cancelled(item.Slice, item.Specification)));
                break;
            }
            catch (OpaquePolicyReached exception)
            {
                results.Add(Unsupported(slice, specification, new(StageExecutionCapability.Authorization, specification.Id.ToString(), exception.Message)));
            }
            catch (SemanticProjectionLoweringRefused exception)
            {
                results.Add(Unsupported(slice, specification, new(StageExecutionCapability.Projection, exception.Projection.ToString(), exception.Message)));
            }
            catch (UnsupportedSemanticMapping exception)
            {
                results.Add(Unsupported(slice, specification, new(StageExecutionCapability.Command, specification.Id.ToString(), exception.Message)));
            }
            catch (Exception exception)
            {
                results.Add(Failed(slice, specification, [exception.Message]));
            }
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            results.AddRange(SemanticLifecycleSpecifications.Run(plan, selection));
            results.AddRange(SemanticGraphSpecifications.Run(plan, selection));
        }

        var enriched = results.Select(result => EnrichCaseFailure(result, options)).ToArray();

        return new("stage-spec-run/1", plan.Model.Application.Id.ToString(), plan.Revision.ToString(), enriched);
    }

    static SemanticSpecificationRunRecord EnrichCaseFailure(SemanticSpecificationRunRecord result, SemanticSpecificationRunOptions options)
    {
        if (result.Outcome != SemanticSpecificationOutcome.Failed ||
            !SemanticId.TryParse(result.SpecificationId, out var id) ||
            !options.SpecificationOrigins.TryGetValue(id, out var origin) || origin.Case is not { } row)
        {
            return result;
        }

        var fixtures = origin.Steps.SelectMany(step => step.Values.Select(value =>
            $"{step.Role}{(step.Example is null ? string.Empty : $" {step.Example.Name}")}: {value.Property} = {SpecificationFixtureText.Expression(value.Value)} ({value.Origin.ToString().ToLowerInvariant()}{(value.OverriddenValue is null ? string.Empty : $", replaces {SpecificationFixtureText.Expression(value.OverriddenValue)}")})"));
        var provenance = $"Effective fixtures: {string.Join("; ", fixtures)}.";
        var prefix = $"Case '{row.Name}' of '{origin.Authored.Name}': ";

        return result with { Failures = [.. result.Failures.Select(failure => $"{prefix}{failure} {provenance}")] };
    }

    static async Task<SemanticSpecificationRunRecord> Execute(SemanticSpecification specification, SemanticSlice slice, SemanticExecutionPlan plan, SemanticSpecificationRunOptions options, Action<SemanticId, int>? observeWorldFacts, CancellationToken cancellationToken)
    {
        // A specification is about the slice it belongs to and nothing else: other slices' reactions, captures and publications do not run.
        if (plan.IsolatedSlice is null && plan.SliceOf(specification.Id) is { } owner) plan = plan.IsolatedTo(owner);
        try
        {
            specification = SemanticCaptureSources.Normalize(plan, specification);
        }
        catch (InvalidSemanticContract exception)
        {
            return Rejected(slice, specification, new SemanticRejection(exception.Message));
        }
        if (SemanticRunContext.OccurrenceOf(specification) is { } instant) options = options with { Clock = new FixedSemanticClock(instant) };
        var when = specification.When;
        var command = when is null ? null : plan.Commands[when.Command];
        var runtimeTypes = _types.GetOrAdd(plan.Revision, static (_, source) => new SemanticRuntimeTypes(source), plan);
        var runtimeType = command is null ? typeof(DynamicCommand) : runtimeTypes.ForCommand(command);
        var instance = command is null ? null : Materialize(runtimeType, command, when!, plan);

        // An event that cannot be materialized stays out of the eager set; a run that needs it is refused when it is resolved.
        var eventTypes = runtimeTypes.MaterializableEvents();
        var defaults = new Defaults(new SemanticClientArtifactsProvider(eventTypes));
        using var eventScenario = new EventScenario(defaults);
        await using var context = new SemanticRunContext(runtimeType, command!, specification, options, runtimeTypes, eventScenario.EventLog, plan) { CancellationToken = cancellationToken };
        using var observation = observeWorldFacts is { } observe ? new WorldFactObservation(context, observe) : null;

        // A new Chronicle-backed event log and scenario are created for each specification.
        await AppendGivens(context, cancellationToken);
        if (await ExecuteAction(context, instance, slice, cancellationToken) is { } actionFailure) return actionFailure;

        var actionFacts = context.Facts.Count - specification.GivenEvents.Length;
        var reactions = new SemanticRunReactions(plan, context, specification.GivenEvents.Length, async (fixture, collectRefusalDetails, sourcelessCauseSource) =>
        {
            var invoked = plan.Commands[fixture.When!.Command];
            var invokedType = runtimeTypes.ForCommand(invoked);
            var invokedContext = new SemanticRunContext(invokedType, invoked, fixture, options, runtimeTypes, eventScenario.EventLog, plan, context, sourcelessCauseSource);
            var invokedInstance = Materialize(invokedType, invoked, fixture.When, plan);
            var principal = fixture.GivenCaller is null ? new ClaimsPrincipal() : SemanticPolicyEvaluator.SystemPrincipal(fixture.GivenCaller);

            return await ExecuteCommand(new(invokedContext, invokedInstance, slice, specification, plan, principal), cancellationToken, collectRefusalDetails);
        });
        var reactionFailure = specification switch
        {
            { WhenRedelivered: { } redelivery } => await reactions.Redeliver(redelivery.Reaction, redelivery.Given, cancellationToken),
            { WhenTrigger: { } fired } => await reactions.Fire(fired, cancellationToken),
            { WhenClock: not null } when SemanticSpecificationClock.TryGetAutomaticAction(specification, out var from, out var to) => await reactions.Advance(from!.Value, to!.Value, cancellationToken),
            _ => await reactions.Settle(cancellationToken)
        };
        if (reactionFailure is { } failure) return failure.ToRecord(slice, specification);

        return await Accepted(slice, specification, context, eventScenario, runtimeTypes, defaults, actionFacts, reactions.Invocations);
    }

    static async Task<SemanticSpecificationRunRecord?> ExecuteAction(SemanticRunContext context, DynamicCommand? instance, SemanticSlice slice, CancellationToken cancellationToken)
    {
        var specification = context.Specification;
        var plan = context.Plan;
        Cratis.Chronicle.Identities.IIdentityProvider? provider = null;
        Identity? previous = null;
        if (specification.GivenIdentity is { } identity)
        {
            provider = new BaseIdentityProvider();
            previous = provider.GetCurrent();
            context.CurrentActionIdentity = new(identity.Subject, identity.Name, identity.UserName);
            provider.SetCurrentIdentity(context.CurrentActionIdentity);
        }
        try
        {
            if (specification.WhenAppended is { } appended)
            {
                return (await AppendFact(plan, context, appended, cancellationToken))?.ToRecord(slice, specification);
            }

            return instance is null ? null : (await ExecuteCommand(new(context, instance, slice, specification, plan), cancellationToken)).Failure;
        }
        finally
        {
            context.CurrentActionIdentity = null;
            if (previous is not null) provider!.SetCurrentIdentity(previous);
        }
    }

    static async Task AppendGivens(SemanticRunContext context, CancellationToken cancellationToken)
    {
        foreach (var given in context.Specification.GivenEvents)
        {
            await context.Append(given, cancellationToken);
        }
    }

    static async Task<SemanticRunReactionFailure?> AppendFact(SemanticExecutionPlan plan, SemanticRunContext context, SemanticSpecificationAppend appended, CancellationToken cancellationToken)
    {
        var candidate = new SemanticConstraintEvaluator.Fact(appended.EventContract, appended.EventSource?.Value ?? SemanticValue.Null, appended.Values);
        var history = context.Facts.Select((fact, index) => new SemanticConstraintEvaluator.Fact(fact.EventContract, context.Destinations[index], fact.Values)).ToArray();
        if (SemanticConstraintEvaluator.FindViolation(plan, history, [candidate]) is { } violation) return SemanticRunReactionFailure.Reject(SemanticConstraintEvaluator.Message(violation), violation.Name);
        var fact = new SemanticSpecificationEvent(appended.EventContract, appended.Values) { EventSource = appended.EventSource, Route = appended.Route };
        if (SemanticRunAdmission.CheckProjectionFact(plan, fact, SemanticRunRoutes.Format(plan, fact.Route), null, context.AuthoredOccurrence) is { } blocker) return SemanticRunReactionFailure.Refused(blocker);
        await context.Append(fact, candidate.Destination, cancellationToken);
        return null;
    }

    static DynamicCommand Materialize(Type runtimeType, SemanticCommand command, SemanticSpecificationCommand when, SemanticExecutionPlan plan)
    {
        var instance = (DynamicCommand)Activator.CreateInstance(runtimeType)!;

        // Keep malformed inputs out of JSON binding; preparation rejects them after authorization, before rules.
        if (SemanticDateComparisons.CheckInputs(plan.Model.Application, command, when.Values) is not null ||
            SemanticConceptValues.RequestFailure(plan, command, when.Values) is not null)
        {
            return instance;
        }
        var context = new SemanticApplicationContext(plan);
        foreach (var value in when.Values)
        {
            var property = command.Properties.Single(property => property.Id == value.TargetProperty);
            instance.Data[property.Name] = JsonSerializer.Deserialize<JsonElement>(SemanticRunContext.Canonical(value.Value, property.Type, context));
        }

        return instance;
    }

    static async Task<SemanticInvocationOutcome> ExecuteCommand(SemanticCommandRun run, CancellationToken cancellationToken, bool collectRefusalDetails = false)
    {
        var context = run.Context;
        context.ProjectionLoweringRefusal = null;
        var specification = context.Specification;
        var command = context.Command;
        if (SemanticVersionFeatures.UnsupportedReadRequirements(command).FirstOrDefault() is { } feature)
        {
            return new(Unsupported(run.Slice, run.Expected, new(feature.Capability, feature.Artifact.ToString(), $"{feature.Code}: {feature.Message}")));
        }
        var priorFacts = context.Facts.Count;
        var caller = specification.GivenCaller;
        var principal = run.ReactionPrincipal ?? (caller is null ? new ClaimsPrincipal() : SemanticPolicyEvaluator.Principal(caller));
        var allowed = SemanticPolicyEvaluator.Allows(command.Authorization, run.Plan, caller, principal, command, specification, context.ReadModelInstances);
        try
        {
            if (allowed && PrepareCommand(run, collectRefusalDetails) is { } preparation) return preparation;
        }
        catch (InvalidSemanticContract exception) when (exception is InvalidClockValueOffset or InvalidConditionArithmetic)
        {
            var rejection = new SemanticRejection(exception.Message) { Category = SemanticRejectionCategory.Contract };
            return new(Rejected(run.Slice, run.Expected, rejection, contract: true), collectRefusalDetails ? new("contract", [], rejection.Message) : null);
        }

        await using var scenario = new CommandScenario<object>();
        var principalOverride = ConfigureScenario(scenario, run, principal);
        using var scope = principalOverride.BeginScope(principal);
        var result = await scenario.Execute(run.Instance, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var failure = CommandOutcome(run, result, allowed, priorFacts);
        if (failure is null && context.HandlerBodyReached && command.Handler is { } handler)
        {
            var resultContract = handler.ResultVersion == 2 ? " Result contract v2 (may produce) is not executed at runtime yet." : string.Empty;
            failure = Unsupported(run.Slice, run.Expected, new(
                StageExecutionCapability.ImplementationBody,
                command.Id.ToString(),
                $"STAGE-IMPL-002: Command '{command.Name}' (requirement {handler.RequirementId}). {BodyDiagnostics.NotExecuted(SemanticImplementationRole.CommandHandler)}{resultContract}".ReplaceLineEndings(" ")));
        }
        var refusal = collectRefusalDetails && !allowed && !result.HasExceptions && !result.IsAuthorized && context.Facts.Count == priorFacts
            ? new SemanticInvocationRefusalOutcome("authorization", [], SemanticRejection.Unauthorized.Message) : null;

        return new(failure, refusal, result);
    }

    static CurrentPrincipalAccessor ConfigureScenario(CommandScenario<object> scenario, SemanticCommandRun run, ClaimsPrincipal principal)
    {
        var context = run.Context;
        if (SemanticSpecificationClock.TryGetOccurrence(context.Specification, out var instant)) scenario.Clock(instant);
        scenario.Services.AddSingleton(context);
        scenario.Services.AddSingleton<IDiscoverableValidators>(new SemanticCommandValidators(context));
        scenario.Services.AddSingleton<IAuthorizationEvaluator>(new SemanticArcAuthorization(run.Plan, context.Command, context.Specification, principal, context.CommandType, context.ReadModelInstances));
        var principalOverride = new CurrentPrincipalAccessor(new HttpRequestContextAccessor());
        scenario.Services.AddSingleton<ICurrentPrincipalOverride>(principalOverride);
        scenario.Services.AddSingleton<ICurrentPrincipalAccessor>(principalOverride);

        return principalOverride;
    }

    static SemanticSpecificationRunRecord? CommandOutcome(SemanticCommandRun run, CommandResult result, bool allowed, int priorFacts)
    {
        var (slice, expected) = (run.Slice, run.Expected);
        if (run.Context.ProjectionLoweringRefusal is { } refusal)
        {
            return Unsupported(slice, expected, new(StageExecutionCapability.Projection, refusal.Projection.ToString(), refusal.Message));
        }
        if (result.HasExceptions) return Failed(slice, expected, [.. result.ExceptionMessages]);
        if (!result.IsAuthorized)
        {
            if (allowed || run.Context.Facts.Count != priorFacts) return Failed(slice, expected, ["Arc denied an allowed command or appended facts before denial."]);

            return Rejected(slice, expected, SemanticRejection.Unauthorized);
        }
        if (!allowed) return Failed(slice, expected, ["Arc accepted a command rejected by the ESM authorization policy."]);

        return result.ValidationResults.FirstOrDefault()?.Message is { } rejection ? Rejected(slice, expected, rejection) : null;
    }

    static SemanticInvocationOutcome? PrepareCommand(SemanticCommandRun run, bool collectRefusalDetails)
    {
        var (context, slice, expected) = (run.Context, run.Slice, run.Expected);
        if (SemanticDateComparisons.CheckInputs(run.Plan.Model.Application, context.Command, context.Specification.When!.Values)?.Message is { } dateFailure)
        {
            return new(Rejected(slice, expected, dateFailure), collectRefusalDetails ? new("validation", [], dateFailure) : null);
        }
        if (CommandClockFailure(context) is { } clockFailure)
        {
            var rejection = new SemanticRejection(clockFailure) { Category = SemanticRejectionCategory.Contract };
            return new(Rejected(slice, expected, rejection, contract: true), collectRefusalDetails ? new("contract", [], rejection.Message) : null);
        }
        if (SemanticConceptValues.RequestFailure(run.Plan, context.Command, context.Specification.When!.Values) is { } contractFailure)
        {
            if (!SemanticCommandClockSupport.UsesValueOffset(context.Command)) return new(Rejected(slice, expected, contractFailure));
            var rejection = new SemanticRejection(contractFailure) { Category = SemanticRejectionCategory.Contract };
            return new(Rejected(slice, expected, rejection, contract: true), collectRefusalDetails ? new("contract", [], rejection.Message) : null);
        }
        var failures = context.Reads.Failures(context).ToArray();
        if (failures.Length > 0)
        {
            var errors = failures.Where(failure => failure.Severity == SemanticValidationSeverity.Error).ToArray();
            return new(Rejected(slice, expected, failures[0].Message), !collectRefusalDetails || errors.Length == 0 ? null : new("validation", [], string.Join('\n', errors.Select(failure => failure.Message))));
        }
        if (CommandInputOutcome(context, slice, true) is { } inputOutcome) return new(Reframe(inputOutcome, slice, expected));
        if (run.IsInvocation && SemanticSpecificationAdmission.Check(run.Plan, context.Specification, context.BodyExecution) is { } blocker) return new(Unsupported(slice, expected, blocker));
        if (NeedsExplicitDestination(context))
        {
            return new(Unsupported(slice, expected, new(StageExecutionCapability.IdentityAllocation, context.Command.Id.ToString(), "An accepted command requires an explicit destination.")));
        }

        if (context.Command.Handler is null) return CommandAppendOutcome(run, collectRefusalDetails);

        // Authorization and every validation have passed, so only now may an admitted handler body run.
        return context.BodyExecution?.Runs(context.Command) == true ? HandlerAppendOutcome(run, collectRefusalDetails) : null;
    }

    static string? CommandClockFailure(SemanticRunContext context) => SemanticCommandClockSupport.Uses(context.Command) && context.AuthoredOccurrence is null
        ? SemanticUtcNow.MissingOccurrence
        : SemanticCommandClockSupport.RuntimeZone(context.Plan.Model.Application, context.Command, context.Specification.GivenTimeZone).Failure;

    static bool NeedsExplicitDestination(SemanticRunContext context) =>
        (context.Command.Handler is null || context.BodyExecution?.Runs(context.Command) == true) && context.Specification.When!.EventSource is null && context.Command.Destination?.Value is null && context.Command.Produces.Where(context.Holds).Any(produced => produced.Destination is null);

    static SemanticInvocationOutcome? CommandAppendOutcome(SemanticCommandRun run, bool collectRefusalDetails)
    {
        var (context, slice, expected) = (run.Context, run.Slice, run.Expected);
        var productions = context.Command.Produces.Where(context.Holds).ToArray();
        if (context.ClockMappingOverflows(productions))
        {
            var rejection = new SemanticRejection("A clock mapping result is outside the supported date range.") { Category = SemanticRejectionCategory.Contract };
            return new(Rejected(slice, expected, rejection, contract: true), collectRefusalDetails ? new("contract", [], rejection.Message) : null);
        }
        return ProducedOutcome(run, [.. productions.Select(context.Produce)], collectRefusalDetails);
    }

    static SemanticInvocationOutcome? HandlerAppendOutcome(SemanticCommandRun run, bool collectRefusalDetails)
    {
        var context = run.Context;
        var result = context.InvokeHandler();
        context.BodyCancellation.ThrowIfCancellationRequested();
        var (facts, failure) = SemanticHandlerFacts.Create(context, result);
        if (failure is not null)
        {
            var detail = $"{failure} Command '{context.Command.Name}' (requirement {context.Command.Handler!.RequirementId}).".ReplaceLineEndings(" ");
            return new(Unsupported(run.Slice, run.Expected, new(StageExecutionCapability.ImplementationBody, context.Command.Id.ToString(), detail)));
        }

        context.HandlerFacts = facts;
        return ProducedOutcome(run, facts, collectRefusalDetails);
    }

    static SemanticInvocationOutcome? ProducedOutcome(SemanticCommandRun run, ImmutableArray<(SemanticSpecificationEvent Fact, SemanticValue Destination)> produced, bool collectRefusalDetails)
    {
        var (context, slice, expected) = (run.Context, run.Slice, run.Expected);
        var history = context.Facts.Select((fact, index) => new SemanticConstraintEvaluator.Fact(fact.EventContract, context.Destinations[index], fact.Values)).ToArray();
        var candidates = produced.Select(item => new SemanticConstraintEvaluator.Fact(item.Fact.EventContract, item.Destination, item.Fact.Values)).ToArray();
        if (ReusesGeneratedSource(context, candidates.Select(candidate => candidate.Destination)))
        {
            return new(Rejected(slice, expected, SemanticGenerationShapes.FreshnessMessage));
        }
        var violations = SemanticConstraintEvaluator.FindViolations(run.Plan, history, candidates);
        var constraints = (collectRefusalDetails ? violations : violations.Take(1)).ToArray();
        if (constraints.Length > 0)
        {
            var first = constraints[0];
            var refusal = collectRefusalDetails ? new SemanticInvocationRefusalOutcome(
                "constraint",
                [.. constraints.Select(constraint => new SemanticConstraintFailure(constraint.Name, SemanticConstraintEvaluator.Message(constraint)))],
                string.Join('\n', constraints.Select(SemanticConstraintEvaluator.Message))) : null;
            return new(Rejected(slice, expected, new SemanticRejection(SemanticConstraintEvaluator.Message(first), first.Name)), refusal);
        }

        foreach (var (fact, _) in produced)
        {
            if (SemanticRunAdmission.CheckProjectionFact(run.Plan, fact, SemanticRunRoutes.Format(run.Plan, fact.Route), null, context.AuthoredOccurrence) is { } blocker) return new(Unsupported(slice, expected, blocker));
        }

        return context.Facts.Count - expected.GivenEvents.Length + candidates.Length > SemanticRunReactions.MaximumFacts
            ? new(SemanticRunReactions.FactLimit().ToRecord(slice, expected)) : null;
    }

    static SemanticSpecificationRunRecord Reframe(SemanticSpecificationRunRecord result, SemanticSlice slice, SemanticSpecification expected) =>
        result.Trace?.Rejection is { } rejection
            ? Rejected(slice, expected, new SemanticRejection(rejection, result.Trace.RejectionCode))
            : result with { SpecificationId = expected.Id.ToString(), Name = expected.Name, SliceId = slice.Id.ToString(), SliceKind = slice.Kind.ToString() };

    static SemanticSpecificationRunRecord? CommandInputOutcome(SemanticRunContext context, SemanticSlice slice, bool allowed)
    {
        if (!allowed) return null;

        // The reference resolves the route after authorization and validation, before identity allocation.
        if (!context.TryResolveRoute(out var routeFailure))
        {
            return Rejected(slice, context.Specification, SemanticStreamIdFormatter.FailureMessage(routeFailure));
        }

        return GeneratedFixtureOutcome(context, slice, allowed);
    }

    static SemanticSpecificationRunRecord? GeneratedFixtureOutcome(SemanticRunContext context, SemanticSlice slice, bool allowed)
    {
        if (!allowed) return null;
        var command = context.Command;
        var properties = command.Properties.Where(property => property.IsGenerated).ToArray();
        if (properties.Length == 0) return null;
        var specification = context.Specification;
        var generated = specification.When!.GeneratedValues.IsDefault ? [] : specification.When.GeneratedValues;
        if (FixtureShapeFailure(context, properties, generated) is { } shapeFailure)
        {
            return Rejected(slice, specification, shapeFailure);
        }
        if (properties.Any(property => !generated.Any(value => value.TargetProperty == property.Id)))
        {
            return Unsupported(slice, specification, new(StageExecutionCapability.IdentityAllocation, command.Id.ToString(), "Generated command values require deterministic fixtures."));
        }
        return null;
    }

    static string? FixtureShapeFailure(SemanticRunContext context, IEnumerable<SemanticProperty> properties, System.Collections.Immutable.ImmutableArray<SemanticPropertyValue> generated)
    {
        if (SemanticGenerationShapes.UsesConceptGeneration(context.Plan.Model.Application) ||
            context.Plan.Model.Application.Concepts.Any(concept => !concept.Validations.IsEmpty && properties.Any(property => property.Type.Target == concept.Id)))
        {
            return StrategyFixtureFailure(context, generated);
        }

        return GeneratedFixturesMatch(properties, generated) ? null : "Generated fixtures do not match the command's generated UUID properties.";
    }

    static bool GeneratedFixturesMatch(IEnumerable<SemanticProperty> properties, System.Collections.Immutable.ImmutableArray<SemanticPropertyValue> generated) =>
        generated.Select(value => value.TargetProperty).Distinct().Count() == generated.Length &&
        generated.All(value => properties.Any(property => property.Id == value.TargetProperty) && IsUuidFixture(value.Value));

    static bool IsUuidFixture(SemanticValue value) => value is SemanticTextValue text && Guid.TryParse(text.Value, out _);

    static async Task<SemanticSpecificationRunRecord> Accepted(SemanticSlice slice, SemanticSpecification specification, SemanticRunContext context, EventScenario eventScenario, SemanticRuntimeTypes runtimeTypes, Defaults defaults, int actionFacts, IReadOnlyList<SemanticRecordedInvocation> invocations)
    {
        var plan = context.Plan;
        var persisted = await eventScenario.EventLog.GetFromSequenceNumber(EventSequenceNumber.First);
        if (persisted.Count != context.Facts.Count)
        {
            throw new SemanticAppendFailed("The in-memory Chronicle log does not contain every accepted fact.");
        }

        var facts = context.Facts.Skip(specification.GivenEvents.Length).ToArray();
        var destinations = context.Destinations.Skip(specification.GivenEvents.Length).ToArray();
        var factTags = context.FactTags.Skip(specification.GivenEvents.Length).ToArray();
        var queries = specification.ThenQueries;
        for (var index = 0; index < queries.Length; index++)
        {
            var assertion = queries[index];
            var query = plan.Queries[assertion.Query];
            if (query.Argument?.Source is { } source)
            {
                if (SemanticRunQueries.ResolveCallerKey(source, specification.GivenCaller) is not { } key)
                {
                    return Rejected(slice, specification, SemanticRejection.CallerIdentityRequired);
                }

                assertion = assertion with { Key = key };
                queries = queries.SetItem(index, assertion);
            }

            if (!SemanticPolicyEvaluator.Allows(query, assertion.Key, plan, specification.GivenCaller, context.ReadModelInstances))
            {
                return Rejected(slice, specification, SemanticRejection.Unauthorized);
            }
            if (SemanticQueryValidation.Failures(plan, query, assertion).FirstOrDefault() is { } validation)
            {
                return Rejected(slice, specification, new SemanticRejection(validation.Message) { Category = SemanticRejectionCategory.Validation });
            }
            if (SemanticRunQueryTones.CalendarFailure(plan.Model.Application, query, specification) is { } calendarFailure)
            {
                return Rejected(slice, specification, new SemanticRejection(calendarFailure) { Category = SemanticRejectionCategory.Contract });
            }
        }
        specification = specification with { ThenQueries = queries };
        var failures = SemanticExpectationComparer.Compare(specification, new(facts, destinations, plan, actionFacts)
        {
            FactTags = factTags,
            Invocations = invocations
        }).ToList();
        var (projected, projectionBlocker, projectionFailures) = ProjectWorld(specification, context, runtimeTypes, defaults);
        if (projectionBlocker is not null) return Unsupported(slice, specification, projectionBlocker);
        failures.AddRange(projectionFailures);
        var trace = new SemanticExecutionTrace(
            [.. facts.Select((fact, index) => new SemanticTraceFact(
                fact.EventContract.ToString(),
                TraceEventSourceType(plan.Model.SemanticVersion, fact),
                SemanticRunContext.Canonical(destinations[index]),
                fact.Values.ToDictionary(value => value.TargetProperty.ToString(), value => SemanticRunContext.Canonical(
                    value.Value, plan.Events[fact.EventContract].Properties.Single(property => property.Id == value.TargetProperty).Type, new SemanticApplicationContext(plan))))
            {
                Route = SemanticRunRoutes.Format(plan, fact.Route)
            })],
            projected.ToDictionary(row => $"{row.ReadModel}:{SemanticRunTraceKeys.Canonical(row.Key, plan.ReadModels[row.ReadModel])}", row => JsonSerializer.Serialize(row.Values.ToDictionary(value => value.TargetProperty.ToString(), value => SemanticRunContext.Canonical(value.Value)))),
            specification.ThenQueries.Select((query, index) => (query, index)).ToDictionary(
                entry => $"{entry.index}:{entry.query.Query}:{SemanticRunContext.Canonical(entry.query.Key)}",
                entry => JsonSerializer.Serialize(SemanticRunQueries.Select(plan, entry.query, projected, specification).Select(row => row.Values.ToDictionary(value => value.TargetProperty.ToString(), value => SemanticRunContext.Canonical(value.Value))))),
            null);
        return Settled(slice, specification, failures, trace);
    }

    static string? TraceEventSourceType(SemanticVersion version, SemanticSpecificationEvent fact)
    {
        if (version == SemanticVersion.V1)
        {
            return null;
        }

        if (fact.EventSource is null)
        {
            return null;
        }

        if (fact.EventSource.Type.Kind == SemanticTypeReferenceKind.Concept)
        {
            return fact.EventSource.Type.Target.ToString();
        }

        return fact.EventSource.Type.Primitive.ToString();
    }

    static (IReadOnlyList<SemanticRunProjections.Projected> Rows, SemanticUnsupportedCapability? Blocker, IEnumerable<string> Failures) ProjectWorld(SemanticSpecification specification, SemanticRunContext context, SemanticRuntimeTypes runtimeTypes, Defaults defaults)
    {
        // Expected rejection/denial is settled without projection replay, even when the command accepts.
        if (!specification.ThenErrors.IsEmpty || specification.ThenDenied) return ([], null, []);
        var projected = SemanticRunProjections.Execute(context.Plan, specification, context, runtimeTypes, defaults);
        var blocker = SemanticRunAdmission.CheckProjectionWorld(context.Plan, projected.Select(row => row.ReadModel), context.BodyExecution);
        var failures = SemanticExpectationComparer.CompareProjections(specification, projected, context.Plan)
            .Concat(SemanticExpectationComparer.CompareResponse(specification.ThenReturns, context.Response));
        return (projected, blocker, failures);
    }

    static bool ContainsScope(SemanticApplication application, SemanticId scope) =>
        scope == application.Id || application.Modules.Any(module => module.Id == scope || ContainsFeature(module.Features, scope));

    static bool ContainsFeature(IEnumerable<SemanticFeature> features, SemanticId scope) =>
        features.Any(feature => feature.Id == scope || feature.Slices.Any(slice => slice.Id == scope || slice.Specifications.Any(specification => specification.Id == scope)) || ContainsFeature(feature.Features, scope));

    static IEnumerable<(SemanticSlice Slice, SemanticSpecification Specification)> Select(SemanticApplication application, SemanticSpecificationSelection selection)
    {
        var scopes = selection.Scopes.IsDefault ? [] : selection.Scopes;
        foreach (var module in application.Modules)
        {
            foreach (var result in SelectFeatures(module.Features, scopes, scopes.IsEmpty || scopes.Contains(application.Id) || scopes.Contains(module.Id)))
            {
                yield return result;
            }
        }
    }

    static IEnumerable<(SemanticSlice Slice, SemanticSpecification Specification)> SelectFeatures(IEnumerable<SemanticFeature> features, System.Collections.Immutable.ImmutableArray<SemanticId> scopes, bool inherited)
    {
        foreach (var feature in features)
        {
            var selected = inherited || scopes.Contains(feature.Id);
            foreach (var slice in feature.Slices)
            {
                foreach (var specification in slice.Specifications)
                {
                    if (selected || scopes.Contains(slice.Id) || scopes.Contains(specification.Id))
                    {
                        yield return (slice, specification.WithPinnedActionValues());
                    }
                }
            }

            foreach (var result in SelectFeatures(feature.Features, scopes, selected))
            {
                yield return result;
            }
        }
    }

    sealed class WorldFactObservation(SemanticRunContext context, Action<SemanticId, int> observe) : IDisposable
    {
        public void Dispose() => observe(context.Specification.Id, context.Facts.Count);
    }
}
