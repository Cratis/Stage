// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport.when_policies_apply_beyond_commands_and_queries;

// Narrowing removes rows. It does not refuse a caller who is not signed in.
public class and_a_policy_only_narrows_a_query : given.an_exportable_model_with_a_graph_query
{
    Exception? _exception;

    void Because() => _exception = Catch.Exception(() => StageApplicationExport.Export(Request(Model(narrow: "narrow Readers"))));

    [Fact] void should_refuse_the_export() => _exception.ShouldBeOfExactType<StageExportRefused>();
    [Fact] void should_say_that_no_policy_requires_sign_in() => _exception!.Message.ShouldContain("no authentication policy");
}
