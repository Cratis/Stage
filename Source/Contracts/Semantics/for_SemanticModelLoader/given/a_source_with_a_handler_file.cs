// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader.given;

public class a_source_with_a_handler_file : a_source_tree
{
    protected Exception _exception = null!;

    protected async Task LoadWithHandlerFile(string file)
    {
        var path = Path.Combine(_root, "Billing.play");
        await File.WriteAllTextAsync(path, $"""
            module Billing
              feature Fees
                slice StateChange ApplyLateFee
                  command ApplyLateFee
                    invoiceId String identifier
                    days Int
                    handler
                      file {file}
                    produces LateFeeApplied
                      for invoiceId
                  event LateFeeApplied
                    amount Int
            """);
        _result = await SemanticModelLoader.LoadAsync(_root, ["Billing.play"], null, "Billing");
        _exception = await Catch.Exception(async () => await SemanticModelLoader.LoadFromPathAsync(path));
    }

    protected void ShouldFailBecause(string code, string reason)
    {
        _result.Loaded.ShouldBeNull();
        _result.Errors.ShouldContain(diagnostic => diagnostic.Code == "STAGE-PLAN-003");
        var error = _result.Errors.Single(diagnostic => diagnostic.Code == code);
        error.Message.ShouldContain(reason);
        error.Source!.ShouldContain("Billing.play(");
        _exception.ShouldBeOfExactType<InvalidSemanticModel>();
        _exception.Message.ShouldContain(error.Message);
    }
}
#endif
