// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader.given;
using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader;

public class when_loading_a_handler_file_that_cannot_be_read : a_source_with_a_handler_file
{
    [Theory]
    [InlineData("Handlers/ApplyLateFee.cs", "PLAY0432", "'Handlers/ApplyLateFee.cs' is missing")]
    [InlineData("../outside/ApplyLateFee.cs", "PLAY0430", "'../outside/ApplyLateFee.cs'")]
    public async Task should_say_why(string file, string code, string reason)
    {
        await LoadWithHandlerFile(file);
        ShouldFailBecause(code, reason);
    }
}
#endif
