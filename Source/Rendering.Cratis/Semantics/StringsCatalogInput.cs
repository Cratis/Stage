// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using Cratis.Screenplay.Strings;
using Cratis.Screenplay.Syntax;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;
using Cratis.Stage.Rendering.Cratis.Scaffolding;

#pragma warning disable MA0110, SA1202 // The current SDK does not generate implementations for these regex members in this project.
namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Carries validated, canonical locale dictionaries in the immutable render profile.
/// </summary>
internal static class StringsCatalogInput
{
    internal const string Name = "cratis-strings:catalog";
    internal const string Version = "1";
    internal const string RelativePath = "GeneratedStrings.cs";

    static readonly Regex _localePattern = new("^[A-Za-z]{2,8}(?:-[A-Za-z0-9]{2,8})*$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(1000));
    static readonly Regex _keyPattern = new(@"^[A-Za-z_]\w*(?:\.\w+)*$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(1000));

    static Regex LocalePattern() => _localePattern;

    static Regex KeyPattern() => _keyPattern;

    internal static ArtifactRenderInput Create(IReadOnlyDictionary<string, string> files, string? defaultLocale, ApplicationSyntax? application = null)
    {
        if (application?.DefaultLocale is null && !HasExplicitDefault(files, defaultLocale))
        {
            throw Invalid();
        }

        var locales = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        var accumulator = new CatalogAccumulator(locales);
        foreach (var (path, content) in files.OrderBy(_ => _.Key, StringComparer.Ordinal))
        {
            MergeFile(accumulator, path, content);
        }

        if (application is { DefaultLocale: not null })
        {
            defaultLocale = Resolve(application, accumulator.Locales.Keys, defaultLocale);
        }

        if (defaultLocale is null || !accumulator.Locales.ContainsKey(defaultLocale))
        {
            throw Invalid();
        }

        return ArtifactRenderInput.Create(Name, Version, [.. JsonSerializer.SerializeToUtf8Bytes(new Catalog(defaultLocale, accumulator.Locales)
        {
            AliasFiles = FilesWithLocaleAdvice(files.Keys, LocalizationCatalogs.LocaleReplacement),
            LocaleAdvisoryFiles = FilesWithLocaleAdvice(files.Keys, LocalizationCatalogs.NorwegianLocaleSuggestion)
        })]);
    }

    internal static string? Resolve(ApplicationSyntax application, IEnumerable<string> locales, string? defaultLocale)
    {
        var resolution = ModelDefaultLocale.Resolve(application, locales, defaultLocale);
        return resolution.Success ? resolution.Locale : throw new ModelDefaultLocaleRefused([.. resolution.Diagnostics]);
    }

    internal static bool TryRead(ArtifactRenderInput input, out Catalog? catalog)
    {
        catalog = null;
        if (!IsIntact(input))
        {
            return false;
        }

        try
        {
            var serialized = JsonSerializer.Deserialize<DictionaryCatalog>(new UTF8Encoding(false, true).GetString(input.Bytes.AsSpan()));
            if (!IsAdmissible(serialized))
            {
                return false;
            }

            var value = ToCatalog(serialized!);
            if (!input.Bytes.SequenceEqual(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))))
            {
                return false;
            }

            catalog = value;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException or ArgumentException or RegexMatchTimeoutException or InvalidCratisBackendApplicationScaffold)
        {
            return false;
        }
    }

    static string[]? FilesWithLocaleAdvice(IEnumerable<string> paths, Func<string, string?> suggestion)
    {
        var files = paths.Where(path => suggestion(LocaleOf(path)) is not null).Order(StringComparer.Ordinal).ToArray();
        return files.Length == 0 ? null : files;
    }

    static bool IsIntact(ArtifactRenderInput input) =>
        input.Name == Name && input.Version == Version && input.Sha256 == Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(input.Bytes.AsSpan()));

    static bool IsAdmissible(DictionaryCatalog? serialized) =>
        serialized is { Locales: not null } &&
        LocalePattern().IsMatch(serialized.DefaultLocale) &&
        serialized.Locales.ContainsKey(serialized.DefaultLocale) &&
        serialized.Locales.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() == serialized.Locales.Count &&
        serialized.Locales.All(locale => IsAdmissibleLocale(locale.Key, locale.Value)) &&
        IsAdmissibleLocaleFiles(serialized.AliasFiles, serialized.Locales, LocalizationCatalogs.LocaleReplacement) &&
        IsAdmissibleLocaleFiles(serialized.LocaleAdvisoryFiles, serialized.Locales, LocalizationCatalogs.NorwegianLocaleSuggestion);

    static bool IsAdmissibleLocaleFiles(string[]? files, Dictionary<string, Dictionary<string, string>> locales, Func<string, string?> suggestion) =>
        files is null || (files.Length > 0 && files.SequenceEqual(files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)) &&
            files.All(path => path is not null && IsAdmissibleLocaleFile(path, locales, suggestion)));

    static bool IsAdmissibleLocaleFile(string path, Dictionary<string, Dictionary<string, string>> locales, Func<string, string?> suggestion)
    {
        var locale = LocaleOf(path);
        return locales.ContainsKey(locale) && suggestion(locale) is not null;
    }

    static bool IsAdmissibleLocale(string locale, Dictionary<string, string>? entries) =>
        LocalePattern().IsMatch(locale) && entries?.All(entry => IsAdmissibleEntry(entry.Key, entry.Value)) == true;

    static bool IsAdmissibleEntry(string key, string? value) =>
        KeyPattern().IsMatch(key) && value is not null && !HasUnsafeCharacter(value) && StringsFileEntryValid(key, value);

    static bool HasUnsafeCharacter(string value) => value.Any(character => char.IsControl(character) || char.IsSurrogate(character));

    static Catalog ToCatalog(DictionaryCatalog serialized)
    {
        var value = new Catalog(serialized.DefaultLocale, [with(comparer: StringComparer.Ordinal)])
        {
            AliasFiles = serialized.AliasFiles,
            LocaleAdvisoryFiles = serialized.LocaleAdvisoryFiles
        };
        foreach (var (locale, entries) in serialized.Locales)
        {
            value.Locales.Add(locale, new SortedDictionary<string, string>(entries, StringComparer.Ordinal));
        }

        return value;
    }

    static void MergeFile(CatalogAccumulator accumulator, string path, string content)
    {
        var locale = LocaleOf(path);
        if (accumulator.Locales.Keys.Any(existing => string.Equals(existing, locale, StringComparison.OrdinalIgnoreCase) && existing != locale))
        {
            throw Invalid();
        }

        if (!accumulator.Locales.TryGetValue(locale, out var entries))
        {
            entries = [with(comparer: StringComparer.Ordinal)];
            accumulator.Locales.Add(locale, entries);
        }

        try
        {
            foreach (var entry in StringsFile.Parse(content).Entries)
            {
                MergeEntry(accumulator, new(locale, path), entry.Key, entry.Value);
            }
        }
        catch (InvalidStringsLine)
        {
            throw Invalid();
        }
    }

    static void MergeEntry(CatalogAccumulator accumulator, LocaleSource source, string key, string value)
    {
        var entries = accumulator.Locales[source.Locale];
        if (HasUnsafeCharacter(value))
        {
            throw Invalid();
        }

        if (entries.TryGetValue(key, out var existing))
        {
            if (!string.Equals(existing, value, StringComparison.Ordinal))
            {
                throw ConflictingKey(source.Locale, key, accumulator.Origins[(source.Locale, key)], source.Path);
            }

            return;
        }

        entries.Add(key, value);
        accumulator.Origins.Add((source.Locale, key), source.Path);
    }

    internal static string LocaleOf(string path)
    {
        var file = Path.GetFileName(path);
        if (!IsSafeStringsPath(path, file))
        {
            throw Invalid();
        }

        var stem = file[..^".strings".Length];
        var separator = stem.LastIndexOf('.');
        if (separator <= 0 || !LocalePattern().IsMatch(stem[(separator + 1)..]))
        {
            throw Invalid();
        }

        return stem[(separator + 1)..];
    }

    static bool IsSafeStringsPath(string path, string file) =>
        !path.StartsWith('/') &&
        !path.Split('/').Any(_ => _.Length == 0 || _ == "." || _ == "..") &&
        !path.Contains('\\') &&
        !path.Any(char.IsControl) &&
        file.EndsWith(".strings", StringComparison.Ordinal);

    internal static Catalog? From(ArtifactRenderProfile profile) =>
        profile.Inputs.FirstOrDefault(_ => _.Name == Name) is { } input && TryRead(input, out var catalog) ? catalog : null;

    internal static string ConfigureProgram(string source, Catalog catalog, string rootNamespace)
    {
        const string marker = "app.UseCratis();";
        if (source.Split(marker, StringSplitOptions.None).Length != 2)
        {
            throw UnsupportedSemanticRendering.For(nameof(StringsCatalogInput), "Program.cs request localization hook");
        }

        var cultureInfo = SpellProgramType(rootNamespace, "CultureInfo", "System.Globalization");
        var requestCulture = SpellProgramType(rootNamespace, "RequestCulture", "Microsoft.AspNetCore.Localization");
        var options = SpellProgramType(rootNamespace, "RequestLocalizationOptions", "Microsoft.AspNetCore.Builder");
        var additions = new List<string>();
        if (cultureInfo == "CultureInfo")
        {
            additions.Add("using System.Globalization;");
        }

        if (requestCulture == "RequestCulture")
        {
            additions.Add("using Microsoft.AspNetCore.Localization;");
        }

        var localization = LocalizationBlock(catalog, cultureInfo, requestCulture, options);
        return WithUsings(source.Replace(marker, localization + marker, StringComparison.Ordinal), additions);
    }

    internal static string Render(Catalog catalog, string rootNamespace)
    {
        // The scaffold renders this file before the model's declarations are known; the class it declares is enough to
        // decide its spellings, because nothing it names is generated.
        var builder = new CSharpCodeBuilder(GeneratedProjects.Application, [], false).Namespace(rootNamespace).Using("System.Globalization")
            .OpenBlock("public static class GeneratedStrings")
            .Line($"const string DefaultLocale = {CSharpCodeBuilder.StringLiteral(catalog.DefaultLocale)};")
            .Line("static readonly global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.Dictionary<string, string>> Locales = new(global::System.StringComparer.OrdinalIgnoreCase)")
            .Line("{");
        foreach (var (locale, entries) in catalog.Locales)
        {
            builder.Line($"    [{CSharpCodeBuilder.StringLiteral(locale)}] = new global::System.Collections.Generic.Dictionary<string, string>(global::System.StringComparer.Ordinal)")
                .Line("    {");
            foreach (var (key, value) in entries)
            {
                builder.Line($"        [{CSharpCodeBuilder.StringLiteral(key)}] = {CSharpCodeBuilder.StringLiteral(PlainText(value))},");
            }

            builder.Line("    },");
        }

        builder.Line("};").BlankLine()
            .Summary("Resolves a modeled string key for the current UI culture, falling back to the default locale.")
            .Line("public static string Resolve(string reference)")
            .Line("{")
            .Line("    var key = reference[\"$strings.\".Length..];")
            .Line("    for (var culture = global::System.Globalization.CultureInfo.CurrentUICulture; !global::System.String.IsNullOrEmpty(culture.Name); culture = culture.Parent)")
            .Line("    {")
            .Line("        if (Locales.TryGetValue(culture.Name, out var localized) && localized.TryGetValue(key, out var value)) return value;")
            .Line("    }")
            .Line("    return Locales[DefaultLocale][key];")
            .Line("}")
            .EndBlock();
        return builder.ToString();
    }

    static bool HasExplicitDefault(IReadOnlyDictionary<string, string> files, string? defaultLocale) =>
        defaultLocale is not null && LocalePattern().IsMatch(defaultLocale) && files.Count > 0;

    static string PlainText(string value)
    {
        try
        {
            var parts = StringsValue.Parse(value);
            return parts.All(part => part is StringsText) ? string.Concat(parts.Cast<StringsText>().Select(part => part.Text)) : value;
        }
        catch (InvalidStringsValue)
        {
            // Semantic plans diagnose malformed messages. Scaffold-only plans still carry the original value.
            return value;
        }
    }

    static bool StringsFileEntryValid(string key, string value)
    {
        try
        {
            return StringsFile.Parse($"{key} = \"{value}\"").Entries.Count() == 1;
        }
        catch (InvalidStringsLine)
        {
            return false;
        }
    }

    static string WithUsings(string source, IEnumerable<string> additions)
    {
        var directives = source.Split('\n').TakeWhile(line => line.StartsWith("using ", StringComparison.Ordinal) && line.EndsWith(';')).ToList();
        var body = source[directives.Sum(line => line.Length + 1)..];
        if (directives.Count > 0 && body.StartsWith('\n'))
        {
            body = body[1..];
        }

        var imports = string.Join('\n', directives.Concat(additions).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        return imports + "\n\n" + body;
    }

    static string LocalizationBlock(Catalog catalog, string cultureInfo, string requestCulture, string options)
    {
        var supported = string.Join(", ", catalog.Locales.Keys.Select(locale => $"{cultureInfo}.GetCultureInfo({CSharpCodeBuilder.StringLiteral(locale)})"));
        return $"app.UseRequestLocalization(new {options}\n{{\n    DefaultRequestCulture = new {requestCulture}({cultureInfo}.InvariantCulture, {cultureInfo}.GetCultureInfo({CSharpCodeBuilder.StringLiteral(catalog.DefaultLocale)})),\n    SupportedCultures = [{cultureInfo}.InvariantCulture],\n    SupportedUICultures = [{supported}]\n}});\n";
    }

    static string SpellProgramType(string rootNamespace, string name, string scope) => rootNamespace.Split('.')[0] == name ? $"global::{scope}.{name}" : name;

    static InvalidCratisBackendApplicationScaffold Invalid() => new("The strings catalog must contain well-formed .strings files and a declared default locale without conflicting keys.");

    static InvalidCratisBackendApplicationScaffold ConflictingKey(string locale, string key, string first, string second) =>
        new($"The strings key '{key}' for locale '{locale}' has different values in '{first}' and '{second}'. Give it one value, or move it to a single .strings file.");

    internal sealed record Catalog(string DefaultLocale, SortedDictionary<string, SortedDictionary<string, string>> Locales)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string[]? AliasFiles { get; init; }

        /// <summary>
        /// Gets the paths whose locales warrant an advisory without blocking rendering.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string[]? LocaleAdvisoryFiles { get; init; }

        internal bool Contains(string reference) => Locales[DefaultLocale].ContainsKey(reference["$strings.".Length..]);
    }

    sealed class CatalogAccumulator(SortedDictionary<string, SortedDictionary<string, string>> locales)
    {
        internal SortedDictionary<string, SortedDictionary<string, string>> Locales { get; } = locales;

        internal Dictionary<(string Locale, string Key), string> Origins { get; } = [];
    }

    sealed record LocaleSource(string Locale, string Path);

    sealed record DictionaryCatalog(string DefaultLocale, Dictionary<string, Dictionary<string, string>> Locales, string[]? AliasFiles, string[]? LocaleAdvisoryFiles);
}
