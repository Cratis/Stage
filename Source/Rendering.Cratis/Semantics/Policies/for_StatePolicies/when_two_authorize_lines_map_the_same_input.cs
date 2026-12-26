// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using Cratis.Arc.Authorization;
using Cratis.Arc.Commands;
using Cratis.Chronicle.ReadModels;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Policies.for_StatePolicies;

// Each line keeps its own mapping (GHSA-34cg-9xxg-rxwc): using the first for both would never look at the second account.
public class when_two_authorize_lines_map_the_same_input : Specification
{
    const string Source = """
        concept AccountId : String
        policy AccountOpen
          account AccountId
          reads Account as recorded by account
          require recorded.open == true
        module Banking
          feature Transfers
            slice StateChange Transferring
              command TransferMoney
                fromAccount AccountId identifier
                toAccount AccountId
                authorize AccountOpen
                  account = fromAccount
                authorize AccountOpen
                  account = toAccount
                produces MoneyTransferred
                  for fromAccount
                  toAccount = toAccount
              event MoneyTransferred
                toAccount AccountId
            slice StateView Accounts
              readmodel Account
                accountId AccountId key
                open Bool
              event AccountOpened
                open Bool
              projection BuildAccount => Account
                from AccountOpened
                  accountId = $eventSourceId
                  open = open
        """;

    Assembly _assembly = null!;
    ExecutableSemanticModel _model = null!;

    void Because()
    {
        var loaded = opaque_policy_model.Load(Source);
        _model = loaded.Model;
        var plan = opaque_policy_model.Plan(loaded);
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        _assembly = opaque_policy_model.Compile(plan);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void should_read_the_account_each_line_names(bool fromOpen, bool toOpen, bool allowed) => Allows(fromOpen, toOpen).ShouldEqual(allowed);

    bool Allows(bool fromOpen, bool toOpen)
    {
        var command = _model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Commands).Single();
        var type = Generated("TransferMoney");
        var instance = Activator.CreateInstance(type, Id("from"), Id("to"));
        var readModels = Accounts.Create(key => Account(key, key == "from" ? fromOpen : toOpen));
        var policy = (IAuthorizationPolicy)Activator.CreateInstance(Generated(policy_names.ClassOf(_model, command.Id)), readModels)!;
        var context = new AuthorizationPolicyContext(opaque_policy_model.Caller(), type, new CommandContext(CorrelationId.New(), type, instance, [], CommandContextValues.Empty)) { ReceivedAt = opaque_policy_model.Receipt };

        return policy.IsAuthorized(context, CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }

    Type Generated(string name) => _assembly.GetTypes().Single(candidate => candidate.Name == name);

    object Id(string value) => Activator.CreateInstance(Generated("AccountId"), value)!;

    object Account(string key, bool open)
    {
        var constructor = Generated("Account").GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();

        return constructor.Invoke([.. constructor.GetParameters().Select(parameter => parameter.ParameterType == typeof(bool) ? open : Id(key))]);
    }

    public class Accounts : DispatchProxy
    {
        Func<string, object> _account = null!;

        public static IReadModels Create(Func<string, object> account)
        {
            var proxy = Create<IReadModels, Accounts>();
            ((Accounts)(object)proxy)._account = account;

            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name != nameof(IReadModels.GetInstanceById) || !targetMethod.IsGenericMethod)
            {
                throw new NotSupportedException(targetMethod.Name);
            }

            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(targetMethod.GetGenericArguments()[0])
                .Invoke(null, [_account(((ReadModelKey)args![0]!).Value)]);
        }
    }
}
#endif
