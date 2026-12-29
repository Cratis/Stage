// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.CodeGeneration;

/// <summary>
/// Suppresses Arc's limit on handler and query parameters (ARC0036) for the generated members that exceed it.
/// </summary>
/// <remarks>
/// The model decides how many values a member takes, so its author cannot split the generated signature. Only the member
/// is exempt: the rule stays on for the rest of the application, including the code people write in it.
/// </remarks>
internal static class WideSignature
{
    const int MaximumParameters = 6;

    /// <summary>Suppresses the limit for the member that follows when it exceeds the limit.</summary>
    /// <param name="builder">The output source builder.</param>
    /// <param name="parameters">The declared parameters of the member.</param>
    /// <returns>The builder, for chaining.</returns>
    internal static CSharpCodeBuilder BeginMember(this CSharpCodeBuilder builder, IEnumerable<string> parameters) =>
        Exceeds(parameters) ? builder.Line("#pragma warning disable ARC0036 // The model decides how many values this member takes.") : builder;

    /// <summary>Restores the limit after a member started with the same parameters.</summary>
    /// <param name="builder">The output source builder.</param>
    /// <param name="parameters">The declared parameters of the member.</param>
    /// <returns>The builder, for chaining.</returns>
    internal static CSharpCodeBuilder EndMember(this CSharpCodeBuilder builder, IEnumerable<string> parameters) =>
        Exceeds(parameters) ? builder.Line("#pragma warning restore ARC0036") : builder;

    // Arc does not count a parameter with a default value; null is the only default Stage renders.
    static bool Exceeds(IEnumerable<string> parameters) =>
        parameters.Count(parameter => !parameter.EndsWith(" = null", StringComparison.Ordinal)) > MaximumParameters;
}
