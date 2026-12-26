// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Syntax;
using Cratis.Screenplay.Syntax.Projections;
using Cratis.Stage.Rendering.Cratis.Authorization;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Expressions;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;
using Cratis.Stage.Rendering.Cratis.Types;
using Cratis.Stage.Rendering.Cratis.Validation;

namespace Cratis.Stage.Rendering.Cratis.Renderers;

/// <summary>
/// Renders a <see cref="SliceType.StateChange"/> slice: the <c language="csharp">[Command]</c> record, the authorization attribute
/// its <c language="csharp">authorize</c> declares, its paired <c language="csharp">CommandValidator&lt;T&gt;</c> when the command declares
/// validation, and the <c language="csharp">[EventType]</c> records it can produce. Everything else the slice declares is reported
/// through <see cref="UnrenderedConstructs"/> rather than silently dropped.
/// </summary>
public class StateChangeSliceRenderer : ISliceRenderer
{
    static readonly Dictionary<string, string> _inlineReturnContracts = new(StringComparer.Ordinal)
    {
        ["void"] = "void",
        ["IEnumerable<object>"] = "IEnumerable<object>",
        ["EventForEventSourceId"] = "global::Cratis.Chronicle.EventSequences.EventForEventSourceId",
        ["Cratis.Chronicle.EventSequences.EventForEventSourceId"] = "global::Cratis.Chronicle.EventSequences.EventForEventSourceId"
    };

    /// <inheritdoc/>
    public RenderedFile Render(LocatedSlice slice, ApplicationSet applicationSet, string rootNamespace)
    {
        EventSourceIdentityComplianceAdmission.EnsureAccepted([slice], applicationSet);
        if (slice.Slice.Commands.Any())
        {
            LegacyEnclosingAuthorization.EnsureRenderable(slice, applicationSet, $"Command '{slice.Slice.Commands.First().Name}'");
        }

        foreach (var fileCommand in slice.Slice.Commands)
        {
            if (fileCommand.Handler?.File is { } file)
            {
                throw new UnsupportedFileBackedCommandHandler(fileCommand.Name, string.Join('.', slice.FullPath), fileCommand.Location, file);
            }
        }

        foreach (var inlineCommand in slice.Slice.Commands.Where(command => command.Handler?.Code is not null))
        {
            InlineCommandHandlerAdmission.EnsureAccepted(inlineCommand.Handler!.Code!, inlineCommand.Name, string.Join('.', slice.FullPath));
        }

        var diagnostics = new List<string>();
        var ownNamespace = SliceNaming.Namespace(rootNamespace, slice.FullPath);
        var builder = new CSharpCodeBuilder(GeneratedProjects.Application, LegacyGeneratedTypes.For(applicationSet, rootNamespace), false).Namespace(ownNamespace);

        UnrenderedConstructs.Report(builder, slice.Slice, RenderedConstructs.Command, diagnostics);

        var command = slice.Slice.Commands.FirstOrDefault();
        if (command is not null)
        {
            RenderCommand(builder, command, slice, applicationSet, diagnostics, rootNamespace);
        }

        foreach (var @event in slice.Slice.Events)
        {
            EventRenderer.Render(builder, @event, applicationSet, diagnostics, slice.Slice.Constraints);
        }

        foreach (var @namespace in ReferencedNamespaces.Resolve(ReferencedNames(slice.Slice), applicationSet, rootNamespace, ownNamespace))
        {
            builder.Using(@namespace);
        }

        var path = new List<string>(SliceNaming.FolderPath(slice.FullPath)) { SliceNaming.FileName(slice.Slice.Name) };
        return new RenderedFile(Path.Combine([.. path]), builder.ToString()) { Diagnostics = diagnostics };
    }

    static IEnumerable<string> ReferencedNames(SliceSyntax slice) =>
        slice.Commands.SelectMany(command => command.Properties).Select(property => property.Type.Name)
            .Concat(EventRenderer.ReferencedNames(slice.Events))
            .Concat(slice.Commands.SelectMany(command => command.Produces).Select(produces => produces.Event));

    static void RenderCommand(CSharpCodeBuilder builder, CommandSyntax command, LocatedSlice slice, ApplicationSet applicationSet, ICollection<string> diagnostics, string rootNamespace)
    {
        var typeName = Identifiers.ToPascalCase(command.Name);
        var parameters = string.Join(", ", command.Properties.Select(property => RenderParameter(property, command.Name, applicationSet, diagnostics)));
        var authorization = AuthorizationRenderer.Render(command.Authorize, applicationSet, $"Command '{command.Name}'", diagnostics);

        builder.Using("Cratis.Arc.Commands.ModelBound").Using(AuthorizationRenderer.Namespace);

        if (command.Properties.Any(property => property.IsIdentifier && TypeResolver.Resolve(property.Type, applicationSet).Kind != ResolvedTypeKind.Concept))
        {
            builder.Using("Cratis.Chronicle.Keys");
        }

        builder.BlankLine().Documentation(command.Description, command.Documentation).Attribute("Command").Attribute(authorization).OpenBlock($"public record {typeName}({parameters})");

        CommandValidatorRenderer.Render(builder, command, typeName, applicationSet, diagnostics);
        RenderHandle(builder, command, slice, applicationSet, diagnostics, rootNamespace);

        builder.EndBlock();
    }

    static void RenderHandle(CSharpCodeBuilder builder, CommandSyntax command, LocatedSlice slice, ApplicationSet applicationSet, ICollection<string> diagnostics, string rootNamespace)
    {
        if (command.Handler?.Code is not null)
        {
            var inferred = InlineHandlerReturnType.Infer(command.Handler.Code.Code);
            var returnType = ResolveInlineReturnType(inferred, slice, applicationSet, rootNamespace);
            if (returnType is not null && !_inlineReturnContracts.ContainsKey(inferred) && !inferred.Contains('.') && !inferred.Contains("::", StringComparison.Ordinal))
            {
                builder.BindInlineReturnType(returnType);
            }
            if (returnType is null)
            {
                diagnostics.Add(
                    $"Warning: Command '{command.Name}' handler's return type was inferred from unverified type '{inferred}'. " +
                    "If it is a collection that does not implement IEnumerable<object>, its events are not appended; return the events as IEnumerable<object> or a single event.");
                returnType = inferred;
            }

            builder.Using("Cratis.Arc.Commands")
                .BlankLine()
                .OpenBlock($"public {returnType} Handle(CommandContext context)")
                .Raw(command.Handler.Code.Code)
                .EndBlock();
            return;
        }

        var produces = command.Produces.ToArray();

        if (produces.Length == 0)
        {
            builder.BlankLine().OpenBlock("public void Handle()").EndBlock();
            return;
        }

        foreach (var produced in produces)
        {
            EnsureNoNarrowedArguments(produced, command, slice, applicationSet);
        }

        // Every produced event is rendered before the signature is written, because rendering is what discovers
        // which collaborators the handler has to ask for — a `$context` path is reachable only through one.
        var context = new CommandContextAccess($"Command '{command.Name}'", diagnostics)
        {
            TenantValuesType = $"global::{rootNamespace}.GeneratedTenancy.PortableTenantValues",
            ReceiptTimeType = $"global::{rootNamespace}.GeneratedCommands.CommandReceiptTime"
        };
        var rendered = produces.Select(produced => (
            Event: Identifiers.ToPascalCase(produced.Event),
            Arguments: RenderEventArguments(produced, command, context, applicationSet, diagnostics),
            Destination: produced.For is null ? null : CommandEventSourceExpression.Render(produced.For, command, applicationSet, property => Identifiers.ToPascalCase(property.Name)),
            Condition: produced.When is null
                ? null
                : ExpressionRenderer.Render(produced.When, context, path => EnumTypeOfCommandProperty(path, command, applicationSet))))
            .ToArray();

        foreach (var @namespace in context.Namespaces)
        {
            builder.Using(@namespace);
        }

        var parameters = string.Join(", ", context.Collaborators.Select(collaborator => collaborator.ToParameter()));

        if (rendered.Length == 1 && rendered[0].Condition is null)
        {
            var produced = rendered[0];
            var returnType = produced.Destination is null ? produced.Event : "global::Cratis.Chronicle.EventSequences.EventForEventSourceId";
            var value = produced.Destination is null
                ? $"new({produced.Arguments})"
                : WrappedEvent(produced.Event, produced.Arguments, produced.Destination);
            builder.BlankLine().ExpressionMember($"public {returnType} Handle({parameters})", value);
            return;
        }

        builder.BlankLine().OpenBlock($"public IEnumerable<object> Handle({parameters})").Line("var events = new List<object>();");

        foreach (var (@event, arguments, destination, condition) in rendered)
        {
            var value = destination is null ? $"new {@event}({arguments})" : WrappedEvent(@event, arguments, destination);
            if (condition is not null)
            {
                builder.OpenBlock($"if ({condition})").Line($"events.Add({value});").EndBlock();
            }
            else
            {
                builder.Line($"events.Add({value});");
            }
        }

        builder.Line("return events;").EndBlock();
    }

    // Only 'input != null' proves the input is supplied. The emitted guard then lets C# pass a nullable reference on, but not a nullable value type.
    static void EnsureNoNarrowedArguments(ProducesSyntax produced, CommandSyntax command, LocatedSlice slice, ApplicationSet applicationSet)
    {
        var required = Names(applicationSet.Events.GetValueOrDefault(produced.Event)?.Properties.Where(property => !property.Type.IsOptional));
        var optional = Names(command.Properties.Where(property => property.Type.IsOptional));
        var nullable = Names(command.Properties.Where(property => property.Type.IsOptional && IsValueType(property.Type, applicationSet)));
        foreach (var mapping in produced.Mappings.Where(mapping => required.Contains(mapping.Property)))
        {
            if (mapping.Source is PathExpressionSyntax path && optional.Contains(path.Path) && TestsPresence(produced.When, path.Path) &&
                (nullable.Contains(path.Path) || !ProvesSupplied(produced.When, path.Path)))
            {
                throw new UnsupportedPresenceProduction(command.Name, string.Join('.', slice.FullPath), produced.Event, mapping.Property, path.Path, mapping.Location);
            }
        }
    }

    static HashSet<string> Names(IEnumerable<PropertySyntax>? properties) =>
        new((properties ?? []).Select(property => property.Name), StringComparer.OrdinalIgnoreCase);

    static bool IsValueType(TypeRefSyntax type, ApplicationSet applicationSet) => TypeResolver.Resolve(type, applicationSet) switch
    {
        { IsCollection: true } => false,
        { Kind: ResolvedTypeKind.Enum } => true,
        { Kind: ResolvedTypeKind.Primitive } primitive => primitive.ClrTypeName != "string",
        _ => false
    };

    static bool TestsPresence(ConditionSyntax? condition, string input) => condition switch
    {
        ComparisonConditionSyntax { LeftExpression: null, Right: LiteralExpressionSyntax { Value: null } } comparison =>
            string.Equals(comparison.Left, input, StringComparison.OrdinalIgnoreCase),
        LogicalConditionSyntax logical => TestsPresence(logical.Left, input) || TestsPresence(logical.Right, input),
        _ => false
    };

    static bool ProvesSupplied(ConditionSyntax? condition, string input) => condition switch
    {
        ComparisonConditionSyntax { Operator: ComparisonOperator.NotEqual, LeftExpression: null, Right: LiteralExpressionSyntax { Value: null } } comparison =>
            string.Equals(comparison.Left, input, StringComparison.OrdinalIgnoreCase),
        LogicalConditionSyntax { Operator: LogicalOperator.And } logical => ProvesSupplied(logical.Left, input) || ProvesSupplied(logical.Right, input),
        _ => false
    };

    static string? ResolveInlineReturnType(string inferred, LocatedSlice slice, ApplicationSet applicationSet, string rootNamespace)
    {
        var name = inferred.StartsWith("global::", StringComparison.Ordinal) ? inferred[8..] : inferred;
        var matches = applicationSet.Slices.Append(slice)
            .SelectMany(declaration => declaration.Slice.Events.Select(@event => (
                Short: Identifiers.ToPascalCase(@event.Name),
                Qualified: $"{SliceNaming.Namespace(rootNamespace, declaration.FullPath)}.{Identifiers.ToPascalCase(@event.Name)}")))
            .Where(candidate => string.Equals(name, candidate.Short, StringComparison.Ordinal) || string.Equals(name, candidate.Qualified, StringComparison.Ordinal))
            .Select(candidate => candidate.Qualified).Distinct(StringComparer.Ordinal).Take(2).ToArray();
        if (matches.Length > 0 && _inlineReturnContracts.ContainsKey(name))
        {
            throw new CSharpImportRejected($"The inferred generated return type '{inferred}' is ambiguous between a modeled event type and a framework contract.");
        }
        if (_inlineReturnContracts.TryGetValue(name, out var contract)) return contract;
        if (matches.Length > 1)
        {
            throw new CSharpImportRejected($"The inferred generated return type '{inferred}' is ambiguous between modeled event types.");
        }
        return matches.Length == 1 ? $"global::{matches[0]}" : null;
    }

    static string WrappedEvent(string eventName, string arguments, string destination) =>
        $"new global::Cratis.Chronicle.EventSequences.EventForEventSourceId({destination}, new {eventName}({arguments}))";

    /// <summary>
    /// Renders the constructor arguments for a produced event. The argument list follows the <b>event's</b>
    /// declared property order — which is why the event is looked up across the whole application set rather than
    /// only the producing slice: a command routinely produces an event another slice declares, and falling back to
    /// the mapping order then constructs it with the wrong number of arguments.
    /// </summary>
    /// <param name="produces">The <c language="csharp">produces</c> declaration to render arguments for.</param>
    /// <param name="command">The command producing the event — the scope a mapping source has to resolve against.</param>
    /// <param name="context">The <see cref="CommandContextAccess"/> rendering what reaches outside the command.</param>
    /// <param name="applicationSet">The <see cref="ApplicationSet"/> to resolve the event and its property types against.</param>
    /// <param name="diagnostics">Collects anything that could not be rendered faithfully.</param>
    /// <returns>The rendered argument list.</returns>
    static string RenderEventArguments(
        ProducesSyntax produces, CommandSyntax command, CommandContextAccess context, ApplicationSet applicationSet, ICollection<string> diagnostics)
    {
        var targetEvent = applicationSet.Events.GetValueOrDefault(produces.Event);
        if (targetEvent is null)
        {
            diagnostics.Add($"Event '{produces.Event}' is not declared in this application — constructed from the mapped values only.");
        }

        var properties = targetEvent?.Properties.ToArray();
        var propertyOrder = properties?.Select(property => property.Name) ?? produces.Mappings.Select(mapping => mapping.Property);

        var arguments = propertyOrder.Select(propertyName =>
        {
            var mapping = produces.Mappings.FirstOrDefault(candidate => string.Equals(candidate.Property, propertyName, StringComparison.OrdinalIgnoreCase));
            if (mapping is null)
            {
                return "default!";
            }

            var declared = properties?.FirstOrDefault(property => string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase));
            return RenderEventArgument(mapping, declared, command, context, applicationSet, diagnostics);
        });

        return string.Join(", ", arguments);
    }

    /// <summary>
    /// Renders one event constructor argument. A string literal assigned to a property typed as an enum concept is
    /// rendered as the enum member rather than the literal — the literal is what the Screenplay author wrote, but it
    /// is not assignable to the type the event declares. A source path the command does not carry is rendered as a
    /// missing value and reported, rather than as an identifier bound to nothing.
    /// </summary>
    /// <param name="mapping">The property mapping to render.</param>
    /// <param name="declared">The declared event property, when the event is known.</param>
    /// <param name="command">The command producing the event.</param>
    /// <param name="context">The <see cref="CommandContextAccess"/> rendering what reaches outside the command.</param>
    /// <param name="applicationSet">The <see cref="ApplicationSet"/> to resolve the property type against.</param>
    /// <param name="diagnostics">Collects anything that could not be rendered faithfully.</param>
    /// <returns>The rendered argument.</returns>
    static string RenderEventArgument(
        PropertyMappingSyntax mapping,
        PropertySyntax? declared,
        CommandSyntax command,
        CommandContextAccess context,
        ApplicationSet applicationSet,
        ICollection<string> diagnostics)
    {
        if (declared is not null && mapping.Source is LiteralExpressionSyntax { Value: string text })
        {
            var resolved = TypeResolver.Resolve(declared.Type, applicationSet);
            if (resolved.Kind == ResolvedTypeKind.Enum)
            {
                return $"{resolved.ClrTypeName}.{Identifiers.ToPascalCase(text)}";
            }
        }

        if (mapping.Source is PathExpressionSyntax path && CommandProperty(path.Path, command) is null)
        {
            diagnostics.Add($"'{mapping.Property}' is mapped from '{path.Path}', which command '{command.Name}' does not carry — rendered as a missing value.");
            return "default!";
        }

        if (mapping.Source is ContextExpressionSyntax contextExpression && Mismatch(contextExpression, declared, applicationSet) is { } mismatch)
        {
            diagnostics.Add(
                $"'{mapping.Property}' is mapped from '$context.{contextExpression.Path}', {mismatch} — rendered as a missing value.");
            return "default!";
        }

        var source = MappedCommandProperty(mapping.Source, command, applicationSet);
        var converted = ConvertCommandProperty(ExpressionRenderer.Render(mapping.Source, context), source?.Type, declared?.Type, applicationSet);
        return ReportCommandPropertyConversion(converted, mapping, diagnostics);
    }

    static string ReportCommandPropertyConversion((string Value, string? Diagnostic) converted, PropertyMappingSyntax mapping, ICollection<string> diagnostics)
    {
        if (converted.Diagnostic is not null)
        {
            diagnostics.Add($"'{mapping.Property}' is mapped from '{((PathExpressionSyntax)mapping.Source).Path}', {converted.Diagnostic} — rendered as a missing value.");
        }

        return converted.Value;
    }

    static (string Value, string? Diagnostic) ConvertCommandProperty(string value, TypeRefSyntax? source, TypeRefSyntax? target, ApplicationSet applicationSet)
    {
        if (source is null || target is null)
        {
            return (value, null);
        }

        if (IsPrimitiveMapping(source, target, applicationSet))
        {
            return (value, null);
        }

        var sourcePrimitive = UnderlyingType(source, applicationSet);
        var targetPrimitive = UnderlyingType(target, applicationSet);
        if (sourcePrimitive is null || targetPrimitive is null)
        {
            return (value, null);
        }

        if (!CanImplicitlyConvertPrimitive(sourcePrimitive, targetPrimitive))
        {
            return ("default!", $"declared as '{source.Name}' — a {sourcePrimitive}, which the event declares as '{target.Name}' — a {targetPrimitive}");
        }

        return (ConvertCompatibleConcept(value, source, target, applicationSet), null);
    }

    // Int to Decimal is the only numeric widening among TypeResolver's supported primitives.
    static bool CanImplicitlyConvertPrimitive(string source, string target) =>
        source == target || (source, target) is ("int", "decimal");

    static bool IsPrimitiveMapping(TypeRefSyntax source, TypeRefSyntax target, ApplicationSet applicationSet) =>
        TypeResolver.Resolve(source, applicationSet).Kind == ResolvedTypeKind.Primitive &&
        TypeResolver.Resolve(target, applicationSet).Kind == ResolvedTypeKind.Primitive;

    static string ConvertCompatibleConcept(string value, TypeRefSyntax source, TypeRefSyntax target, ApplicationSet applicationSet)
    {
        if (source.Name == target.Name)
        {
            return value;
        }

        if (TypeResolver.Resolve(source, applicationSet) is not { Kind: ResolvedTypeKind.Concept, IsCollection: false, IsOptional: false })
        {
            return value;
        }

        if (TypeResolver.Resolve(target, applicationSet) is not { Kind: ResolvedTypeKind.Concept, IsCollection: false } resolvedTarget)
        {
            return value;
        }

        return $"new {resolvedTarget.ClrTypeName}({value}.Value)";
    }

    static PropertySyntax? MappedCommandProperty(ExpressionSyntax expression, CommandSyntax command, ApplicationSet applicationSet)
    {
        if (expression is not PathExpressionSyntax path)
        {
            return null;
        }

        var segments = path.Path.Split('.');
        var property = CommandProperty(segments[0], command);
        foreach (var segment in segments.Skip(1))
        {
            property = CompositeProperty(property, segment, applicationSet);
        }

        return property;
    }

    static PropertySyntax? CompositeProperty(PropertySyntax? property, string name, ApplicationSet applicationSet)
    {
        if (property?.Type is not { IsCollection: false, IsOptional: false } type)
        {
            return null;
        }

        if (!applicationSet.Types.TryGetValue(type.Name, out var composite))
        {
            return null;
        }

        return composite.Properties.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Describes why a context value cannot fill the property the document maps it onto, or <see langword="null"/>
    /// when it can. The runtime carries every one of these as a fixed type — the tenant as a string, the caller's
    /// subject as a string — and a document is free to declare the property it fills as anything, so a
    /// <c language="csharp">Uuid</c> concept fed from a string identifier is a mapping no rendering can honor.
    /// </summary>
    /// <param name="context">The context expression being mapped.</param>
    /// <param name="declared">The declared event property, when the event is known.</param>
    /// <param name="applicationSet">The <see cref="ApplicationSet"/> to resolve the property type against.</param>
    /// <returns>The description, or <see langword="null"/> when the value fits.</returns>
    static string? Mismatch(ContextExpressionSyntax context, PropertySyntax? declared, ApplicationSet applicationSet)
    {
        if (declared is null || CommandContextAccess.ValueTypeOf(context.Path) is not { } value)
        {
            return null;
        }

        var underlying = UnderlyingType(declared.Type, applicationSet);
        return underlying is null || underlying == value
            ? null
            : $"a {value} the runtime supplies, which the event declares as '{declared.Type.Name}' — a {underlying}";
    }

    /// <summary>
    /// Resolves the C# type a declared property ultimately holds — the primitive itself, or the one a concept
    /// wraps. An enum, a composite type or an unresolved name has none.
    /// </summary>
    /// <param name="type">The declared type reference.</param>
    /// <param name="applicationSet">The <see cref="ApplicationSet"/> to resolve against.</param>
    /// <returns>The C# type name, or <see langword="null"/> when the property holds no single primitive.</returns>
    static string? UnderlyingType(TypeRefSyntax type, ApplicationSet applicationSet)
    {
        var resolved = TypeResolver.Resolve(type, applicationSet);
        if (resolved.IsCollection)
        {
            return null;
        }

        return resolved.Kind switch
        {
            ResolvedTypeKind.Primitive => resolved.ClrTypeName,
            ResolvedTypeKind.Concept when applicationSet.Concepts.TryGetValue(type.Name, out var concept) =>
                TypeResolver.Resolve(new TypeRefSyntax(concept.Type, false, false, concept.Location), applicationSet) is
                { Kind: ResolvedTypeKind.Primitive } underlying ? underlying.ClrTypeName : null,
            _ => null,
        };
    }

    static PropertySyntax? CommandProperty(string name, CommandSyntax command) =>
        command.Properties.FirstOrDefault(candidate => string.Equals(candidate.Name, name.Split('.')[0], StringComparison.OrdinalIgnoreCase));

    static string? EnumTypeOfCommandProperty(string path, CommandSyntax command, ApplicationSet applicationSet)
    {
        var property = CommandProperty(path, command);
        if (property is null)
        {
            return null;
        }

        var resolved = TypeResolver.Resolve(property.Type, applicationSet);
        return resolved.Kind == ResolvedTypeKind.Enum ? resolved.ClrTypeName : null;
    }

    static string RenderParameter(PropertySyntax property, string commandName, ApplicationSet applicationSet, ICollection<string> diagnostics)
    {
        var resolved = TypeResolver.Resolve(property.Type, applicationSet);
        var diagnostic = TypeResolver.DescribeIfUnresolved(resolved, $"property '{property.Name}' of command '{commandName}'");
        if (diagnostic is not null)
        {
            diagnostics.Add(diagnostic);
        }

        var prefix = property.IsIdentifier && resolved.Kind != ResolvedTypeKind.Concept ? "[Key] " : string.Empty;
        return $"{prefix}{resolved.ToTypeSyntax()} {Identifiers.ToPascalCase(property.Name)}";
    }
}
