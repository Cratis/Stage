// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Specifications.for_SemanticGraphSpecifications;

public class when_deciding_query_expectations : Specification
{
    const string Kari = "11111111-1111-4111-8111-111111111111";
    const string Ola = "33333333-3333-4333-8333-333333333333";
    const string Ops = "22222222-2222-4222-8222-222222222222";
    const string Dev = "44444444-4444-4444-8444-444444444444";
    const string Nobody = "55555555-5555-4555-8555-555555555555";

    const string Model =
        "command reads protected\n" +
        "concept PersonId : Uuid\nconcept GroupId : Uuid\n" +
        "module M\n  feature F\n    slice StateView S\n" +
        "      event PersonRegistered\n        name String\n" +
        "      graph G\n        node Person\n          personId PersonId key\n          name String\n" +
        "        node Group\n          groupId GroupId key\n          title String\n" +
        "        edge MEMBER_OF source Person target Group\n          since String optional\n" +
        "        edge LEADS source Person target Group\n" +
        "      readmodel Membership\n        personId PersonId key\n        person String\n        title String\n        since String optional\n" +
        "      readmodel Leadership\n        groupId GroupId key\n        title String\n        leader String optional\n" +
        "      query MembersOf => Membership[] graph G\n        filter groupId GroupId\n" +
        "        match person:Person -link:MEMBER_OF-> group:Group\n        where group.groupId = $groupId\n" +
        "        return\n          personId = person.personId\n          person = person.name\n          title = group.title\n          since = link.since\n" +
        "      query Leaders => Leadership[] graph G\n" +
        "        match group:Group\n        optional match group:Group <-LEADS- leader:Person\n" +
        "        return\n          groupId = group.groupId\n          title = group.title\n          leader = leader.name\n" +
        "      query OpsMembers => Membership[] graph G\n" +
        "        match person:Person -link:MEMBER_OF-> group:Group\n        where group.title = \"Ops\"\n" +
        "        return\n          personId = person.personId\n          person = person.name\n          title = group.title\n          since = link.since\n";

    const string Seed =
        "        given graph G\n" +
        $"          has node Person \"{Kari}\"\n            name = \"Kari\"\n" +
        $"          has node Person \"{Ola}\"\n            name = \"Ola\"\n" +
        $"          has node Group \"{Ops}\"\n            title = \"Ops\"\n" +
        $"          has node Group \"{Dev}\"\n            title = \"Dev\"\n" +
        $"          has edge MEMBER_OF from \"{Kari}\" to \"{Ops}\"\n            since = \"2026\"\n" +
        $"          has edge MEMBER_OF from \"{Ola}\" to \"{Dev}\"\n" +
        $"          has edge LEADS from \"{Kari}\" to \"{Ops}\"\n";

    const string GivenOwner = $"        given GroupOwned\n          for \"{Ops}\"\n          owner = \"kari\"\n          note = \"first\"\n";
    const string GivenOwnerWithoutNote = $"        given GroupOwned\n          for \"{Ops}\"\n          owner = \"kari\"\n";
    const string AppendedOwner = $"        when append GroupOwned\n          for \"{Ops}\"\n          owner = \"kari\"\n";

    static readonly string StateProtectedModel =
        "policy IsOwner\n  reads GroupOwner as group by groupId\n  require group.owner == $identity.id\n" +
        Model
            .Replace("      graph G\n", "      event GroupOwned\n        owner String\n        note String optional\n      graph G\n", StringComparison.Ordinal)
            .Replace(
                "      query MembersOf => Membership[] graph G\n        filter groupId GroupId\n",
                "      readmodel GroupOwner\n        groupId GroupId key\n        owner String\n        note String optional\n" +
                "      projection GroupOwners => GroupOwner\n        from GroupOwned\n          groupId = $eventSourceId\n          owner = owner\n          note = note\n" +
                "      query MembersOf => Membership[] graph G\n        by groupId GroupId\n        authorize IsOwner\n",
                StringComparison.Ordinal);

    const string PresenceSlice =
        "    slice StateChange AddingNotes\n      command AddNote\n        noteId String identifier\n        noted String optional\n" +
        "        produces NoteRequested\n          for noteId\n" +
        "        produces when noted != null\n          NoteRecorded\n            for noteId\n            noted = noted\n" +
        "      event NoteRequested\n      event NoteRecorded\n        noted String\n";

    static string Members(string group, string rows) => $"        then query MembersOf\n          arguments\n            groupId = \"{group}\"\n{rows}";

    static (bool Passed, bool SameAsReference) Decide(string then, string modelSource = Model)
    {
        var (_, passed, same) = DecideIn(then, modelSource);
        return (passed, same);
    }

    static (ExecutableSemanticModel Model, bool Passed, bool SameAsReference) DecideIn(string then, string modelSource)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("M"));
        var source = $"{modelSource}      specification S\n{Seed}{then}";
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("m"), "m", "M.play", source);
        var compilation = new SemanticModelCompiler().Compile("M", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var model = compilation.Value.Model;
        var specification = model.Application.GraphSpecifications.Single();
        var failures = SemanticGraphFold.Decide(model.Application, specification);
        var reference = SemanticGraphRunner.RunAll(model).Single().Failures;
        return (model, failures.IsEmpty, failures.SequenceEqual(reference));
    }

    [Theory]
    [InlineData(Ops, "          result\n            person = \"Kari\"\n            title = \"Ops\"\n", true)]
    [InlineData(Ops, "          result\n            since = \"2026\"\n", true)]
    [InlineData(Dev, "          result\n            person = \"Ola\"\n", true)]
    [InlineData(Ops, "          result\n            person = \"Ola\"\n", false)]
    [InlineData(Ops, "", false)]
    [InlineData(Nobody, "", true)]
    public void should_decide_a_query_expectation_as_the_reference_runner_does(string group, string rows, bool passes)
    {
        var (passed, same) = Decide(Members(group, rows));
        passed.ShouldEqual(passes);
        same.ShouldBeTrue();
    }

    [Theory]
    [InlineData("        then query OpsMembers\n          result\n            person = \"Kari\"\n", true)]
    [InlineData("        then query Leaders\n          result\n            title = \"Ops\"\n            leader = \"Kari\"\n          result\n            title = \"Dev\"\n", true)]
    [InlineData("        then query Leaders\n          result\n            title = \"Ops\"\n            leader = \"Ola\"\n          result\n            title = \"Dev\"\n", false)]
    [InlineData("        then query OpsMembers exactly\n          result\n            person = \"Kari\"\n", false)]
    public void should_decide_a_literal_an_optional_match_and_an_exact_row_as_the_reference_runner_does(string then, bool passes)
    {
        var (passed, same) = Decide(then);
        passed.ShouldEqual(passes);
        same.ShouldBeTrue();
    }

    [Theory]
    [InlineData("        given caller\n          authenticated\n          claim \"access\" = \"reader\"\n", false, true)]
    [InlineData("        given caller\n          authenticated\n          claim \"access\" = \"other\"\n", true, true)]
    [InlineData("        given caller\n          authenticated\n", false, false)]
    [InlineData("        given caller\n          authenticated\n          claim \"access\" = \"reader\"\n", true, false)]
    public void should_apply_the_caller_and_assert_denial(string caller, bool expectDenied, bool passes)
    {
        var protectedModel = "policy GraphReader\n  require claim \"access\" matches \"reader\"\n" +
            Model.Replace("query OpsMembers => Membership[] graph G\n", "query OpsMembers => Membership[] graph G\n        authorize GraphReader\n", StringComparison.Ordinal);
        var rows = expectDenied ? "        then denied\n" : "          result\n            person = \"Kari\"\n";
        var (passed, same) = Decide($"{caller}        then query OpsMembers\n{rows}", protectedModel);
        passed.ShouldEqual(passes);
        same.ShouldBeTrue();
    }

    // A presence test on a command needs v88, so the policy can only be decided at the version of the model.
    [Theory]
    [InlineData("reader", false, true)]
    [InlineData("other", true, true)]
    [InlineData("other", false, false)]
    [InlineData("reader", true, false)]
    public void should_apply_the_caller_in_a_model_with_a_presence_test(string access, bool expectDenied, bool passes)
    {
        var source = "policy GraphReader\n  require claim \"access\" matches \"reader\"\n" +
            Model
                .Replace("    slice StateView S\n", PresenceSlice + "    slice StateView S\n", StringComparison.Ordinal)
                .Replace("query OpsMembers => Membership[] graph G\n", "query OpsMembers => Membership[] graph G\n        authorize GraphReader\n", StringComparison.Ordinal);
        var rows = expectDenied ? "        then denied\n" : "          result\n            person = \"Kari\"\n";
        var (model, passed, same) = DecideIn($"        given caller\n          authenticated\n          claim \"access\" = \"{access}\"\n        then query OpsMembers\n{rows}", source);
        model.SemanticVersion.ShouldEqual(SemanticVersion.V88);
        passed.ShouldEqual(passes);
        same.ShouldBeTrue();
    }

    [Theory]
    [InlineData("          userName \"kari\"\n", SemanticSpecificationOutcome.Unsupported)]
    [InlineData("          authenticated\n          userName \" \"\n", SemanticSpecificationOutcome.Unsupported)]
    [InlineData("          authenticated\n", SemanticSpecificationOutcome.Passed)]
    public async Task should_refuse_an_unusable_user_name_only_when_it_is_explicit(string caller, SemanticSpecificationOutcome outcome)
    {
        var source = StateProtectedModel.Replace("$identity.id", "$identity.userName", StringComparison.Ordinal) +
            $"      specification S\n{Seed}{GivenOwner}        given caller\n{caller}{Members(Ops, string.Empty)}        then denied\n";
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("M"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("m"), "m", "M.play", source);
        var compilation = new SemanticModelCompiler().Compile("M", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value!.Model).Plan!;
        var result = (await new SemanticSpecificationExecutor().Run(plan, SemanticSpecificationSelection.All, new())).Results.Single();
        result.Outcome.ShouldEqual(outcome);
        if (outcome == SemanticSpecificationOutcome.Unsupported) result.Unsupported!.Capability.ShouldEqual(StageExecutionCapability.Authorization);
    }

    // A policy's recorded state comes from the given and appended events, as in the reference runner. The seeded graph supplies none.
    [Theory]
    [InlineData("kari", GivenOwner, "", false, true)]
    [InlineData("ola", GivenOwner, "", false, false)]
    [InlineData("kari", "", "", false, false)]
    [InlineData("ola", GivenOwner, "", true, true)]
    [InlineData("kari", "", "", true, true)]
    [InlineData("kari", GivenOwner, "", true, false)]
    [InlineData("kari", GivenOwnerWithoutNote, "", false, true)]
    [InlineData("kari", "", AppendedOwner, false, true)]
    public void should_decide_a_policy_that_reads_state_as_the_reference_runner_does(string caller, string given, string appended, bool expectDenied, bool passes)
    {
        var then = expectDenied ? "        then denied\n" : "          result\n            person = \"Kari\"\n";
        var (passed, same) = Decide(
            $"{given}        given caller\n          authenticated\n          id \"{caller}\"\n{appended}        then query MembersOf\n          arguments\n            groupId = \"{Ops}\"\n{then}",
            StateProtectedModel);
        passed.ShouldEqual(passes);
        same.ShouldBeTrue();
    }
}
