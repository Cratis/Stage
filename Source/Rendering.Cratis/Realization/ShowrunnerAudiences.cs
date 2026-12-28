// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Realization;

/// <summary>
/// Emits the Showrunner option defaults and startup checks used by rendered applications.
/// </summary>
internal static class ShowrunnerAudiences
{
    internal const string ProductAudienceKey = "Showrunner:ProductAudience";

    const string OperatorAudienceKey = "Showrunner:OperatorAudience";
    const string ProductKey = "Showrunner:Product";
    const string Logging = "global::Microsoft.Extensions.Logging";
    const string BoxOfficeOptions = "global::Cratis.Showrunner.BoxOffice.BoxOfficeOptions";
    const string GuestListOptions = "global::Cratis.Showrunner.GuestList.GuestListOptions";
    const string GuestListProduct = "global::Cratis.Showrunner.GuestList.Contracts.Audiences.Product";
    const string IsDevelopment = "global::Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsDevelopment(builder.Environment)";

    // Apply defaults after the application's Configure actions, then let options validation check the final value at startup.
    internal static IEnumerable<string> BoxOfficeDefaults(string applicationName) => Defaults(
        "builder.Services",
        BoxOfficeOptions,
        [$"options.ProductAudience ??= builder.Configuration[\"{ProductAudienceKey}\"] ?? ({IsDevelopment} ? {DefaultProduct(applicationName)} : null);"],
        $".Validate(options => !string.IsNullOrWhiteSpace(options.ProductAudience), \"Set {ProductAudienceKey} (Showrunner__ProductAudience) to the audience the operator addresses to this product.\");");

    internal static CSharpCodeBuilder AppendGuestListDefaults(CSharpCodeBuilder builder, string applicationName)
    {
        foreach (var line in GuestListDefaults(applicationName))
        {
            builder.Line(line);
        }

        return builder;
    }

    static IEnumerable<string> GuestListDefaults(string applicationName) => Defaults(
        "services",
        GuestListOptions,
        [
            $"if (options.Product == {GuestListProduct}.NotSet)",
            "{",
            $"var product = builder.Configuration[\"{ProductKey}\"];",
            $"options.Product = product ?? {DefaultProduct(applicationName)};",
            $"if (product is null && !{IsDevelopment})",
            "    {",
            $"    {Warn($"Set {ProductKey} (Showrunner__Product) to the product ID the operator uses. GuestList is using the application name.")}",
            "    }",
            "}"
        ],
        ";");

    static IEnumerable<string> Defaults(string services, string options, string[] productDefaults, string validation) =>
        [
            $"global::Microsoft.Extensions.DependencyInjection.OptionsServiceCollectionExtensions.AddOptions<{options}>({services})",
            $"    .PostConfigure<{Logging}.ILogger<{options}>>((options, logger) =>",
            "    {",
            .. productDefaults.Select(line => $"        {line}"),
            "        if (options.OperatorAudience is null)",
            "        {",
            $"            var audience = builder.Configuration[\"{OperatorAudienceKey}\"];",
            "            options.OperatorAudience = audience ?? \"direct\";",
            "            if (audience is null && !global::System.Linq.Enumerable.SequenceEqual(options.OperatorStores, new global::Cratis.Chronicle.EventStoreName[] { \"Direct\" }))",
            "            {",
            $"                {Warn($"Set {OperatorAudienceKey} (Showrunner__OperatorAudience) to the audience your operator subscribes to. Showrunner is using 'direct' with non-default operator stores.")}",
            "            }",
            "        }",
            $"    }}){validation}"
        ];

    static string DefaultProduct(string applicationName) =>
        CSharpCodeBuilder.StringLiteral(string.Concat(applicationName.Where(char.IsLetterOrDigit)).ToLowerInvariant());

    static string Warn(string message) =>
        $"{Logging}.LoggerMessage.Define({Logging}.LogLevel.Warning, default, {CSharpCodeBuilder.StringLiteral(message)})(logger, null);";
}
