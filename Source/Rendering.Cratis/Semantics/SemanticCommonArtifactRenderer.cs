// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;
using Cratis.Stage.Rendering.Cratis.Renderers;
using Cratis.Stage.Rendering.Cratis.Semantics.Validation;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders application concepts and composite types directly from ESM.
/// </summary>
internal static class SemanticCommonArtifactRenderer
{
    /// <summary>
    /// Renders one concept.
    /// </summary>
    /// <param name="concept">The semantic concept.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="qualified">Whether specifications request the pre-short-name spelling oracle.</param>
    /// <param name="declarationOnly">Whether to omit compliance annotations, factory implementations and the companion validator for body analysis.</param>
    /// <param name="placement">Which project the rendered source belongs to when the concept is part of an event contract.</param>
    /// <returns>The generated source artifact.</returns>
    public static RenderedFile Render(SemanticConcept concept, SemanticApplicationContext context, bool qualified = false, bool declarationOnly = false, ConceptPlacement placement = ConceptPlacement.Application)
    {
        qualified |= QualifiedSpelling.IsActive;
        var name = Identifiers.ToPascalCase(concept.Name);
        var builder = Builder(context, qualified || placement == ConceptPlacement.Contracts);
        if (placement == ConceptPlacement.Validator)
        {
            builder.Pin(name, $"{name}Validator");
            builder.Scope([], ["Value", "NotSet", "New", "context", "_", "value", "pattern"]);
            builder.Access("Value", "Empty", "MinValue", "RuleFor", "Must", "WithMessage", "WithState", "WithSeverity", "IsMatch", "FromSeconds");
            RenderValidator(builder, concept, name, context);
            return new(Path.Combine(context.CommonFolder, $"{name}Validator.cs"), builder.ToString()) { Sources = [concept.Id] };
        }

        builder.Pin(name, $"{name}Validator");
        builder.Scope([], ["Value", "NotSet", "New", "context", "_", "value", "pattern"]);
        builder.Access("Value", "Empty", "MinValue", "RuleFor", "Must", "WithMessage", "WithState", "WithSeverity", "IsMatch", "FromSeconds");
        if (!concept.Values.IsEmpty)
        {
            RenderEnum(builder, concept, name);
        }
        else
        {
            RenderConcept(builder, concept, name, context, qualified, declarationOnly, placement == ConceptPlacement.Application);
        }

        return new(Path.Combine(ContractsPrefix(context, placement), context.CommonFolder, $"{name}.cs"), builder.ToString()) { Sources = [concept.Id] };
    }

    /// <summary>
    /// Renders one composite type.
    /// </summary>
    /// <param name="type">The semantic composite type.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="qualified">Whether specifications request the pre-short-name spelling oracle.</param>
    /// <param name="placement">Which project the rendered source belongs to when the type is part of an event contract.</param>
    /// <param name="useOriginTypes">Whether this is a written artifact that binds imported shared types.</param>
    /// <returns>The generated source artifact.</returns>
    public static RenderedFile Render(SemanticCompositeType type, SemanticApplicationContext context, bool qualified = false, ConceptPlacement placement = ConceptPlacement.Application, bool useOriginTypes = false)
    {
        qualified |= QualifiedSpelling.IsActive;
        var builder = Builder(context, qualified || placement == ConceptPlacement.Contracts);
        var types = new SemanticTypeSystem(context, builder) { UseOriginTypes = useOriginTypes };
        var name = Identifiers.ToPascalCase(type.Name);
        builder.Pin(name);
        builder.Scope([], type.Properties.Select(property => Identifiers.ToPascalCase(property.Name)));
        var parameters = string.Join(", ", type.Properties.Select(_ => $"{types.Type(_.Type)} {Identifiers.ToPascalCase(_.Name)}"));
        context.Docs(type.Id).Render(builder, $"Represents {Identifiers.ToWords(type.Name)}.")
            .Parameters(type.Properties)
            .Line($"public record {name}({parameters});");
        return new(Path.Combine(ContractsPrefix(context, placement), context.CommonFolder, $"{name}.cs"), builder.ToString()) { Sources = [type.Id] };
    }

    internal static bool IsGeneratable(SemanticConcept concept, SemanticApplicationContext context) =>
        NeedsFactory(concept, context) && (context.Request.Model.SemanticVersion.IsAtLeast(SemanticVersion.V15)
            ? SemanticGenerationShapes.Supported(concept) : concept.Primitive == SemanticPrimitiveType.Uuid);

    static string ContractsPrefix(SemanticApplicationContext context, ConceptPlacement placement) =>
        placement == ConceptPlacement.Contracts ? context.ContractsFolder : string.Empty;

    static CSharpCodeBuilder Builder(SemanticApplicationContext context, bool qualified) =>
        (qualified ? new CSharpCodeBuilder() : context.CodeBuilder())
            .Namespace(context.CommonNamespace);

    static void RenderEnum(CSharpCodeBuilder builder, SemanticConcept concept, string name)
    {
        builder.Summary($"Represents the possible values of {name}.").OpenBlock($"public enum {name}");
        foreach (var member in SemanticEnumMembers.Declarations(concept))
        {
            builder.Summary($"The {Identifiers.ToWords(member)} value.").Line($"{member},");
        }

        builder.EndBlock();
    }

    static void RenderConcept(CSharpCodeBuilder builder, SemanticConcept concept, string name, SemanticApplicationContext context, bool qualified, bool declarationOnly, bool withValidator)
    {
        var types = new SemanticTypeSystem(context, builder);
        var isIdentifier = context.IdentifierConcepts.Contains(concept.Id);
        var primitive = types.Primitive(concept.Primitive);

        RenderConceptImports(builder, qualified, isIdentifier);

        builder.Inherits(isIdentifier ? "Cratis.Chronicle.Events.EventSourceId`1" : "Cratis.Concepts.ConceptAs`1");
        var baseType = isIdentifier ? $"{builder.Type(new("Cratis.Chronicle.Events", "EventSourceId", 1, ReferenceContext.Type))}<{primitive}>" : $"{builder.Type(new("Cratis.Concepts", "ConceptAs", 1, ReferenceContext.Type))}<{primitive}>";
        var generationInterface = GenerationInterface(concept, context, builder);
        context.Docs(concept.Id).Render(builder, $"Represents {Identifiers.ToWords(concept.Name)}.")
            .Parameter("Value", "The underlying value.");
        if (!declarationOnly) ConceptComplianceRendering.Render(builder, concept.Compliance);
        builder.OpenBlock($"public record {name}({primitive} Value) : {baseType}(Value){generationInterface}")
            .Summary($"Represents an unset {Identifiers.ToWords(concept.Name)}.")
            .Line($"public static readonly {name} NotSet = new({types.NotSet(concept.Primitive)});")
            .BlankLine();

        RenderFactory(builder, concept, context, declarationOnly);
        if (!isIdentifier)
        {
            builder.Summary("Converts the concept to its underlying value.")
                .Parameter("value", "The concept to convert.").Returns("The underlying value.")
                .Line($"public static implicit operator {primitive}({name} value) => value.Value;");
        }

        builder.Summary($"Converts a value to {name}.")
            .Parameter("value", "The underlying value.").Returns("The concept wrapping the value.")
            .Line($"public static implicit operator {name}({primitive} value) => new(value);");
        if (!isIdentifier) RenderProjectionConversions(builder, concept, context);

        builder.EndBlock();
        if (!declarationOnly && withValidator) RenderValidator(builder, concept, name, context);
    }

    static void RenderConceptImports(CSharpCodeBuilder builder, bool qualified, bool isIdentifier)
    {
        // These original type-only imports belong to the byte oracle, not to the extension-method scope.
        if (!qualified) return;
        builder.Using("Cratis.Concepts");
        if (isIdentifier) builder.Using("Cratis.Chronicle.Events");
    }

    static void RenderProjectionConversions(CSharpCodeBuilder builder, SemanticConcept concept, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context, builder);
        var name = Identifiers.ToPascalCase(concept.Name);
        foreach (var source in SemanticProjectionConversions.Into(concept, context))
        {
            builder.Summary($"Converts {Identifiers.ToWords(source.Name)} to {name}.")
                .Parameter("value", "The concept to convert.").Returns("The concept wrapping the value.")
                .Line($"public static implicit operator {name}({types.CommonType(source.Name)} value) => new(value.Value);");
        }
    }

    static bool NeedsFactory(SemanticConcept concept, SemanticApplicationContext context) =>
        (concept.Generation is not null && context.Request.Model.SemanticVersion.IsAtLeast(SemanticVersion.V15) && SemanticGenerationShapes.Supported(concept)) ||
        context.IdentifierConcepts.Contains(concept.Id) || context.Commands.Values.Any(command =>
            command.Properties.Any(property => property.IsGenerated && property.Type.Target == concept.Id));

    static string GenerationInterface(SemanticConcept concept, SemanticApplicationContext context, CSharpCodeBuilder builder) =>
        IsGeneratable(concept, context) ? $", {GeneratableType(concept, context, builder)}" : string.Empty;

    static string GeneratableType(SemanticConcept concept, SemanticApplicationContext context, CSharpCodeBuilder builder) =>
        $"{builder.Type(new("Cratis.Concepts", UsesGenerationContext(concept, context) ? "IGeneratableInContext" : "IGeneratable", 1, ReferenceContext.Type))}<{Identifiers.ToPascalCase(concept.Name)}>";

    static bool UsesGenerationContext(SemanticConcept concept, SemanticApplicationContext context) =>
        IsGeneratable(concept, context) && context.Request.Model.SemanticVersion.IsAtLeast(SemanticVersion.V15) && SemanticGenerationRendering.UsesContext(concept.Generation);

    static void RenderFactory(CSharpCodeBuilder builder, SemanticConcept concept, SemanticApplicationContext context, bool declarationOnly)
    {
        if (!NeedsFactory(concept, context)) return;
        var usesContext = UsesGenerationContext(concept, context);
        var parameters = usesContext ? $"{builder.Type(new("Cratis.Concepts", "GenerationContext", 0, ReferenceContext.Type))} context" : string.Empty;
        var declaration = $"{FactoryDeclaration(builder, concept, context)}({parameters})";
        builder.Summary($"Creates a {Identifiers.ToWords(concept.Name)} using its modeled generation rule.");
        if (usesContext) builder.Parameter("context", "The generation context.");
        builder.Returns("The generated concept.");
        if (declarationOnly)
        {
            builder.Line($"{declaration} => throw new global::System.NotImplementedException();").BlankLine();
            return;
        }

        if (SemanticGenerationRendering.RenderFactoryBody(builder, concept, context, declaration)) return;
        builder.Line($"{declaration} => new({FactoryValue(builder, concept, context, usesContext)});").BlankLine();
        SemanticGenerationRendering.RenderBody(builder, concept, context);
    }

    static string FactoryDeclaration(CSharpCodeBuilder builder, SemanticConcept concept, SemanticApplicationContext context)
    {
        var name = Identifiers.ToPascalCase(concept.Name);

        // A concept named New cannot declare a member named New (CS0542); Arc only reaches the factory through
        // IGeneratable, so the colliding factory implements the interface explicitly and the type keeps its name.
        return name == "New" && IsGeneratable(concept, context) ? $"static {name} {GeneratableType(concept, context, builder)}.New" : $"public static {name} New";
    }

    static string FactoryValue(CSharpCodeBuilder builder, SemanticConcept concept, SemanticApplicationContext context, bool usesContext) =>
        IsGeneratable(concept, context) ? SemanticGenerationRendering.Factory(concept, usesContext ? "context" : null, context, builder) : new SemanticTypeSystem(context, builder).NotSet(concept.Primitive);

    static void RenderValidator(CSharpCodeBuilder builder, SemanticConcept concept, string name, SemanticApplicationContext context)
    {
        if (concept.Validations.IsEmpty)
        {
            return;
        }

        builder.Inherits("Cratis.Arc.Validation.ConceptValidator`1");
        builder.Using("Cratis.Arc.Validation")
            .BlankLine()
            .Summary($"Validates {name}.")
            .OpenBlock($"public class {name}Validator : {builder.Type(new("Cratis.Arc.Validation", "ConceptValidator", 1, ReferenceContext.Type))}<{name}>");
        SemanticValidationRendering.RenderMatchFields(builder, concept.Validations, name);
        builder.Summary($"Initializes validation rules for {name}.")
            .OpenBlock($"public {name}Validator()");
        var hasBodies = false;
        foreach (var rule in concept.Validations)
        {
            if (SemanticValidationContextRuntime.IsBody(rule))
            {
                hasBodies = true;
                SemanticValidationContextRuntime.RenderRule(builder, context, rule, concept.Id, null);
            }
            else
            {
                SemanticValidationRendering.Render(builder, rule, "Value", concept.Primitive, false, true, rootNamespace: context.RootNamespace, typeBuilder: builder);
            }
        }

        builder.EndBlock().EndBlock();
        if (hasBodies) SemanticValidationContextRuntime.RenderOwnerBodies(builder, context, concept.Id);
    }
}
