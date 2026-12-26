// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport;

public class when_a_command_has_an_implementation_body : given.an_exportable_model
{
    const string WithHandler = """
        policy Member
          require role "Member"
        module People
          feature Registration
            slice StateChange Registering
              command Register
                id Uuid identifier
                name String
                authorize Member
                validate
                  name not empty message "A name is required"
                handler
                  ```csharp
                  if (context.Command.Name != "Ada") throw new System.InvalidOperationException("unknown");
                  return new Registered(context.Command.Name.ToUpperInvariant());
                  ```
                produces Registered
                  for id
              event Registered
                name String
        """;

    StageUnsupportedPart _command = null!;

    void Because() => _command = StageApplicationExport.Export(Request(WithHandler)).UnsupportedParts.Single(part => part.Kind == "command");

    [Fact] void should_name_the_command() => _command.Name.ShouldEqual("Register");
    [Fact] void should_say_the_published_host_may_run_it() => _command.MayRunWhenPublished.ShouldBeTrue();
}
