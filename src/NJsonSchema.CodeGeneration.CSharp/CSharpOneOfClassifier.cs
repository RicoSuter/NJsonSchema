//-----------------------------------------------------------------------
// <copyright file="CSharpOneOfClassifier.cs" company="NJsonSchema">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// SPDX-License-Identifier: MIT
//-----------------------------------------------------------------------

using System.Linq;
using NJsonSchema.References;

namespace NJsonSchema.CodeGeneration.CSharp
{
    internal static class CSharpOneOfClassifier
    {
        private const int MaxDepth = 64;

        internal sealed class Selection(JsonSchema schema, bool allowsNull, string? discriminator = null,
            IReadOnlyDictionary<string, JsonSchema>? mapping = null, bool wrapper = false, JsonSchema? unionSchema = null,
            bool inheritedWrapper = false)
        {
            public JsonSchema Schema { get; } = schema;
            public bool AllowsNull { get; } = allowsNull;
            public string? Discriminator { get; } = discriminator;
            public IReadOnlyDictionary<string, JsonSchema>? Mapping { get; } = mapping;
            public bool IsWrapper { get; } = wrapper;
            public JsonSchema? UnionSchema { get; } = unionSchema;
            public bool IsInheritedWrapper { get; } = inheritedWrapper;
        }

        internal static JsonSchema Dereference(JsonSchema schema, string? hint)
        {
            var visited = new HashSet<JsonSchema>();
            while (true)
            {
                if (!visited.Add(schema) || visited.Count >= MaxDepth)
                {
                    throw Unsupported(hint, "a reference chain is cyclic or exceeds the supported depth");
                }

                if (schema.Reference is { } reference)
                {
                    if (IsUnion(schema))
                    {
                        var keyword = schema.OneOf.Count != 0 ? "oneOf" : "anyOf";
                        throw Unsupported(hint, $"{keyword} next to a $ref is not supported", keyword);
                    }

                    schema = reference;
                    continue;
                }

                if (((IJsonReferenceBase)schema).ReferencePath != null)
                {
                    throw Unsupported(hint, "a schema reference is unresolved");
                }

                var alias = GetCompositionAlias(schema);
                if (alias != null && HasReferenceAtEnd(alias, hint))
                {
                    if (HasSiblingConstraints(schema, allowAnyOf: true, allowAllOf: true))
                    {
                        throw Unsupported(hint, "constraints next to a composition reference cannot be represented by the generated type");
                    }

                    schema = alias;
                    continue;
                }

                return schema;
            }
        }

        private static JsonSchema? GetCompositionAlias(JsonSchema schema) =>
            schema.Type == JsonObjectType.None && schema.Properties.Count == 0 && schema.OneOf.Count == 0 &&
            schema.AllOf.Count + schema.AnyOf.Count == 1
                ? schema.AllOf.Concat(schema.AnyOf).First()
                : null;

        private static bool HasReferenceAtEnd(JsonSchema schema, string? hint)
        {
            var visited = new HashSet<JsonSchema>();
            while (true)
            {
                if (schema.Reference != null)
                {
                    return true;
                }
                if (GetCompositionAlias(schema) is not { } inner)
                {
                    return false;
                }
                if (!visited.Add(schema) || visited.Count >= MaxDepth)
                {
                    throw Unsupported(hint, "a composition reference is cyclic or exceeds the supported depth");
                }
                schema = inner;
            }
        }

        internal static bool IsUnion(JsonSchema schema) => schema.OneOf.Count != 0 || schema.AnyOf.Count > 1;

        internal static Selection Classify(JsonSchema schema, string? hint)
        {
            var visited = new HashSet<JsonSchema>();
            var allowsNull = MatchesNull(schema, hint, [], [], 0);
            while (schema.OneOf.Count != 0)
            {
                if (!visited.Add(schema) || visited.Count >= MaxDepth)
                {
                    throw Unsupported(hint, "a oneOf chain is cyclic or exceeds the supported depth");
                }

                if (HasSiblingConstraints(schema))
                {
                    throw Unsupported(hint, "constraints next to oneOf cannot be represented by the generated type");
                }

                var branches = schema.OneOf.Select(value => Dereference(value, hint)).ToArray();
                var members = branches.Where(static value => !IsNullOnly(value)).ToArray();
                var explicitNull = branches.Length - members.Length;
                if (members.Length == 0 || explicitNull > 1 || members.Distinct().Count() != members.Length)
                {
                    throw Unsupported(hint, "oneOf must contain distinct alternatives and at least one non-null alternative");
                }

                if (members.Length > 1)
                {
                    var selection = SelectPolymorphic(schema, members, allowsNull, hint);
                    if (!HasOnlyRedundantDiscriminatorProperty(schema, selection, members, hint))
                    {
                        throw Unsupported(hint, "properties next to oneOf must repeat the discriminator schema inherited by every alternative");
                    }

                    return selection;
                }

                if (schema.Properties.Count != 0)
                {
                    throw Unsupported(hint, "properties next to a single non-null oneOf alternative cannot be represented by the generated type");
                }

                if (schema.Type.IsObject() && (members[0].Type & ~JsonObjectType.Null) is not (JsonObjectType.None or JsonObjectType.Object))
                {
                    throw Unsupported(hint, "an object constraint conflicts with a non-object alternative");
                }

                schema = members[0];
            }

            return schema.AnyOf.Count > 1 ? ClassifyAnyOf(schema, allowsNull, hint) : new Selection(schema, allowsNull);
        }

        private static bool MatchesNull(JsonSchema schema, string? hint, Dictionary<JsonSchema, bool> cache,
            HashSet<JsonSchema> active, int depth)
        {
            if (AllowsNull(schema))
            {
                return true;
            }

            schema = Dereference(schema, hint);
            if (cache.TryGetValue(schema, out var result))
            {
                return result;
            }
            if (depth >= MaxDepth || !active.Add(schema))
            {
                throw Unsupported(hint, "a union branch is cyclic or exceeds the supported depth");
            }

            bool BranchMatches(JsonSchema branch) => MatchesNull(branch, hint, cache, active, depth + 1);
            result = AllowsNull(schema) || (schema.OneOf.Count != 0
                ? schema.OneOf.Where(BranchMatches).Take(2).Count() == 1
                : schema.AnyOf.Any(BranchMatches));
            active.Remove(schema);
            cache.Add(schema, result);
            return result;
        }

        private static Selection ClassifyAnyOf(JsonSchema schema, bool allowsNull, string? hint)
        {
            if (HasSiblingConstraints(schema, allowAnyOf: true) || schema.Properties.Count != 0)
            {
                throw Unsupported(hint, "constraints next to anyOf cannot be represented by the generated type", "anyOf");
            }

            var members = schema.AnyOf.Select(branch => Dereference(branch, hint)).ToArray();
            var memberSet = new HashSet<JsonSchema>(members);
            if (memberSet.Count != members.Length || members.Any(member => !IsObjectAlternative(member)))
            {
                throw Unsupported(hint, "anyOf must contain distinct object DTO alternatives", "anyOf");
            }

            if (schema.DiscriminatorObject is not { } discriminator || !TryReadMapping(discriminator, memberSet, hint, out var mapping))
            {
                throw Unsupported(hint, "object alternatives must have a complete, unambiguous discriminator mapping", "anyOf");
            }

            var inheritedWrapper = false;
            foreach (var pair in mapping)
            {
                var ancestry = GetAncestry(pair.Value, hint, "anyOf");
                if (!HasRequiredStringDiscriminator(ancestry, discriminator.PropertyName!, pair.Key))
                {
                    throw Unsupported(hint, "each mapped variant must have a required string discriminator consistent with its mapping key", "anyOf");
                }

                inheritedWrapper |= ancestry.Any(part => GetOwnDiscriminator(part) != null);
            }

            return new Selection(schema, allowsNull,
                discriminator.PropertyName, mapping, wrapper: true, inheritedWrapper: inheritedWrapper);
        }

        private static Selection SelectPolymorphic(JsonSchema union, JsonSchema[] members, bool allowsNull, string? hint)
        {
            var ancestries = members.Select(member => GetAncestry(member, hint)).ToArray();
            var memberSet = new HashSet<JsonSchema>(members);
            var nearestBase = ancestries[0].FirstOrDefault(candidate => ancestries.All(ancestry => ancestry.Contains(candidate)));
            var local = union.DiscriminatorObject;
            var baseAncestry = nearestBase != null ? GetAncestry(nearestBase, hint) : null;
            var inherited = baseAncestry?.Select(GetOwnDiscriminator).FirstOrDefault(static item => item != null);
            if (nearestBase != null && inherited != null &&
                (local == null || string.Equals(local.PropertyName, inherited.PropertyName, StringComparison.Ordinal)) &&
                TryReadMapping(inherited, memberSet, hint, out var baseMapping) &&
                (local == null || TryReadMapping(local, memberSet, hint, out var localMapping) && SameMapping(baseMapping, localMapping)) &&
                HasRequiredStringDiscriminator(baseAncestry!, inherited.PropertyName!, null) &&
                ancestries.All(ancestry => ancestry.TakeWhile(item => item != nearestBase)
                    .All(static item => GetOwnDiscriminator(item) == null)) &&
                baseMapping.All(pair => HasRequiredStringDiscriminator(GetAncestry(pair.Value, hint), inherited.PropertyName!, pair.Key)))
            {
                return new Selection(nearestBase, allowsNull, inherited.PropertyName, baseMapping, unionSchema: union);
            }

            if (local == null || !TryReadMapping(local, memberSet, hint, out var wrapperMapping))
            {
                throw Unsupported(hint, "object alternatives must have a complete, unambiguous discriminator mapping");
            }

            if (!wrapperMapping.All(pair => HasRequiredStringDiscriminator(GetAncestry(pair.Value, hint), local.PropertyName!, pair.Key)))
            {
                throw Unsupported(hint, "each mapped variant must have a required string discriminator consistent with its mapping key");
            }

            // A wrapper must delegate to a plain DTO, not another hierarchy's discriminator converter.
            if (ancestries.Any(ancestry => ancestry.Any(static item => GetOwnDiscriminator(item) != null)))
            {
                throw Unsupported(hint, "a restricted inherited union cannot safely reuse its hierarchy converter");
            }

            return new Selection(union, allowsNull, local.PropertyName, wrapperMapping, wrapper: true);
        }

        private static bool HasOnlyRedundantDiscriminatorProperty(JsonSchema union, Selection selection,
            JsonSchema[] members, string? hint)
        {
            if (union.Properties.Count == 0)
            {
                return true;
            }

            if (union.Properties.Count != 1 || selection.Discriminator is not { } name ||
                !union.Properties.TryGetValue(name, out var property) || property.Reference == null ||
                property.Properties.Count != 0 || HasSiblingConstraints(property) || property.OneOf.Count != 0 || property.Default != null)
            {
                return false;
            }

            // A reference to exactly the same discriminator schema adds no property constraint.
            // Do not infer equivalence from similarly shaped or independently declared schemas.
            var discriminatorSchema = Dereference(property, hint);
            return members.All(member => GetDiscriminatorPropertyScopes(GetAncestry(member, hint))
                .Any(part => part.Properties.TryGetValue(name, out var memberProperty) &&
                    Dereference(memberProperty, hint) == discriminatorSchema));
        }

        // Match the class template's emitted converter, including an inline allOf fragment.
        internal static OpenApiDiscriminator? GetOwnDiscriminator(JsonSchema schema) => schema.ActualDiscriminatorObject;

        internal static bool IsOrInherits(JsonSchema schema, JsonSchema parent, string? hint)
        {
            var visited = new HashSet<JsonSchema>();
            while (schema != null)
            {
                if (schema == parent)
                {
                    return true;
                }

                if (!visited.Add(schema) || visited.Count >= MaxDepth)
                {
                    throw Unsupported(hint, "allOf inheritance is cyclic or exceeds the supported depth");
                }

                schema = schema.InheritedSchema!;
            }

            return false;
        }

        private static List<JsonSchema> GetAncestry(JsonSchema schema, string? hint, string keyword = "oneOf")
        {
            var result = new List<JsonSchema>();
            while (true)
            {
                if (result.Count >= MaxDepth || result.Contains(schema))
                {
                    throw Unsupported(hint, "allOf inheritance is cyclic or exceeds the supported depth", keyword);
                }

                if (!IsObjectAlternative(schema))
                {
                    throw Unsupported(hint, "each non-null alternative and parent must be an object DTO", keyword);
                }

                result.Add(schema);
                if (schema.AllOf.Count == 0)
                {
                    return result;
                }

                var parents = schema.AllOf.Where(static item => item.Reference != null).ToArray();
                if (parents.Length > 1 || parents.Length == 0 && schema.AllOf.Count != 1)
                {
                    throw Unsupported(hint, "allOf must have one unambiguous class parent", keyword);
                }

                var parent = parents.Length == 1 ? parents[0] : schema.AllOf.First();
                if (schema.AllOf.Count > 2 || schema.AllOf.Any(item => item != parent &&
                    ((item.Type & ~JsonObjectType.Null) is not (JsonObjectType.None or JsonObjectType.Object) ||
                     item.AllOf.Count != 0 || item.AnyOf.Count != 0 || item.OneOf.Count != 0 || item.Not != null || item.IsEnumeration)))
                {
                    throw Unsupported(hint, "allOf contains an unsupported sibling of the inheritance reference", keyword);
                }

                schema = Dereference(parent, hint);
            }
        }

        private static bool TryReadMapping(OpenApiDiscriminator discriminator, HashSet<JsonSchema> members, string? hint,
            out SortedDictionary<string, JsonSchema> mapping)
        {
            mapping = new SortedDictionary<string, JsonSchema>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(discriminator.PropertyName) ||
                discriminator.PropertyName is "$type" or "$ref" or "$id" or "$values" || discriminator.Mapping.Count != members.Count)
            {
                return false;
            }

            var mapped = new HashSet<JsonSchema>();
            foreach (var pair in discriminator.Mapping)
            {
                var target = Dereference(pair.Value, hint);
                if (!members.Contains(target) || !mapped.Add(target) || target.IsAbstract)
                {
                    return false;
                }

                mapping.Add(pair.Key, target);
            }

            return true;
        }

        internal static bool SameMapping(IReadOnlyDictionary<string, JsonSchema> left, IReadOnlyDictionary<string, JsonSchema> right) =>
            left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var target) && target == pair.Value);

        private static bool HasRequiredStringDiscriminator(List<JsonSchema> ancestry, string key, string? value)
        {
            var isRequired = false;
            var hasProperty = false;
            foreach (var schema in GetDiscriminatorPropertyScopes(ancestry))
            {
                isRequired |= schema.RequiredProperties.Contains(key);
                if (!schema.Properties.TryGetValue(key, out var property))
                {
                    continue;
                }

                hasProperty = true;
                var type = Dereference(property, key);
                if (type.Type != JsonObjectType.String || property.IsNullableRaw == true || AllowsNull(type) ||
                    (value != null && type.IsEnumeration && !type.Enumeration.Contains(value)))
                {
                    return false;
                }
            }

            return isRequired && hasProperty;
        }

        private static IEnumerable<JsonSchema> GetDiscriminatorPropertyScopes(List<JsonSchema> ancestry) =>
            ancestry.SelectMany(static item => new[] { item }.Concat(item.AllOf.Where(static part => part.Reference == null)));

        private static bool IsObjectAlternative(JsonSchema schema) =>
            (schema.Type == JsonObjectType.None || (schema.Type & ~JsonObjectType.Null) == JsonObjectType.Object) &&
            (schema.Properties.Count != 0 || schema.AllOf.Count != 0 || schema.DiscriminatorObject != null) &&
            schema.OneOf.Count == 0 && schema.AnyOf.Count == 0 && !schema.IsEnumeration;

        internal static bool IsNullOnly(JsonSchema schema) =>
            schema.Not == null && schema.AllOf.Count == 0 && schema.OneOf.Count == 0 && schema.AnyOf.Count == 0 &&
            (schema.Type == JsonObjectType.Null && (!schema.IsEnumeration || schema.Enumeration.Contains(null)) ||
             schema.Enumeration.Count == 1 && schema.Enumeration.Contains(null) &&
             (schema.Type == JsonObjectType.None || schema.Type.IsNull()));

        internal static bool AllowsNull(JsonSchema schema) => schema.Type.IsNull() || schema.IsNullableRaw == true ||
            schema.Enumeration.Contains(null) || schema.ExtensionData?.TryGetValue("nullable", out var value) == true &&
            bool.TryParse(value?.ToString(), out var nullable) && nullable;

        private static bool HasSiblingConstraints(JsonSchema schema, bool allowAnyOf = false, bool allowAllOf = false) =>
            (schema.Type & ~JsonObjectType.Null) is not (JsonObjectType.None or JsonObjectType.Object) ||
            (!allowAllOf && schema.AllOf.Count != 0) || (!allowAnyOf && schema.AnyOf.Count != 0) || schema.Not != null || schema.IsEnumeration ||
            schema.RequiredProperties.Count != 0 || schema.PatternProperties.Count != 0 ||
            schema.AdditionalPropertiesSchema != null || !schema.AllowAdditionalProperties || schema.Format != null ||
            schema.MinProperties != 0 || schema.MaxProperties != 0 || schema.MinItems != 0 || schema.MaxItems != 0 ||
            schema.MinLength != null || schema.MaxLength != null || schema.Pattern != null || schema.MultipleOf != null ||
            schema.Minimum != null || schema.Maximum != null || schema.ExclusiveMinimum != null || schema.ExclusiveMaximum != null;

        internal static InvalidOperationException Unsupported(string? hint, string reason, string keyword = "oneOf") => new(
            $"Unsupported C# {keyword} '{(string.IsNullOrWhiteSpace(hint) ? "<inline>" : hint)}': {reason}. " +
            "Use distinct object variants with explicit discriminator mappings, or select Legacy oneOf resolution.");
    }
}
