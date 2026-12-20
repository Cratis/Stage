// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Strings;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Rendering.Model;
using Cratis.Stage.Rendering.Cratis.Naming;

#pragma warning disable MA0110 // The current SDK does not generate implementations for regex members in this project.
namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders the model's <c language="csharp">$strings</c> as the catalogs Arc's localization reads: English
/// beside each slice, the shared keys in a shell catalog, the other locales as translations, and the language policy.
/// </summary>
/// <remarks>
/// Message IDs derive from the model's keys alone, so moving a <c language="csharp">.play</c> or
/// <c language="csharp">.strings</c> file never changes one. Values are copied unchanged.
/// </remarks>
internal static class LocalizationCatalogs
{
    /// <summary>
    /// The planned path of the language policy.
    /// </summary>
    internal const string PolicyPath = "localization.json";

    /// <summary>
    /// The planned path of the catalog holding every key that no single slice owns.
    /// </summary>
    internal const string ShellPath = "Shell/messages.en.json";

    /// <summary>
    /// The file name of an English catalog.
    /// </summary>
    internal const string CatalogFileName = "messages.en.json";

    /// <summary>
    /// Reported when the model uses strings without English strings.
    /// </summary>
    internal const string MissingEnglish = "STAGE-ESM-082";

    /// <summary>
    /// Reported when two keys map to one message ID.
    /// </summary>
    internal const string Collision = "STAGE-ESM-083";

    /// <summary>
    /// Reported when the first segment of a key cannot name a catalog.
    /// </summary>
    internal const string UnusableNamespace = "STAGE-ESM-084";

    /// <summary>
    /// Reported when a value is not a message Arc can format.
    /// </summary>
    internal const string InvalidValue = "STAGE-ESM-085";

    /// <summary>
    /// Reported when a translation does not have the placeholders of the English message.
    /// </summary>
    internal const string PlaceholderMismatch = "STAGE-ESM-086";

    /// <summary>
    /// Reported when multiple catalogs would share a filename on a case-insensitive file system.
    /// </summary>
    internal const string PathCollision = "STAGE-ESM-087";

    /// <summary>
    /// Reported when a locale tag uses a recognized legacy spelling rather than its canonical replacement.
    /// </summary>
    internal const string DeprecatedLocale = "STAGE-ESM-088";

    /// <summary>
    /// Reported when a locale is not a language tag Arc's localization accepts, or is a language it already has under another spelling.
    /// </summary>
    internal const string InvalidLocale = "STAGE-ESM-089";

    /// <summary>
    /// Reported when a localized validation message uses a placeholder without an argument.
    /// </summary>
    internal const string ValidationPlaceholder = "STAGE-ESM-090";

    /// <summary>
    /// Reported when a locale tag does not match the Norwegian Bokmål platform packs.
    /// </summary>
    internal const string NorwegianLocale = "STAGE-ESM-091";

    const string SourceLocale = "en";
    const string CommonNamespace = "common";
    const string ReservedNamespace = "overrides";
    const string ReferencePrefix = "$strings.";
    const string SceneStringsKey = "stringsKey";

    // Common Intl aliases and the legacy tag spellings with modern equivalents that Stage recognizes.
    static readonly FrozenDictionary<string, string> _tagAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["art-lojban"] = "jbo",
        ["en-gb-oed"] = "en-GB-oxendict",
        ["no-bok"] = "nb",
        ["no-nyn"] = "nn",
        ["zh-guoyu"] = "zh",
        ["zh-hakka"] = "hak",
        ["zh-min-nan"] = "nan",
        ["zh-xiang"] = "hsn"
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    static readonly FrozenDictionary<string, string> _languageAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["iw"] = "he",
        ["in"] = "id",
        ["ji"] = "yi",
        ["jw"] = "jv",
        ["mo"] = "ro",
        ["sh"] = "sr-Latn",
        ["tl"] = "fil",
        ["cmn"] = "zh"
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    static readonly FrozenDictionary<string, string> _regionAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["UK"] = "GB",
        ["YU"] = "RS",
        ["DD"] = "DE",
        ["ZR"] = "CD",
        ["BU"] = "MM",
        ["TP"] = "TL"
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    static readonly FrozenSet<string> _admissionErrors = new[]
    {
        MissingEnglish, Collision, UnusableNamespace, InvalidValue, PlaceholderMismatch, PathCollision, DeprecatedLocale, InvalidLocale, ValidationPlaceholder
    }.ToFrozenSet(StringComparer.Ordinal);

    static readonly Regex _reference = new(@"\A\$strings\.(?<key>[A-Za-z_]\w*(?:\.\w+)*)\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(1000));

    // The language tags Arc's localization tooling accepts: a language, then an optional script, region and variants.
    // It canonicalizes with Intl.getCanonicalLocales, which refuses anything else; extensions never reach here.
    static readonly Regex _languageTag = new(@"\A(?:[a-z]{2,3}|[a-z]{5,8})(?:-[a-z]{4})?(?:-(?:[a-z]{2}|[0-9]{3}))?(?<variant>-(?:[a-z0-9]{5,8}|[0-9][a-z0-9]{3}))*\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(1000));
    static readonly JsonSerializerOptions _scan = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, IncludeFields = false };
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SemanticApplicationContext, Dictionary<string, SemanticId>> _owners = [];
    static readonly JsonWriterOptions _written = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, NewLine = "\n" };

    /// <summary>
    /// Gets the message ID of a strings key.
    /// </summary>
    /// <param name="key">The dotted strings key.</param>
    /// <returns>The message ID.</returns>
    internal static string Id(string key) => key.Contains('.') ? $"app.{key}" : $"app.{CommonNamespace}.{key}";

    /// <summary>
    /// Gets the catalog namespace of a strings key.
    /// </summary>
    /// <param name="key">The dotted strings key.</param>
    /// <returns>The first segment, or the common namespace for a single-segment key.</returns>
    internal static string Namespace(string key) => key.IndexOf('.') is var dot and >= 0 ? key[..dot] : CommonNamespace;

    /// <summary>
    /// Writes a language tag the way BCP 47 recommends, which is the directory name Arc requires.
    /// </summary>
    /// <param name="locale">The locale as the model wrote it.</param>
    /// <returns>The tag with a lowercase language, title-case script and uppercase region.</returns>
    internal static string CanonicalTag(string locale)
    {
        var subtags = locale.Split('-');
        var extension = false;
        for (var index = 0; index < subtags.Length; index++)
        {
            var subtag = subtags[index].ToLowerInvariant();
            if (index > 0 && !extension)
            {
                extension = subtag.Length == 1;
                if (subtag.Length == 4 && subtag.All(char.IsAsciiLetter)) subtag = char.ToUpperInvariant(subtag[0]) + subtag[1..];
                else if (subtag.Length == 2) subtag = subtag.ToUpperInvariant();
            }
            subtags[index] = subtag;
        }
        return string.Join('-', subtags);
    }

    /// <summary>
    /// Gets the tag Arc's localization knows a locale by, which is what <c language="javascript">Intl.getCanonicalLocales</c> gives.
    /// </summary>
    /// <param name="locale">The locale as the model wrote it.</param>
    /// <returns>The tag with legacy spellings replaced, a three-letter language shortened and BCP 47 casing.</returns>
    internal static string LanguageIdentity(string locale)
    {
        var tag = LocaleReplacement(locale) ?? CanonicalTag(locale);
        var language = tag.Split('-')[0];
        return ThreeLetterLanguages.TwoLetter(language) is { } shortened ? shortened + tag[language.Length..] : tag;
    }

    /// <summary>Gets the replacement for a recognized legacy locale, or null when the tag only needs casing.</summary>
    /// <param name="locale">The locale from the strings input.</param>
    /// <returns>The canonical replacement, if known.</returns>
    internal static string? LocaleReplacement(string locale)
    {
        if (_tagAliases.TryGetValue(locale, out var tag)) return tag;

        var subtags = locale.Split('-');
        var regionIndex = RegionIndex(subtags);
        var region = regionIndex < subtags.Length ? RegionReplacement(subtags[0], subtags[regionIndex]) : null;
        var language = LanguageReplacement(subtags[0], hasScript: regionIndex == 2);
        if (language is null && region is null) return null;

        if (language is not null) subtags[0] = language;
        if (region is not null) subtags[regionIndex] = region;
        return CanonicalTag(string.Join('-', subtags));
    }

    /// <summary>Suggests the Norwegian Bokmål tag that matches the platform packs.</summary>
    /// <param name="locale">The locale from the strings input.</param>
    /// <returns>The recommended locale, if different.</returns>
    internal static string? NorwegianLocaleSuggestion(string locale) => locale.ToLowerInvariant() switch
    {
        "no" => "nb",
        "no-no" => "nb-NO",
        _ => null
    };

    /// <summary>Determines whether a catalog admission diagnostic prevents every artifact from being planned.</summary>
    /// <param name="diagnostic">The diagnostic to check.</param>
    /// <returns>Whether the error is an application-wide localization refusal.</returns>
    internal static bool BlocksRender(ArtifactRenderDiagnostic diagnostic) =>
        diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error &&
        _admissionErrors.Contains(diagnostic.Code);

    /// <summary>
    /// Checks whether the model's strings can be rendered as catalogs and reports locale recommendations.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="diagnostics">The catalog diagnostics.</param>
    internal static void Validate(SemanticApplicationContext context, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var application = context.Application.Id;
        ValidateLocales(context.Strings, application, diagnostics);
        WarnAboutNorwegianLocales(context.Strings, application, diagnostics);
        var placeholders = Placeholders(context.Strings, application, diagnostics);
        RequireEnglish(context.Strings, References(context.Application), application, diagnostics);
        if (English(context.Strings) is not { } english) return;

        var keys = context.Strings!.Locales.Values.SelectMany(locale => locale.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        foreach (var colliding in keys.GroupBy(Id, StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            diagnostics.Add(Error(Collision, $"The strings keys {Quoted(colliding)} both map to the message ID '{colliding.Key}'. Rename one of them.", application));
        }

        foreach (var named in keys.GroupBy(Namespace, StringComparer.Ordinal).Where(group => !Usable(group.Key)))
        {
            var reason = WellFormed(named.Key)
                ? $"'{ReservedNamespace}' is reserved for overrides of platform messages"
                : "a namespace has only the letters A to Z, digits and '_'";
            diagnostics.Add(Error(UnusableNamespace, $"The strings keys {Quoted(named)} begin with '{named.Key}', which cannot name a catalog: {reason}. Rename the first segment.", application));
        }

        ComparePlaceholders(context.Strings, placeholders, application, diagnostics);
        foreach (var colliding in CatalogPaths(context, english).GroupBy(path => path, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            diagnostics.Add(Error(PathCollision, $"The localization catalog paths {Quoted(colliding.Order(StringComparer.Ordinal))} collide on a case-insensitive file system. Rename the conflicting catalog namespace or slice.", application));
        }
    }

    /// <summary>
    /// Refuses screens that use a string English does not define.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="screens">The JSON of every screen the plan carries: the composed Scene, or the fragments of a plan without one.</param>
    /// <param name="diagnostics">The blocking diagnostics.</param>
    /// <remarks>
    /// The semantic model carries no screen, so <see cref="Validate"/> never sees one. The Scene is composed after the
    /// model is admitted, and its references are held to the same rule before any artifact is planned.
    /// </remarks>
    internal static void ValidateScreens(SemanticApplicationContext context, IEnumerable<string> screens, List<ArtifactRenderDiagnostic> diagnostics)
    {
        // A key the model also uses, and a model without English strings, are already reported by Validate.
        var model = References(context.Application).ToHashSet(StringComparer.Ordinal);
        if (model.Count > 0 && English(context.Strings) is null) return;
        var used = screens.SelectMany(screen => ReferencesIn(JsonSerializer.Deserialize<JsonElement>(screen), screen: true)).Where(key => !model.Contains(key));
        RequireEnglish(context.Strings, used, context.Application.Id, diagnostics);
    }

    /// <summary>
    /// Renders the English catalog of one slice, holding the keys only that slice uses.
    /// </summary>
    /// <param name="located">The slice.</param>
    /// <param name="context">The semantic application.</param>
    /// <returns>The catalog, or nothing when the slice owns no key.</returns>
    internal static IEnumerable<PlannedArtifact> RenderSlice(LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        if (English(context.Strings) is not { } english) yield break;
        var owned = Owners(context, english).Where(owner => owner.Value == located.Slice.Id).Select(owner => owner.Key).ToArray();
        if (owned.Length == 0) yield break;
        yield return PlannedArtifact.CreateText(SliceCatalogPath(located.Path), Catalog(owned.Select(key => (key, english[key]))), [located.Slice.Id]);
    }

    /// <summary>Gets the English catalog paths in scope even when those catalogs no longer have any entries.</summary>
    /// <param name="request">The render request including its placement inputs.</param>
    /// <returns>Paths relative to the publication destination.</returns>
    internal static ImmutableArray<string> ScopedSourcePaths(ArtifactRenderRequest request)
    {
        var service = ServiceLayout.Folder(request.Profile);
        var domain = DomainPlacementInput.From(request.Profile);
        return [.. RenderScopeSelection.Select(request).Select(located => service + SliceCatalogPath(domain.Concat(located.Path)))];
    }

    /// <summary>
    /// Renders what the application owns: the shell catalog, the translations and the language policy.
    /// </summary>
    /// <param name="context">The semantic application.</param>
    /// <returns>The application's localization artifacts.</returns>
    internal static IEnumerable<PlannedArtifact> RenderApplication(SemanticApplicationContext context)
    {
        if (English(context.Strings) is not { } english) yield break;
        var strings = context.Strings!;
        ImmutableArray<SemanticId> sources = [context.Application.Id];

        var owners = Owners(context, english);
        var shared = english.Keys.Where(key => !owners.ContainsKey(key)).ToArray();
        if (shared.Length > 0)
        {
            yield return PlannedArtifact.CreateText(ShellPath, Catalog(shared.Select(key => (key, english[key]))), sources);
        }

        foreach (var (path, translated) in TranslationCatalogs(strings, english))
        {
            yield return PlannedArtifact.CreateText(path, Catalog(translated.Select(value => (value.Key, value.Value))), sources);
        }

        yield return PlannedArtifact.CreateText(PolicyPath, Policy(strings), sources);
    }

    static IEnumerable<string> CatalogPaths(SemanticApplicationContext context, SortedDictionary<string, string> english)
    {
        var owners = Owners(context, english);
        foreach (var owner in owners.Values.Distinct())
        {
            yield return SliceCatalogPath(context.Slice(owner).Path);
        }

        if (english.Count > owners.Count) yield return ShellPath;
        foreach (var (path, _) in TranslationCatalogs(context.Strings!, english)) yield return path;
        yield return PolicyPath;
    }

    static string SliceCatalogPath(IEnumerable<string> path) => string.Join('/', SliceNaming.FolderPath(path).Append(CatalogFileName));

    // Intl refuses a repeated variant and writes variants in alphabetical order; Arc requires the written tag to be that form.
    static bool IsLanguageTag(string locale)
    {
        if (_languageTag.Match(locale) is not { Success: true } match) return false;
        var variants = match.Groups["variant"].Captures.Select(capture => capture.Value.ToLowerInvariant()).ToArray();
        return variants.Distinct(StringComparer.Ordinal).SequenceEqual(variants.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    static int RegionIndex(string[] subtags) => subtags.Length > 1 && IsScript(subtags[1]) ? 2 : 1;

    static bool IsScript(string subtag) => subtag.Length == 4 && subtag.All(char.IsAsciiLetter);

    static string? LanguageReplacement(string language, bool hasScript)
    {
        var replacement = _languageAliases.GetValueOrDefault(language);
        return replacement == "sr-Latn" && hasScript ? "sr" : replacement;
    }

    static string? RegionReplacement(string language, string region)
    {
        if (_regionAliases.TryGetValue(region, out var replacement)) return replacement;

        // Intl chooses among the Soviet Union's successor regions using the language and script.
        // Only recommend RU for the verified Russian spelling, not for every SU tag.
        return string.Equals(language, "ru", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(region, "SU", StringComparison.OrdinalIgnoreCase) ? "RU" : null;
    }

    static IEnumerable<(string Path, IGrouping<string, KeyValuePair<string, string>> Entries)> TranslationCatalogs(
        StringsCatalogInput.Catalog strings, SortedDictionary<string, string> english)
    {
        foreach (var (locale, values) in strings.Locales.Where(locale => !IsEnglish(locale.Key)))
        {
            // A key English does not define has no source message; Arc rejects it as an unknown ID.
            foreach (var translated in values.Where(value => english.ContainsKey(value.Key)).GroupBy(value => Namespace(value.Key), StringComparer.Ordinal))
            {
                yield return ($"locales/{CanonicalTag(locale)}/{translated.Key}.json", translated);
            }
        }
    }

    static void ValidateLocales(StringsCatalogInput.Catalog? strings, SemanticId application, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (strings is null) return;
        var files = (strings.AliasFiles ?? []).ToLookup(StringsCatalogInput.LocaleOf, StringComparer.Ordinal);
        foreach (var locale in strings.Locales.Keys)
        {
            if (LocaleReplacement(locale) is not { } replacement)
            {
                if (!IsLanguageTag(locale))
                {
                    diagnostics.Add(Error(InvalidLocale, $"The locale '{locale}' of '<name>.{locale}.strings' is not a language tag Arc's localization accepts. A tag is a language, then an optional script, region and variants in alphabetical order, such as 'en', 'nb-NO' or 'sr-Latn-RS'.", application));
                }
                continue;
            }

            var origins = files[locale].DefaultIfEmpty($"<name>.{locale}.strings");
            diagnostics.Add(Error(DeprecatedLocale, $"The locale tag '{locale}' in {Quoted(origins)} is deprecated. Use '{replacement}' instead.", application));
        }

        // Arc's loader canonicalizes every tag and refuses a language it then meets twice, such as 'en' and 'eng'.
        foreach (var same in strings.Locales.Keys.GroupBy(LanguageIdentity, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            diagnostics.Add(Error(InvalidLocale, $"The locales {Quoted(same.Order(StringComparer.Ordinal))} are spellings of one language, '{same.Key}', and Arc's localization accepts a language once. Keep one '<name>.<locale>.strings' spelling and move the strings of the others into it.", application));
        }
    }

    static void WarnAboutNorwegianLocales(StringsCatalogInput.Catalog? strings, SemanticId application, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (strings is null) return;
        var files = (strings.LocaleAdvisoryFiles ?? []).ToLookup(StringsCatalogInput.LocaleOf, StringComparer.Ordinal);
        foreach (var locale in strings.Locales.Keys)
        {
            if (NorwegianLocaleSuggestion(locale) is not { } suggestion) continue;
            var origins = files[locale].DefaultIfEmpty($"<name>.{locale}.strings");
            diagnostics.Add(new(NorwegianLocale, ArtifactRenderDiagnosticSeverity.Warning, $"The locale tag '{locale}' in {Quoted(origins)} does not match the Norwegian Bokmål platform packs. Use '{suggestion}' instead.", application));
        }
    }

    // The arguments of every value that parses; a value that does not is reported with where it stops parsing.
    static Dictionary<(string Locale, string Key), MessageArguments> Placeholders(StringsCatalogInput.Catalog? strings, SemanticId application, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var placeholders = new Dictionary<(string Locale, string Key), MessageArguments>();
        foreach (var (locale, values) in strings?.Locales ?? [])
        {
            foreach (var (key, value) in values)
            {
                try
                {
                    var parts = StringsValue.Parse(value);
                    placeholders[(locale, key)] = new(
                        StringsValue.GetPlaceholderNames(parts),
                        ArgumentKinds(parts).ToLookup(argument => argument.Name, argument => argument.Kind, StringComparer.Ordinal));
                }
                catch (InvalidStringsValue invalid)
                {
                    diagnostics.Add(Error(InvalidValue, $"The strings key '{key}' in locale '{locale}' is not a message Arc can format (position {invalid.Position}). {invalid.Message}", application));
                }
            }
        }
        return placeholders;
    }

    static IEnumerable<(string Name, StringsChoiceKind? Kind)> ArgumentKinds(IReadOnlyList<StringsPart> parts)
    {
        var pending = new Stack<StringsPart>(parts);
        while (pending.TryPop(out var part))
        {
            switch (part)
            {
                case StringsPlaceholder placeholder:
                    yield return (placeholder.Name, null);
                    break;
                case StringsChoice choice:
                    yield return (choice.Name, choice.Kind);
                    foreach (var branchPart in choice.Branches.Values.SelectMany(branch => branch))
                    {
                        pending.Push(branchPart);
                    }
                    break;
            }
        }
    }

    static void ComparePlaceholders(StringsCatalogInput.Catalog strings, Dictionary<(string Locale, string Key), MessageArguments> placeholders, SemanticId application, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var english = strings.Locales.Keys.First(IsEnglish);
        foreach (var ((locale, key), translated) in placeholders.Where(entry => !IsEnglish(entry.Key.Locale)).OrderBy(entry => entry.Key.Key, StringComparer.Ordinal).ThenBy(entry => entry.Key.Locale, StringComparer.Ordinal))
        {
            if (!placeholders.TryGetValue((english, key), out var source)) continue;
            foreach (var missing in source.Names.Except(translated.Names).Order(StringComparer.Ordinal))
            {
                diagnostics.Add(Error(PlaceholderMismatch, $"The strings key '{key}' in locale '{locale}' is missing the placeholder '{{{missing}}}' that the English message has. A translation uses exactly the placeholders of the English message.", application));
            }
            foreach (var unknown in translated.Names.Except(source.Names).Order(StringComparer.Ordinal))
            {
                diagnostics.Add(Error(PlaceholderMismatch, $"The strings key '{key}' in locale '{locale}' has the placeholder '{{{unknown}}}' that the English message does not have. A translation uses exactly the placeholders of the English message.", application));
            }
            foreach (var (name, expected, actual) in ChangedArgumentKinds(source, translated))
            {
                diagnostics.Add(Error(PlaceholderMismatch, $"The strings key '{key}' in locale '{locale}' uses argument '{{{name}}}' as {actual}, but the English message uses it as {expected}. A translation uses the same argument kinds as the English message.", application));
            }
        }
    }

    static IEnumerable<(string Name, string Expected, string Actual)> ChangedArgumentKinds(MessageArguments source, MessageArguments translated)
    {
        foreach (var name in source.Names.Intersect(translated.Names).Order(StringComparer.Ordinal))
        {
            var expected = source.Kinds[name].ToHashSet();
            var actual = translated.Kinds[name];
            if (!expected.SetEquals(actual)) yield return (name, KindNames(expected), KindNames(actual));
        }
    }

    static string KindNames(IEnumerable<StringsChoiceKind?> kinds) =>
        Quoted(kinds.Distinct().Select(kind => kind?.ToString().ToLowerInvariant() ?? "simple").Order(StringComparer.Ordinal));

    // English is the source Arc falls back to: a key only another locale defines would be shown as written.
    static void RequireEnglish(StringsCatalogInput.Catalog? strings, IEnumerable<string> references, SemanticId application, List<ArtifactRenderDiagnostic> diagnostics)
    {
        if (English(strings) is not { } english)
        {
            if (references.FirstOrDefault() is { } used)
            {
                diagnostics.Add(Error(MissingEnglish, $"The model uses '{ReferencePrefix}{used}' but has no English strings. Add a '<name>.{SourceLocale}.strings' file that defines every key the model uses; English is the source the other locales translate.", application));
            }
            return;
        }

        foreach (var untranslated in references.Distinct(StringComparer.Ordinal).Where(key => !english.ContainsKey(key)).Order(StringComparer.Ordinal))
        {
            var defining = strings!.Locales.Where(locale => locale.Value.ContainsKey(untranslated)).Select(locale => locale.Key).ToArray();
            if (defining.Length == 0) continue;
            diagnostics.Add(Error(MissingEnglish, $"The model uses '{ReferencePrefix}{untranslated}', which {Quoted(defining)} defines but English does not. Add '{untranslated}' to a '<name>.{SourceLocale}.strings' file; English is the source the other locales translate.", application));
        }
    }

    static SortedDictionary<string, string>? English(StringsCatalogInput.Catalog? strings) =>
        strings?.Locales.FirstOrDefault(locale => IsEnglish(locale.Key)).Value;

    static bool IsEnglish(string locale) => string.Equals(locale, SourceLocale, StringComparison.OrdinalIgnoreCase);

    static bool Usable(string @namespace) =>
        WellFormed(@namespace) && !string.Equals(@namespace, ReservedNamespace, StringComparison.OrdinalIgnoreCase);

    static bool WellFormed(string @namespace) => @namespace.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    // The one slice using each key. A key used by several slices, by the application itself or by nothing has no owner.
    static Dictionary<string, SemanticId> Owners(SemanticApplicationContext context, SortedDictionary<string, string> english) =>
        _owners.GetValue(context, _ =>
        {
            var everywhere = Occurrences(context.Application);
            var users = new Dictionary<string, List<(SemanticId Slice, int Count)>>(StringComparer.Ordinal);
            foreach (var located in context.AllSlices)
            {
                foreach (var (key, count) in Occurrences(located.Slice).Where(used => english.ContainsKey(used.Key)))
                {
                    if (!users.TryGetValue(key, out var slices)) users[key] = slices = [];
                    slices.Add((located.Slice.Id, count));
                }
            }

            return users
                .Where(user => user.Value.Count == 1 && everywhere.GetValueOrDefault(user.Key) == user.Value[0].Count)
                .ToDictionary(user => user.Key, user => user.Value[0].Slice, StringComparer.Ordinal);
        });

    static Dictionary<string, int> Occurrences(object model) =>
        References(model).GroupBy(key => key, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

    // Every reference anywhere in a part of the model, one entry per occurrence. The model is scanned as data rather
    // than member by member, so a construct that gains a localizable text is covered without a change here.
    static IEnumerable<string> References(object model) => ReferencesIn(JsonSerializer.SerializeToElement(model, model.GetType(), _scan));

    // A screen also names a key on its own, as the 'stringsKey' of a message an action shows.
    static IEnumerable<string> ReferencesIn(JsonElement value, bool screen = false) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().SelectMany(property =>
            screen && property.NameEquals(SceneStringsKey) && property.Value.ValueKind == JsonValueKind.String ? [property.Value.GetString()!] : ReferencesIn(property.Value, screen)),
        JsonValueKind.Array => value.EnumerateArray().SelectMany(item => ReferencesIn(item, screen)),
        JsonValueKind.String when _reference.Match(value.GetString()!) is { Success: true } match => [match.Groups["key"].Value],
        _ => []
    };

    static string Catalog(IEnumerable<(string Key, string Value)> entries)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, _written))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in entries.OrderBy(entry => Id(entry.Key), StringComparer.Ordinal))
            {
                writer.WriteString(Id(key), value);
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    static string Policy(StringsCatalogInput.Catalog strings)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, _written))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("languages");
            foreach (var language in strings.Locales.Keys.Select(CanonicalTag).Order(StringComparer.Ordinal))
            {
                writer.WriteStringValue(language);
            }
            writer.WriteEndArray();
            writer.WriteString("default", CanonicalTag(strings.DefaultLocale));
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    static string Quoted(IEnumerable<string> values) => string.Join(" and ", values.Select(value => $"'{value}'"));

    static ArtifactRenderDiagnostic Error(string code, string message, SemanticId artifact) =>
        new(code, ArtifactRenderDiagnosticSeverity.Error, message, artifact);

    sealed record MessageArguments(IReadOnlySet<string> Names, ILookup<string, StringsChoiceKind?> Kinds);
}
