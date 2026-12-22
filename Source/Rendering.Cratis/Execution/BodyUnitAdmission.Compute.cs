// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis.CSharp;

namespace Cratis.Stage.Rendering.Cratis.Execution;

internal static partial class BodyUnitAdmission
{
    internal static (SemanticTypedContextDescriptor? Descriptor, BodyComputeShape? Shape, string? Body, BodyUnitEntry? Refusal) AdmitCompute(
        SemanticApplicationContext context, SemanticImplementationRequirement requirement)
    {
        var candidates = context.Application.Workflows.SelectMany(workflow => workflow.Nodes
            .Where(node => node.Kind == SemanticWorkflowNodeKind.Compute && node.RequirementId == requirement.RequirementId)
            .Select(node => (Workflow: workflow, Node: node))).Take(2).ToArray();
        if (candidates.Length != 1 || !ValidEnvelope(requirement))
        {
            return (null, null, null, Refuse(
                requirement,
                "STAGE-ESM-021",
                "The compute requirement has no unique workflow node or has an unsupported envelope or language."));
        }

        var (workflow, node) = candidates[0];
        var descriptors = context.Request.TypedContextDescriptors
            .Where(descriptor => descriptor.RequirementId == requirement.RequirementId).ToArray();
        if (WorkflowComputeAdmission.TriggerRefusal(workflow, node, descriptors.Length) is { } triggers)
        {
            return (null, null, null, Refuse(requirement, "STAGE-ESM-021", triggers));
        }
        if (!SemanticTypedContextAdmission.HasComputeDescriptor(descriptors, requirement) || descriptors[0].Compute is not { } result)
        {
            return (null, null, null, Refuse(
                requirement,
                "STAGE-ESM-021",
                $"Workflow '{workflow.Name}' node '{node.Name}' has no wrapper-ready compute descriptor."));
        }
        if (ComputeNameRefusal(result) is { } names)
        {
            return (null, null, null, Refuse(
                requirement,
                "STAGE-ESM-021",
                $"Workflow '{workflow.Name}' node '{node.Name}' has invalid C# compute names: {names}."));
        }
        if (result.Outlets is [var only] && only != "next")
        {
            return (null, null, null, Refuse(
                requirement,
                "STAGE-ESM-021",
                $"Workflow '{workflow.Name}' node '{node.Name}' declares only outlet '{only}'; a single outlet must be 'next'."));
        }

        if (node.Returns.Length != result.Returns.Length || !node.Returns.Zip(result.Returns).All(pair =>
                pair.First.Name == pair.Second.Name && pair.First.Type == pair.Second.Type.ModelType))
        {
            return (null, null, null, Refuse(
                requirement,
                "STAGE-ESM-021",
                $"Workflow '{workflow.Name}' node '{node.Name}' has no wrapper-ready compute descriptor."));
        }
        if (node.Returns.FirstOrDefault(field => field.Type.IsCollection) is { } collection)
        {
            return (null, null, null, Refuse(
                requirement,
                "STAGE-ESM-021",
                $"Workflow '{workflow.Name}' node '{node.Name}' returns collection field '{collection.Name}'; compute collection returns are not supported."));
        }

        var diagnostics = ImmutableArray.CreateBuilder<ArtifactRenderDiagnostic>();
        if (!SemanticImplementationAdmission.TryGetVerifiedBody(
                context.Request,
                requirement.RequirementId,
                requirement.Source?.SemanticId ?? context.Application.Id,
                diagnostics,
                out var body))
        {
            return (null, null, null, Refuse(requirement, diagnostics[0].Code, diagnostics[0].Message));
        }
        var descriptor = descriptors[0];
        var earlier = descriptor.Members.Where(member => member.Source.Kind == SemanticContextSourceKinds.NodeResult)
            .Select(member => (member.Name, Path: member.Source.Path.Split('/'))).ToArray();
        if (earlier.Any(member => member.Path.Length != 2))
        {
            return (null, null, null, Refuse(
                requirement,
                "STAGE-ESM-021",
                $"Workflow '{workflow.Name}' node '{node.Name}' has an unbound earlier result field."));
        }

        var shape = new BodyComputeShape(
            workflow.Name,
            node.Name,
            descriptor.Members.Any(member => member.Source.Kind == SemanticContextSourceKinds.TriggerFact),
            [.. earlier.Select(member => new BodyComputeInput(member.Name, member.Path[0], member.Path[1]))],
            result.Outlets,
            [.. node.Returns.Select(field => new BodyComputeReturn(field.Name, field.Type))]);
        return (descriptor, BindReturnTypes(context, shape), body, null);
    }

    internal static string ComputeIdentifier(string name) =>
        string.Concat(name.EnumerateRunes().Where(rune => Rune.GetUnicodeCategory(rune) != UnicodeCategory.Format));

    static BodyComputeShape BindReturnTypes(SemanticApplicationContext context, BodyComputeShape shape)
    {
        var concepts = ImmutableDictionary.CreateBuilder<string, BodyComputeConcept>(StringComparer.Ordinal);
        var composites = ImmutableDictionary.CreateBuilder<string, ImmutableDictionary<string, SemanticTypeReference>>(StringComparer.Ordinal);
        var pending = new Stack<SemanticTypeReference>(shape.Returns.Select(field => field.Type));
        while (pending.TryPop(out var type))
        {
            var id = type.Target.ToString();
            if (type.Kind == SemanticTypeReferenceKind.Concept && !concepts.ContainsKey(id))
            {
                var concept = context.Concepts[type.Target];
                concepts.Add(id, new(concept.Primitive, concept.Values));
            }
            if (type.Kind == SemanticTypeReferenceKind.CompositeType && !composites.ContainsKey(id))
            {
                // Keep references by identity and register each definition before visiting its members.
                var properties = context.Types[type.Target].Properties;
                composites.Add(id, properties.ToImmutableDictionary(property => property.Id.ToString(), property => property.Type, StringComparer.Ordinal));
                foreach (var property in properties) pending.Push(property.Type);
            }
        }
        return shape with
        {
            UsesLongWholeNumbers = context.Request.Model.SemanticVersion.IsAtLeast(SemanticVersion.V8),
            Concepts = concepts.ToImmutable(),
            Composites = composites.ToImmutable()
        };
    }

    static string? ComputeNameRefusal(SemanticComputeResultDescriptor result) => result.Outlets.IsDefaultOrEmpty || result.Returns.IsDefault
        ? "the descriptor is missing its outlet or returns declaration"
        : InvalidNames(result.Outlets) ?? InvalidNames(result.Returns.Select(field => field.Name));

    static string? InvalidNames(IEnumerable<string> names)
    {
        var distinct = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (string.IsNullOrEmpty(name) || name[0] == '@' || name.Contains('\\') || !name.IsNormalized(NormalizationForm.FormC) ||
                (!SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None))
            {
                return $"'{name}' is not an NFC C# identifier";
            }
            var identifier = ComputeIdentifier(name);
            if (!distinct.TryAdd(identifier, name)) return $"'{distinct[identifier]}' and '{name}' denote the same C# identifier";
        }
        return null;
    }
}
