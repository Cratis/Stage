// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Contracts.Specs;

namespace Cratis.Stage.Rendering.Cratis.for_AgentsSuggestion.given;

public class a_model_with_queries_and_commands : Specification
{
    protected const string SuggestionCode = "STAGE-AGENTS-001";
    protected const string CommandOnly = """
        module Library
          feature Catalog
            slice StateChange AddBook
              command AddBook
                bookId Uuid identifier
                title String
                produces BookAdded
                  for bookId
                  title = title
              event BookAdded
                title String
        """;

    const string Queries = """
            slice StateView Books
              readmodel CatalogEntry
                bookId Uuid key
                title String
              projection CatalogProjection => CatalogEntry
                from BookAdded
                  bookId = $eventSourceId
                  title = title
              query AllBooks => CatalogEntry[]
          feature Members
            slice StateView Readers
              readmodel Reader
                readerId Uuid key
              query Overview => Reader[]
              query RecentBooks => Reader[]
                performer
                  ```csharp
                  return [];
                  ```
            slice StateView Borrowers
              readmodel Borrower
                borrowerId Uuid key
              query Overview => Borrower[]
            slice StateView Directory
              readmodel Member
                memberId Uuid key
              graph MemberDirectory
                node MemberNode
                  memberId Uuid key
              query DirectoryMembers => Member[] graph MemberDirectory
                match member:MemberNode
                return
                  memberId = member.memberId
            feature History
              slice StateView Reading
                readmodel ReadingHistory
                  readingId Uuid key
                query RecentBooks => ReadingHistory[]
        """;

    readonly PlanSelection _selection = new([PlanSelectionEntry.Feature("Library", "Catalog")]);
    readonly CratisPlanOptions _options = new("Library", "Library", "Library");
    string _folder = null!;

    protected LoadedSemanticModel Loaded { get; private set; } = null!;

    protected string SourcePath => Path.Combine(_folder, "library.play");

    protected virtual string Source => CommandOnly + "\n" + Queries;

    protected virtual string Agents => string.Empty;

    async Task Establish()
    {
        _folder = Directory.CreateDirectory(SpecTemporaryRoot.NewPath("stage-agents-suggestion")).FullName;
        await File.WriteAllTextAsync(SourcePath, Source + "\n" + Agents);
        Loaded = await Load();
    }

    protected Task<LoadedSemanticModel> Load() => SemanticModelLoader.LoadFromPathAsync(SourcePath, null, _options.ApplicationName);

    protected CratisPlanResult Plan(LoadedSemanticModel loaded, bool suggest = false) =>
        CratisRendering.PlanFrom(loaded, _selection, suggest ? _options with { SuggestAgents = true } : _options);

    protected static CratisPlanDiagnostic Suggestion(CratisPlanResult result) => result.Diagnostics.Single(diagnostic => diagnostic.Code == SuggestionCode);

    protected static IEnumerable<string> QueryLines(string message) => message.Split('\n').Where(line => line.StartsWith("  query ", StringComparison.Ordinal));

    void Destroy() => SpecTemporaryRoot.Delete(_folder);
}
