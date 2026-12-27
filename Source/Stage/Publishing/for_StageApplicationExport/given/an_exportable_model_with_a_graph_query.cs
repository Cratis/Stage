// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Publishing.for_StageApplicationExport.given;

public class an_exportable_model_with_a_graph_query : an_exportable_model
{
    protected static string Model(string command = "", string graph = "", string narrow = "") => $$"""
        concept PersonId : Uuid
        policy Members
          require role "Member"
        policy Readers
          require role "Reader" or claim "access" matches "reader"
        module Shop
          feature People
            slice StateChange RegisterPerson
              command RegisterPerson
                personId PersonId generated identifier
                name String
                {{command}}
                produces event PersonRegistered
                  name String = name
                returns personId
            slice StateView PeopleList
              graph People
                node Person
                  personId PersonId key
                  name String
              readmodel PersonRow
                personId PersonId key
                name String
              projection BuildPersonRow => PersonRow
                from PersonRegistered
                  personId = $eventSourceId
                  name = name
              query AllPeople => PersonRow[]
                {{narrow}}
              query PeopleInGraph => PersonRow[] graph People
                {{graph}}
                match person:Person
                return
                  personId = person.personId
                  name = person.name
        """;
}
