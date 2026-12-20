// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Validation;

/// <summary>
/// Renders dependency-free validation contexts and their verified bodies.
/// </summary>
internal static class SemanticValidationContextRuntime
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SemanticApplicationContext, Dictionary<string, IReadOnlySet<string>>> _contextReads = [];
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SemanticApplicationContext, ILookup<SemanticId, SemanticTypedContextDescriptor>> _ownerDescriptors = [];

    internal static bool IsBody(SemanticValidationRule rule) => rule.Kind is SemanticValidationRuleKind.RulePredicate or SemanticValidationRuleKind.CodeValidation;

    internal static bool IsValidationRole(SemanticImplementationRole role) => role is
        SemanticImplementationRole.RulePredicate or SemanticImplementationRole.CommandValidation or SemanticImplementationRole.ConceptValidation;

    internal static bool IsIterator(SemanticTypedContextDescriptor descriptor) => descriptor.Role is SemanticImplementationRole.CommandValidation or SemanticImplementationRole.ConceptValidation;

    internal static IEnumerable<SemanticTypedContextDescriptor> Selected(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var owners = slices.SelectMany(slice => slice.Slice.Commands).Select(command => command.Id)
            .Concat(context.Application.Concepts.Select(concept => concept.Id)).ToHashSet();
        return context.Request.TypedContextDescriptors.Where(descriptor => IsValidationRole(descriptor.Role) &&
            descriptor.OperationId is { } owner && owners.Contains(owner));
    }

    internal static string Wrapper(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor) => context.ContextNames.ContextWrapper(descriptor);

    internal static string Method(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor) => context.ContextNames.ContextMethod(descriptor);

    internal static RenderedFile RenderWrapper(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, bool analysis = false)
    {
        var supplied = descriptor with
        {
            Members = [.. descriptor.Members.Where(member => analysis || NeedsMember(context, descriptor, member.Name))
                .Select(member => PrimitiveConceptMember(context, member))]
        };
        RenderedFile file;
        using (analysis ? QualifiedSpelling.Begin() : null)
        {
            file = analysis ? AnalysisWrapper(context, supplied) : SemanticTypedContextRenderer.Render(supplied, context);
        }

        var accessor = Accessors(context, supplied, analysis);
        if (accessor.Length > 0)
        {
            var closing = file.Content.LastIndexOf('}');
            file = file with { Content = file.Content.Insert(closing, accessor) };
        }
        return file;
    }

    internal static SemanticTypedContextMember? UnsupportedAnalysisMember(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor) =>
        descriptor.Members
            .Where(member => !member.IsDerived)
            .Select(member => PrimitiveConceptMember(context, member))
            .FirstOrDefault(member => member.Type.ModelType is null &&
            member.Type.Shape is null &&
            !IsAnalysisRuntimeToken(member.Type.RuntimeToken));

    internal static RenderedFile AnalysisWrapper(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor)
    {
        var types = new SemanticTypeSystem(context);
        var parameters = descriptor.Members.Where(member => !member.IsDerived).Select(member => AnalysisParameter(context, types, member));
        var builder = new CSharpCodeBuilder().Namespace(context.TypedContextsNamespace)
            .OpenBlock($"public record {Wrapper(context, descriptor)}({string.Join(", ", parameters)})");
        builder.Line("public bool IsWholeArtifact => global::System.String.IsNullOrEmpty(Property);").EndBlock();
        return new("ValidationContext.cs", builder.ToString());
    }

    internal static bool IsOwnerBody(SemanticTypedContextDescriptor descriptor) =>
        descriptor.OperationId is not null && (descriptor.Role == SemanticImplementationRole.RulePredicate || IsIterator(descriptor));

    /// <summary>Gets the namespace of the file that declares the owner's validator, where its validation bodies are placed.</summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="owner">The command or concept that owns the validation bodies.</param>
    /// <returns>The full namespace.</returns>
    internal static string OwnerNamespace(SemanticApplicationContext context, SemanticId owner) =>
        context.Commands.ContainsKey(owner) ? SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(owner).Path) : context.CommonNamespace;

    /// <summary>Gets the owner namespace relative to the root namespace, as the generated type inventory spells it.</summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="owner">The command or concept that owns the validation bodies.</param>
    /// <returns>The relative namespace.</returns>
    internal static string OwnerRelativeNamespace(SemanticApplicationContext context, SemanticId owner) =>
        context.Commands.ContainsKey(owner)
            ? string.Join('.', context.DeclaringSlice(owner).Path.Select(Identifiers.ToPascalCase))
            : string.Join('.', context.Domain.Append("Common"));

    /// <summary>Gets the namespace-qualified name of the class that holds the owner's validation bodies.</summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="owner">The command or concept that owns the validation bodies.</param>
    /// <returns>The full type name.</returns>
    internal static string RulesType(SemanticApplicationContext context, SemanticId owner) =>
        $"{OwnerNamespace(context, owner)}.{context.ContextNames.ContextRules(owner)}";

    /// <summary>Gets the validation bodies an owner contributes, in request order.</summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="owner">The command or concept that owns the validation bodies.</param>
    /// <returns>The descriptors with their authored bodies.</returns>
    internal static IReadOnlyList<(SemanticTypedContextDescriptor Descriptor, string Body)> OwnerBodies(SemanticApplicationContext context, SemanticId owner)
    {
        if (context.Request.TypedContextDescriptors.IsDefaultOrEmpty || context.OmittedOwners.Contains(owner)) return [];
        var cache = _ownerDescriptors.GetValue(context, key => key.Request.TypedContextDescriptors.Where(IsOwnerBody).ToLookup(descriptor => descriptor.OperationId!.Value));
        return [.. cache[owner].Select(descriptor => (descriptor, context.Request.ImplementationContents[descriptor.RequirementId]))];
    }

    /// <summary>Renders the owner's validation bodies as a static class directly after its validator.</summary>
    /// <param name="builder">The builder of the owner's file, positioned after the validator.</param>
    /// <param name="context">The semantic application.</param>
    /// <param name="owner">The command or concept that owns the validation bodies.</param>
    internal static void RenderOwnerBodies(CSharpCodeBuilder builder, SemanticApplicationContext context, SemanticId owner)
    {
        var bodies = OwnerBodies(context, owner);
        if (bodies.Count == 0) return;
        builder.BlankLine();
        RenderRules(builder, context, bodies, false);
    }

    /// <summary>Renders one owner's bodies as a complete compilation unit in the owner's namespace, for admission and execution.</summary>
    /// <param name="context">The semantic application.</param>
    /// <param name="bodies">The bodies, all belonging to one owner.</param>
    /// <param name="analysis">Whether the bodies are rendered for analysis.</param>
    /// <returns>The rendered unit.</returns>
    internal static RenderedFile RenderBodies(SemanticApplicationContext context, IReadOnlyList<(SemanticTypedContextDescriptor Descriptor, string Body)> bodies, bool analysis = false)
    {
        var owner = bodies[0].Descriptor.OperationId!.Value;
        var builder = (analysis ? context.WorkerAnalysisBuilder() : context.CodeBuilder()).Namespace(OwnerNamespace(context, owner));
        RenderRules(builder, context, bodies, analysis);
        return new("ValidationRules.cs", builder.ToString());
    }

    internal static void RenderRules(CSharpCodeBuilder builder, SemanticApplicationContext context, IReadOnlyList<(SemanticTypedContextDescriptor Descriptor, string Body)> bodies, bool analysis)
    {
        builder.OpenBlock($"internal static class {context.ContextNames.ContextRules(bodies[0].Descriptor.OperationId!.Value)}");
        foreach (var body in bodies) RenderBody(builder, context, body, analysis);
        builder.EndBlock();
    }

    internal static string AnalysisDeclarations(SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        var declarations = context.Application.Concepts.Select(concept => concept.Values.IsEmpty
            ? $"public record {Identifiers.ToPascalCase(concept.Name)}({types.Primitive(concept.Primitive)} Value) {{ public static implicit operator {types.Primitive(concept.Primitive)}({Identifiers.ToPascalCase(concept.Name)} value) => value.Value; }}"
            : $"public enum {Identifiers.ToPascalCase(concept.Name)} {{ {string.Join(", ", SemanticEnumMembers.Declarations(concept))} }}")
            .Concat(SemanticBodyDeclarations.CompositeTypes(context));
        var code = $"namespace {context.CommonNamespace} {{ {string.Join('\n', declarations)} }}\n";
        return code + SemanticBodyDeclarations.Commands(context) + "\n" + SemanticRuleContextRuntime.AnalysisDeclarations(context.RootNamespace);
    }

    internal static void RenderIterator(CSharpCodeBuilder builder, SemanticApplicationContext context, string requirementId, SemanticId owner, SemanticProperty? property = null)
    {
        var descriptor = context.Request.TypedContextDescriptors.Single(descriptor => descriptor.RequirementId == requirementId && descriptor.OperationId == owner);
        var ruleFor = property is null && context.Concepts.ContainsKey(owner)
            ? $"RuleFor<{new SemanticTypeSystem(context).Type(SemanticTypeReference.ForConcept(owner))}>" : "RuleFor";
        var selector = property is null ? "_" : $"_.{context.MemberNames.Property(property)}";
        var path = CSharpCodeBuilder.StringLiteral(PropertyPath(context, property));
        var artifact = ConceptValue(context, owner, "validation.InstanceToValidate");
        var value = ConceptValue(context, owner, "value");
        builder.OpenBlock($"{ruleFor}(_ => {selector}).Custom((value, validation) =>")
            .OpenBlock($"foreach (var message in global::{RulesType(context, owner)}.{Method(context, descriptor)}(new global::{context.TypedContextsNamespace}.{Wrapper(context, descriptor)}({artifact}, {value}, {path}{ContextArguments(context, descriptor)})))")
            .Line("validation.AddFailure(message);")
            .EndBlock().EndBlock().Line(");");
    }

    internal static void RenderRule(CSharpCodeBuilder builder, SemanticApplicationContext context, SemanticValidationRule rule, SemanticId owner, SemanticProperty? property)
    {
        if (rule.Kind == SemanticValidationRuleKind.CodeValidation)
        {
            RenderIterator(builder, context, rule.RequirementId!, owner, property);
            return;
        }
        var descriptor = context.Request.TypedContextDescriptors.Single(descriptor => descriptor.RequirementId == rule.RequirementId && descriptor.OperationId == owner);
        var type = property is null ? new SemanticTypeSystem(context).Type(SemanticTypeReference.ForConcept(owner)) : new SemanticTypeSystem(context).Type(property.Type);
        var selector = property is null ? "_" : $"_.{context.MemberNames.Property(property)}";
        var artifact = property is null ? ConceptValue(context, owner, "value") : "artifact";
        var value = ConceptValue(context, owner, "value");
        var path = CSharpCodeBuilder.StringLiteral(PropertyPath(context, property));
        var call = $"global::{RulesType(context, owner)}.{Method(context, descriptor)}(new global::{context.TypedContextsNamespace}.{Wrapper(context, descriptor)}({artifact}, {value}, {path}{ContextArguments(context, descriptor)}))";
        var message = rule.Message ?? $"A value does not satisfy the '{rule.Kind}' rule.";
        var renderedMessage = message.StartsWith("$strings.", StringComparison.Ordinal)
            ? SemanticValidationRendering.LocalizedMessage($"global::{context.RootNamespace}.GeneratedStrings", message)
            : $".WithMessage({CSharpCodeBuilder.StringLiteral(message)})";
        var severity = rule.Severity == SemanticValidationSeverity.Error ? string.Empty : $".WithSeverity(global::Cratis.Arc.Validation.ValidationResultSeverity.{rule.Severity})";
        var parameters = RuleParameters(property is not null, ReadsTenant(context, descriptor) || ReadsCausedBy(context, descriptor));
        builder.Line($"RuleFor<{type}>(_ => {selector}).Must({parameters} => {call}){renderedMessage}{severity};");
    }

    internal static bool UsesCommandReceiptTime(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices) =>
        GeneratedTypeNames.UsesCommandReceiptTime(slices.SelectMany(located => located.Slice.Commands)) ||
        Selected(context, slices).Any(descriptor => ReadsOccurred(context, descriptor)) ||
        slices.SelectMany(located => located.Slice.Commands).Any(SemanticCommandClockSupport.Uses);

    internal static bool CommandReadsOccurred(SemanticApplicationContext context, SemanticCommand command) =>
        SemanticOpaqueBodyDependencies.ForCommand(context, command).Any(dependency => ReadsOccurred(context, dependency.Descriptor));

    internal static (bool Tenant, bool CausedBy) OperationReads(SemanticApplicationContext context, IReadOnlyList<LocatedSemanticSlice> slices)
    {
        var descriptors = Selected(context, slices).Where(descriptor => descriptor.OperationId is { } owner && !context.OmittedOwners.Contains(owner)).ToArray();
        return (descriptors.Any(descriptor => ReadsTenant(context, descriptor)), descriptors.Any(descriptor => ReadsCausedBy(context, descriptor)));
    }

    internal static bool ReadsTenant(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor) => ContextReads(context, descriptor).Contains("Tenant");

    internal static bool ReadsCausedBy(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor) => ContextReads(context, descriptor).Contains("CausedBy");

    internal static bool ReadsOccurred(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor) => ContextReads(context, descriptor).Contains("Occurred");

    internal static IReadOnlySet<string> ContextReads(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor)
    {
        var cache = _contextReads.GetOrCreateValue(context);
        var key = $"{descriptor.RequirementId}:{descriptor.OperationId}";
        if (cache.TryGetValue(key, out var reads)) return reads;
        var diagnostics = System.Collections.Immutable.ImmutableArray.CreateBuilder<Contracts.Rendering.ArtifactRenderDiagnostic>();
        if (!SemanticImplementationAdmission.TryGetVerifiedBody(context.Request, descriptor.RequirementId, descriptor.OperationId!.Value, diagnostics, out var body)) return System.Collections.Immutable.ImmutableHashSet<string>.Empty;
        var requirement = context.Request.ImplementationRequirements.Single(requirement => requirement.RequirementId == descriptor.RequirementId);
        reads = PureValidationAdmission.AnalyzeReads(body!, context, descriptor, requirement).ContextReads;
        cache.Add(key, reads);
        return reads;
    }

    static bool NeedsMember(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, string member) =>
        member is not ("Tenant" or "CausedBy" or "Occurred") || ContextReads(context, descriptor).Contains(member);

    static string RuleParameters(bool property, bool operation) => (property, operation) switch
    {
        (false, false) => "value",
        (true, false) => "(artifact, value)",
        (false, true) => "(_, value, validation)",
        _ => "(artifact, value, validation)"
    };

    static string ContextArguments(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor)
    {
        var runtime = $"global::{context.RootNamespace}.TypedContexts.RuleContextValues";

        // These reads must happen before entering the body exception boundary so Arc can fail the operation closed.
        var tenant = ReadsTenant(context, descriptor) ? $", {runtime}.Tenant(validation)" : string.Empty;
        var causedBy = ReadsCausedBy(context, descriptor) ? $", {runtime}.CausedBy(validation)" : string.Empty;
        var occurred = ReadsOccurred(context, descriptor)
            ? $", global::{context.RootNamespace}.GeneratedCommands.CommandReceiptTime.OccurredAtReceipt(new global::Cratis.Arc.OperationContextAccessor())" : string.Empty;
        return tenant + causedBy + occurred;
    }

    static string AnalysisParameter(SemanticApplicationContext context, SemanticTypeSystem types, SemanticTypedContextMember member)
    {
        var type = AnalysisMemberType(context, types, member);
        if (member.IsNullable && !type.EndsWith('?')) type += "?";
        return $"{type} {member.Name}";
    }

    static string AnalysisMemberType(SemanticApplicationContext context, SemanticTypeSystem types, SemanticTypedContextMember member)
    {
        if (member.Type.ModelType is { } reference) return types.Type(reference, reference.IsCollection);
        if (member.Type.Shape is { } binding) return AnalysisShapeType(context, binding);
        return member.Type.RuntimeToken switch
        {
            SemanticContextRuntimeTokens.Text => "string",
            SemanticContextRuntimeTokens.DateTime => "global::System.DateTimeOffset",
            SemanticContextRuntimeTokens.Boolean => "bool",
            SemanticContextRuntimeTokens.TenantId or SemanticContextRuntimeTokens.CausedBy => SemanticRuleContextRuntime.RuntimeType(context.RootNamespace, member.Type.RuntimeToken),
            _ => throw new InvalidOperationException($"Unsupported validation context member '{member.Name}'.")
        };
    }

    static bool IsAnalysisRuntimeToken(string? token) =>
        token == SemanticContextRuntimeTokens.Text ||
        token == SemanticContextRuntimeTokens.DateTime ||
        token == SemanticContextRuntimeTokens.Boolean ||
        token == SemanticContextRuntimeTokens.TenantId ||
        token == SemanticContextRuntimeTokens.CausedBy;

    static string AnalysisShapeType(SemanticApplicationContext context, SemanticId binding)
    {
        var command = context.Commands[binding];
        return $"global::{SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(binding).Path)}.{Identifiers.ToPascalCase(command.Name)}";
    }

    static string Accessors(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, bool analysis)
    {
        var reads = analysis ? new HashSet<string>(["ValueAs", "ArtifactAs"]) : ContextReads(context, descriptor);
        const string artifactMethod = "    public T ArtifactAs<T>() => Artifact is T artifact ? artifact : throw new global::System.InvalidCastException();\n";
        return (reads.Contains("ValueAs") ? ValueAccessor(context, descriptor) : string.Empty) +
            (reads.Contains("ArtifactAs") ? artifactMethod : string.Empty);
    }

    static string ValueAccessor(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor)
    {
        var (reference, expression) = ValueSource(context, descriptor);
        var conversion = WholeNumberConversion(reference, expression);
        if (expression != "Value") conversion += $"if ({expression} is T primitive) return primitive;\n";
        return $$"""
                public T ValueAs<T>()
                {
                    if (Value is T value) return value;
                    if ((object?)Value is null)
                    {
                        if (default(T) is null) return default!;
                        throw new global::System.InvalidCastException();
                    }
                    {{conversion}}
                    throw new global::System.InvalidCastException();
                }
            """;
    }

    static (SemanticTypeReference? Type, string Expression) ValueSource(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor)
    {
        var reference = descriptor.Members.Single(member => member.Name == "Value").Type.ModelType;
        if (reference?.Kind != SemanticTypeReferenceKind.Concept) return (reference, "Value");
        if (!context.Concepts.TryGetValue(reference.Target, out var concept)) return (reference, "Value");
        return concept.Values.IsEmpty ? (SemanticTypeReference.ForPrimitive(concept.Primitive), "Value.Value") : (reference, "Value");
    }

    static string WholeNumberConversion(SemanticTypeReference? reference, string expression)
    {
        if (reference?.Primitive != SemanticPrimitiveType.WholeNumber) return string.Empty;
        return reference.IsCollection
            ? "if (typeof(T) == typeof(global::System.Collections.Generic.IEnumerable<int>)) return (T)(object)global::System.Linq.Enumerable.Select(Value, static value => checked((int)value));\nif (typeof(T) == typeof(global::System.Collections.Generic.IEnumerable<long>)) return (T)(object)global::System.Linq.Enumerable.Select(Value, static value => checked((long)value));\n"
            : $"if (typeof(T) == typeof(int) || typeof(T) == typeof(int?)) return (T)(object)checked((int){expression});\nif (typeof(T) == typeof(long) || typeof(T) == typeof(long?)) return (T)(object)checked((long){expression});\n";
    }

    static SemanticTypedContextMember PrimitiveConceptMember(SemanticApplicationContext context, SemanticTypedContextMember member)
    {
        if (member.Source.Kind != SemanticContextSourceKinds.ConceptValue) return member;
        if (member.Source.SemanticId is not { } id) return member;
        if (!context.Concepts.TryGetValue(id, out var concept)) return member;
        if (!concept.Values.IsEmpty) return member;
        return member with { Type = member.Type with { ModelType = SemanticTypeReference.ForPrimitive(concept.Primitive) } };
    }

    static void RenderBody(CSharpCodeBuilder builder, SemanticApplicationContext context, (SemanticTypedContextDescriptor Descriptor, string Body) body, bool analysis)
    {
        var (descriptor, code) = body;
        var iterator = IsIterator(descriptor);
        var result = iterator ? "global::System.Collections.Generic.IEnumerable<string>" : "bool";
        builder.OpenBlock($"public static {result} {Method(context, descriptor)}(global::{context.TypedContextsNamespace}.{Wrapper(context, descriptor)} context)");
        if (analysis)
        {
            builder.RawVerbatim(code, descriptor.RequirementId).EndBlock().BlankLine();
            return;
        }
        var implementation = iterator ? $"return global::System.Linq.Enumerable.ToArray({context.ContextNames.ContextCore(descriptor)}(context));" : code;
        RenderBoundary(builder, implementation, iterator, iterator ? null : descriptor.RequirementId);
        builder.EndBlock().BlankLine();
        if (!iterator) return;
        builder.OpenBlock($"static {result} {context.ContextNames.ContextCore(descriptor)}(global::{context.TypedContextsNamespace}.{Wrapper(context, descriptor)} context)")
            .OpenBlock("checked").RawVerbatim(InvariantValidationInterpolation.Render(code), descriptor.RequirementId).EndBlock().EndBlock().BlankLine();
    }

    static void RenderBoundary(CSharpCodeBuilder builder, string body, bool iterator, string? requirementId)
    {
        builder.Line("var culture = global::System.Globalization.CultureInfo.CurrentCulture;")
            .Line("var uiCulture = global::System.Globalization.CultureInfo.CurrentUICulture;")
            .OpenBlock("try")
            .Line("global::System.Globalization.CultureInfo.CurrentCulture = global::System.Globalization.CultureInfo.InvariantCulture;")
            .Line("global::System.Globalization.CultureInfo.CurrentUICulture = global::System.Globalization.CultureInfo.InvariantCulture;")
            .OpenBlock("checked").RawVerbatim(body, requirementId).EndBlock().EndBlock()
            .OpenBlock("catch (global::System.Exception)")
            .Line(iterator ? "return [\"Validation body failed.\"];" : "return false;").EndBlock()
            .OpenBlock("finally")
            .Line("global::System.Globalization.CultureInfo.CurrentCulture = culture;")
            .Line("global::System.Globalization.CultureInfo.CurrentUICulture = uiCulture;").EndBlock();
    }

    static string ConceptValue(SemanticApplicationContext context, SemanticId owner, string expression) =>
        context.Concepts.TryGetValue(owner, out var concept) && concept.Values.IsEmpty ? $"{expression}.Value" : expression;

    static string PropertyPath(SemanticApplicationContext context, SemanticProperty? property)
    {
        if (property is null) return string.Empty;
        return context.MemberNames.WireProperty(property);
    }
}
