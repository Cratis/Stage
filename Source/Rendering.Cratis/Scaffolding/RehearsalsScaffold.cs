// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding;

/// <summary>
/// Declares the rehearsals of the model in the application scaffold: Arc registers each rehearsal with the preset it applies on top of
/// production, and the rehearsal values of system settings are bound under <c language="text">rehearsals:&lt;Name&gt;</c>, where Arc's
/// rehearsal configuration reads them and falls back to the production value.
/// </summary>
/// <remarks>
/// Merging a rehearsal's events into production is off for every rehearsal. The model cannot turn it on; the application opts a rehearsal in
/// from its customizations through the generated <c language="csharp">Configure</c> hook. No secret is written: a rehearsal setting read from a
/// secret is named in the README with the configuration its value must become.
/// </remarks>
internal static class RehearsalsScaffold
{
    /// <summary>
    /// The folder of the generated registration.
    /// </summary>
    internal const string Folder = "GeneratedRehearsals";

    /// <summary>
    /// The configuration section the rehearsal values are bound under.
    /// </summary>
    internal const string Section = "rehearsals";

    const string ArcBuilder = "configureArcBuilder: arc => ";
    const string ReadmeMarker = "## Customize\n";

    static readonly JsonSerializerOptions _indented = new() { WriteIndented = true, NewLine = "\n" };

    /// <summary>
    /// Patches the scaffold files that declare the rehearsals; any other artifact, and every artifact of a model without rehearsals, passes through unchanged.
    /// </summary>
    /// <param name="artifact">The scaffold artifact.</param>
    /// <param name="rehearsals">The <see cref="RealizedRehearsals"/>.</param>
    /// <param name="rootNamespace">The root namespace of the application.</param>
    /// <returns>The patched artifact, or the artifact itself.</returns>
    internal static PlannedArtifact Patch(PlannedArtifact artifact, RealizedRehearsals rehearsals, string rootNamespace)
    {
        if (rehearsals.Declarations.IsDefaultOrEmpty) return artifact;
        return artifact.RelativePath switch
        {
            "Program.cs" => Rewrite(artifact, text => Program(text, rootNamespace)),
            "appsettings.json" when Literals(rehearsals).Any() => Rewrite(artifact, text => AppSettings(text, rehearsals)),
            "README.md" => Rewrite(artifact, text => Insert(text, ReadmeMarker, Readme(rehearsals, rootNamespace))),
            _ => artifact
        };
    }

    /// <summary>
    /// Renders the registration that declares every rehearsal on the Arc builder, or nothing for a model without rehearsals.
    /// </summary>
    /// <param name="rehearsals">The <see cref="RealizedRehearsals"/>.</param>
    /// <param name="rootNamespace">The root namespace of the application.</param>
    /// <param name="sources">The semantic owners of the scaffold.</param>
    /// <returns>The generated files.</returns>
    internal static IEnumerable<PlannedArtifact> Render(RealizedRehearsals rehearsals, string rootNamespace, ImmutableArray<SemanticId> sources)
    {
        if (rehearsals.Declarations.IsDefaultOrEmpty) yield break;
        yield return PlannedArtifact.CreateText($"{Folder}/Registration.cs", Registration(rehearsals, rootNamespace), sources);
    }

    static string Registration(RealizedRehearsals rehearsals, string rootNamespace)
    {
        var builder = new CSharpCodeBuilder().Namespace($"{rootNamespace}.{Folder}")
            .Summary("Declares the rehearsals of the Screenplay application and the preset each applies on top of production.")
            .OpenBlock("public static partial class Registration")
            .Summary("Declares every rehearsal of the model on the Arc builder.")
            .Line("/// <param name=\"arc\">The Arc builder.</param>")
            .Line("/// <returns>The same builder.</returns>")
            .OpenBlock("public static global::Cratis.Arc.IArcBuilder Register(global::Cratis.Arc.IArcBuilder arc)");
        foreach (var rehearsal in rehearsals.Declarations)
        {
            var name = CSharpCodeBuilder.StringLiteral(rehearsal.Name);
            builder.Line($"global::Cratis.Arc.Rehearsals.ArcBuilderRehearsalExtensions.WithRehearsal(arc, {name}, rehearsal =>")
                .Line("{");
            if (rehearsal.Description is { Length: > 0 } description)
            {
                builder.Line($"    rehearsal.Description({CSharpCodeBuilder.StringLiteral(description)});");
            }

            if (!rehearsal.Grants.IsDefaultOrEmpty)
            {
                builder.Line($"    rehearsal.Grants({string.Join(", ", rehearsal.Grants.Select(CSharpCodeBuilder.StringLiteral))});");
            }

            if (!rehearsal.Suspends.IsDefaultOrEmpty)
            {
                builder.Line($"    rehearsal.Suspends({string.Join(", ", rehearsal.Suspends.Select(CSharpCodeBuilder.StringLiteral))});");
            }

            builder.Line($"    Configure({name}, rehearsal);")
                .Line("});");
        }

        return builder
            .Line("return arc;")
            .EndBlock()
            .BlankLine()
            .Summary([
                "Lets the application change a rehearsal before it is declared. Merging a rehearsal's events into production is off unless",
                "the application implements this hook and calls <c>rehearsal.Chronicle(chronicle => chronicle.AllowMerge())</c> for it."
            ])
            .Line("/// <param name=\"name\">The name of the rehearsal.</param>")
            .Line("/// <param name=\"rehearsal\">The rehearsal being declared.</param>")
            .Line("static partial void Configure(string name, global::Cratis.Arc.Rehearsals.RehearsalBuilder rehearsal);")
            .EndBlock()
            .ToString();
    }

    // The registration wraps whatever the Arc builder is configured with, so it composes with the other scaffold patches.
    static string Program(string text, string rootNamespace)
    {
        var start = text.IndexOf(ArcBuilder, StringComparison.Ordinal);
        var end = start < 0 ? -1 : text.IndexOf(",\n", start, StringComparison.Ordinal);
        if (end < 0 || text.IndexOf(ArcBuilder, start + ArcBuilder.Length, StringComparison.Ordinal) >= 0)
        {
            throw UnsupportedSemanticRendering.For(nameof(RehearsalsScaffold), $"scaffold marker '{ArcBuilder.Trim()}'");
        }

        var expression = text[(start + ArcBuilder.Length)..end];
        return string.Concat(text.AsSpan(0, start), $"{ArcBuilder}{rootNamespace}.{Folder}.Registration.Register({expression})", text.AsSpan(end));
    }

    static string AppSettings(string text, RealizedRehearsals rehearsals)
    {
        var root = JsonNode.Parse(text)!.AsObject();
        var section = new JsonObject();
        foreach (var rehearsal in Literals(rehearsals).GroupBy(setting => setting.Rehearsal, StringComparer.Ordinal))
        {
            var systems = new JsonObject();
            foreach (var system in rehearsal.GroupBy(setting => setting.System, StringComparer.Ordinal))
            {
                systems[system.Key] = new JsonObject(system.Select(setting => KeyValuePair.Create(setting.Setting, (JsonNode?)JsonValue.Create(setting.Value))));
            }

            section[rehearsal.Key] = new JsonObject { ["systems"] = systems };
        }

        root[Section] = section;
        return root.ToJsonString(_indented);
    }

    static string Readme(RealizedRehearsals rehearsals, string rootNamespace)
    {
        var readme = new StringBuilder()
            .Append("## Rehearsals\n\n")
            .Append("The model declares rehearsals: stages inside this deployment that an authorized caller selects per request with the\n")
            .Append("`x-cratis-rehearsal` header. Without one, a request runs in production. `").Append(Folder).Append("/Registration.cs` declares them\n")
            .Append("through Arc, each with the preset it applies on top of production:\n\n")
            .Append("| Rehearsal | Grants | Suspends |\n")
            .Append("| --- | --- | --- |\n");
        foreach (var rehearsal in rehearsals.Declarations)
        {
            readme.Append("| ").Append(rehearsal.Name)
                .Append(" | ").Append(rehearsal.Grants.IsDefaultOrEmpty ? "-" : string.Join(", ", rehearsal.Grants))
                .Append(" | ").Append(rehearsal.Suspends.IsDefaultOrEmpty ? "-" : string.Join(", ", rehearsal.Suspends))
                .Append(" |\n");
        }

        readme.Append('\n')
            .Append("A setting with a value in a rehearsal is read from `").Append(Section).Append(":<Rehearsal>:systems:<System>:<setting>` and falls back to\n")
            .Append("the production value at `systems:<System>:<setting>`.")
            .Append(Literals(rehearsals).Any() ? " `appsettings.json` holds the literal values the model gives.\n" : "\n");
        var secrets = rehearsals.Settings.Where(setting => setting.Secret is not null).ToArray();
        if (secrets.Length > 0)
        {
            readme.Append("Nothing writes a secret. Supply these from your secret store:\n\n")
                .Append("| Secret | Configuration it must become |\n")
                .Append("| --- | --- |\n");
            foreach (var setting in secrets)
            {
                readme.Append("| ").Append(setting.Secret).Append(" | `").Append(Section).Append(':').Append(setting.Rehearsal).Append(":systems:")
                    .Append(setting.System).Append(':').Append(setting.Setting).Append("` |\n");
            }
        }

        return readme.Append('\n')
            .Append("Merging a rehearsal's events into production is off. To allow it for a rehearsal, implement the hook in `Customizations/`:\n\n")
            .Append("```csharp\n")
            .Append("namespace ").Append(rootNamespace).Append('.').Append(Folder).Append(";\n\n")
            .Append("public static partial class Registration\n")
            .Append("{\n")
            .Append("    static partial void Configure(string name, Cratis.Arc.Rehearsals.RehearsalBuilder rehearsal)\n")
            .Append("    {\n")
            .Append("        if (name == \"").Append(rehearsals.Declarations[0].Name).Append("\") rehearsal.Chronicle(chronicle => chronicle.AllowMerge());\n")
            .Append("    }\n")
            .Append("}\n")
            .Append("```\n\n")
            .ToString();
    }

    static IEnumerable<RealizedRehearsalSetting> Literals(RealizedRehearsals rehearsals) =>
        rehearsals.Settings.IsDefault ? [] : rehearsals.Settings.Where(setting => setting.Value is not null);

    static PlannedArtifact Rewrite(PlannedArtifact artifact, Func<string, string> patch) =>
        PlannedArtifact.CreateText(artifact.RelativePath, patch(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())), artifact.Sources);

    static string Insert(string text, string marker, string insertion)
    {
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0 || text.IndexOf(marker, index + marker.Length, StringComparison.Ordinal) >= 0)
        {
            throw UnsupportedSemanticRendering.For(nameof(RehearsalsScaffold), $"scaffold marker '{marker.Trim()}'");
        }

        return text.Insert(index, insertion);
    }
}
