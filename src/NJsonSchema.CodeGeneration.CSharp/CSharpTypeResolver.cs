//-----------------------------------------------------------------------
// <copyright file="CSharpTypeResolver.cs" company="NJsonSchema">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// SPDX-License-Identifier: MIT
// <author>Rico Suter, mail@rsuter.com</author>
//-----------------------------------------------------------------------

using System.Linq;

namespace NJsonSchema.CodeGeneration.CSharp
{
    /// <summary>Manages the generated types and converts JSON types to CSharp types. </summary>
    public class CSharpTypeResolver : TypeResolverBase
    {
        private readonly Dictionary<JsonSchema, CSharpOneOfClassifier.Selection> _oneOfSelections = [];
        private readonly Dictionary<JsonSchema, CSharpOneOfClassifier.Selection> _strictOneOfMappings = [];
        internal const string StrictInheritanceConverterName = "JsonOneOfInheritanceConverter";
        internal const string StrictSystemTextJsonConverterName = "JsonOneOfSystemTextJsonConverter";
        internal const string OneOfBufferName = "JsonOneOfBuffer";

        private readonly List<CSharpOneOfClassifier.Selection> _inlineUnions = [];
        private readonly List<CSharpOneOfClassifier.Selection> _namedUnions = [];
        private readonly Dictionary<JsonSchema, string> _namedUnionSchemas = [];
        private readonly HashSet<JsonSchema> _ordinaryTypeUsages = [];

        /// <summary>Initializes a new instance of the <see cref="CSharpTypeResolver"/> class.</summary>
        /// <param name="settings">The generator settings.</param>
        public CSharpTypeResolver(CSharpGeneratorSettings settings)
            : this(settings, null)
        {
        }

        /// <summary>Initializes a new instance of the <see cref="CSharpTypeResolver"/> class.</summary>
        /// <param name="settings">The generator settings.</param>
        /// <param name="exceptionSchema">The exception type schema.</param>
        public CSharpTypeResolver(CSharpGeneratorSettings settings, JsonSchema? exceptionSchema)
            : base(settings)
        {
            Settings = settings;
            ExceptionSchema = exceptionSchema;
            if (settings.OneOfResolutionMode == CSharpOneOfResolutionMode.Polymorphic)
            {
                if (settings.JsonLibrary == CSharpJsonLibrary.NewtonsoftJson)
                {
                    ReserveTypeName(StrictInheritanceConverterName);
                    ReserveTypeName(OneOfBufferName);
                }
                else
                {
                    ReserveTypeName(StrictSystemTextJsonConverterName);
                    ReserveTypeName(StrictSystemTextJsonConverterName + "Attribute");
                }
            }
        }

        /// <summary>Gets the exception schema.</summary>
        public JsonSchema? ExceptionSchema { get; }

        /// <summary>Gets the generator settings.</summary>
        public CSharpGeneratorSettings Settings { get; }

        /// <summary>Resolves and possibly generates the specified schema.</summary>
        /// <param name="schema">The schema.</param>
        /// <param name="isNullable">Specifies whether the given type usage is nullable.</param>
        /// <param name="typeNameHint">The type name hint to use when generating the type and the type name is missing.</param>
        /// <returns>The type name.</returns>
        public override string Resolve(JsonSchema schema, bool isNullable, string? typeNameHint)
        {
            return Resolve(schema, isNullable, typeNameHint, true);
        }

        /// <summary>Resolves and possibly generates the specified schema.</summary>
        /// <param name="schema">The schema.</param>
        /// <param name="isNullable">Specifies whether the given type usage is nullable.</param>
        /// <param name="typeNameHint">The type name hint to use when generating the type and the type name is missing.</param>
        /// <param name="checkForExistingSchema">Checks whether a named schema is already registered.</param>
        /// <returns>The type name.</returns>
        public string Resolve(JsonSchema schema, bool isNullable, string? typeNameHint, bool checkForExistingSchema)
        {
            if (schema == null)
            {
                throw new ArgumentNullException(nameof(schema));
            }

            // Primitive schemas (no new type)
            if (Settings.GenerateOptionalPropertiesAsNullable &&
                schema is JsonSchemaProperty property &&
                !property.IsRequired)
            {
                isNullable = true;
            }

            var selection = SelectUnion(schema, typeNameHint);
            if (selection != null)
            {
                isNullable |= selection.AllowsNull || CSharpOneOfClassifier.AllowsNull(schema);
                var wrapperNullable = Settings.GenerateNullableReferenceTypes && isNullable ? "?" : string.Empty;
                if (selection.IsWrapper)
                {
                    return GetOrGenerateTypeName(selection.Schema, typeNameHint) + wrapperNullable;
                }

                schema = selection.Schema;
            }

            schema = GetResolvableSchema(schema);

            if (selection?.Mapping == null && checkForExistingSchema && Settings.OneOfResolutionMode == CSharpOneOfResolutionMode.Polymorphic)
            {
                var ordinaryType = schema.ActualSchema;
                if (UsesStrictInheritanceConverter(ordinaryType))
                {
                    throw OrdinaryBaseConflict(typeNameHint);
                }

                _ordinaryTypeUsages.Add(ordinaryType);
            }

            if (schema == ExceptionSchema)
            {
                return "System.Exception";
            }

            var markAsNullableType = Settings.GenerateNullableReferenceTypes && isNullable;

            if (schema.ActualTypeSchema.IsAnyType &&
                schema.ActualDiscriminator == null &&
                schema.InheritedSchema == null && // not in inheritance hierarchy
                schema.AllOf.Count == 0 &&
                !Types.ContainsKey(schema) &&
                !schema.HasReference)
            {
                return markAsNullableType ? Settings.AnyType + "?" : Settings.AnyType;
            }

            var type = schema.ActualTypeSchema.Type;
            if (type == JsonObjectType.None && schema.ActualTypeSchema.IsEnumeration)
            {
                type = schema.ActualTypeSchema.Enumeration.All(v => v is int)
                    ? JsonObjectType.Integer
                    : JsonObjectType.String;
            }

            if (type.IsNumber())
            {
                return ResolveNumber(schema.ActualTypeSchema, isNullable);
            }

            if (type.IsInteger() && !schema.ActualTypeSchema.IsEnumeration)
            {
                return ResolveInteger(schema.ActualTypeSchema, isNullable, typeNameHint);
            }

            if (type.IsBoolean())
            {
                return ResolveBoolean(isNullable);
            }


            var nullableReferenceType = markAsNullableType ? "?" : string.Empty;

            if (schema.IsBinary)
            {
                return "byte[]" + nullableReferenceType;
            }

            if (type.IsString() && !schema.ActualTypeSchema.IsEnumeration)
            {
                return ResolveString(schema.ActualTypeSchema, isNullable, typeNameHint);
            }

            // Type generating schemas

            if (schema.Type.IsArray())
            {
                return ResolveArrayOrTuple(schema) + nullableReferenceType;
            }

            if (schema.IsDictionary)
            {
                return ResolveDictionary(schema) + nullableReferenceType;
            }

            if (schema.ActualTypeSchema.IsEnumeration)
            {
                return GetOrGenerateTypeName(schema, typeNameHint) + (isNullable ? "?" : string.Empty);
            }

            return GetOrGenerateTypeName(schema, typeNameHint) + nullableReferenceType;
        }

        /// <summary>Records usage sites before selecting C# union contracts.</summary>
        /// <param name="roots">Schemas used directly by the consuming application, such as operation bodies.</param>
        /// <param name="definitions">Declared schemas whose properties can also contain usage sites.</param>
        public void RegisterSchemaUsages(IEnumerable<JsonSchema> roots, IEnumerable<JsonSchema> definitions)
        {
            if (Settings.OneOfResolutionMode != CSharpOneOfResolutionMode.Polymorphic)
            {
                return;
            }

            var discovered = new HashSet<JsonSchema>();
            var pending = new Stack<(JsonSchema Schema, bool IsUsage)>();
            foreach (var definition in definitions)
            {
                pending.Push((definition, false));
            }
            foreach (var root in roots)
            {
                pending.Push((root, true));
            }

            while (pending.Count != 0)
            {
                var (schema, isUsage) = pending.Pop();
                schema = CSharpOneOfClassifier.Dereference(schema, null);
                if (isUsage)
                {
                    if (!CSharpOneOfClassifier.IsUnion(schema))
                    {
                        _ordinaryTypeUsages.Add(schema);
                    }
                    else if (schema.OneOf.Count == 1 || schema.OneOf.Any(CSharpOneOfClassifier.IsNullOnly))
                    {
                        var selection = CSharpOneOfClassifier.Classify(schema, null);
                        if (selection.Mapping == null)
                        {
                            _ordinaryTypeUsages.Add(selection.Schema);
                        }
                    }
                }
                if (!discovered.Add(schema))
                {
                    continue;
                }

                foreach (var property in schema.Properties.Values)
                {
                    pending.Push((property, true));
                }
                foreach (var item in schema.Items.Concat(schema.PatternProperties.Values))
                {
                    pending.Push((item, true));
                }
                if (schema.Item != null)
                {
                    pending.Push((schema.Item, true));
                }
                if (schema.AdditionalPropertiesSchema != null)
                {
                    pending.Push((schema.AdditionalPropertiesSchema, true));
                }
                foreach (var branch in schema.AllOf.Concat(schema.AnyOf).Concat(schema.OneOf))
                {
                    pending.Push((branch, false));
                }
            }
            // A caller can supply a resolver that already registered component schemas. Reclassify
            // unions that formerly used the base now that ordinary usage sites are known.
            if (Settings.JsonLibrary == CSharpJsonLibrary.NewtonsoftJson)
            {
                var overlappingBases = new HashSet<JsonSchema>(_strictOneOfMappings.Keys.Where(parent =>
                    _ordinaryTypeUsages.Any(usage => SharesHierarchy(usage, parent, null))));
                foreach (var parent in overlappingBases)
                {
                    _strictOneOfMappings.Remove(parent);
                }
                var affected = _oneOfSelections.Where(entry => !entry.Value.IsWrapper &&
                    overlappingBases.Contains(entry.Value.Schema)).Select(static entry => entry.Key).ToArray();
                foreach (var schema in affected)
                {
                    _oneOfSelections.Remove(schema);
                }
                foreach (var schema in affected)
                {
                    if (_namedUnionSchemas.TryGetValue(schema, out var typeName))
                    {
                        var selection = SelectUnion(schema, typeName)!;
                        var name = _namedUnionSchemas.TryGetValue(selection.Schema, out var ownerName) ? ownerName : typeName;
                        GetOrGenerateTypeName(selection.Schema, name);
                    }
                }
            }
        }

        /// <inheritdoc />
        public override void RegisterSchemaDefinitions(IDictionary<string, JsonSchema> definitions) =>
            RegisterSchemaDefinitions(definitions, null);

        /// <summary>Registers definitions and discovers ordinary usages before choosing C# union representations.</summary>
        /// <param name="definitions">The named schemas in the document.</param>
        /// <param name="roots">The schemas used directly by the consuming application, such as operation bodies.</param>
        public void RegisterSchemaDefinitions(IDictionary<string, JsonSchema> definitions, IEnumerable<JsonSchema>? roots)
        {
            if (Settings.OneOfResolutionMode != CSharpOneOfResolutionMode.Polymorphic || definitions == null)
            {
                base.RegisterSchemaDefinitions(definitions!);
                return;
            }

            // Reserve real component names before a union or reference alias can name one of them.
            var components = definitions.Select(pair => (pair.Key, Original: pair.Value,
                Target: CSharpOneOfClassifier.Dereference(pair.Value, pair.Key))).ToArray();
            foreach (var component in components.Where(static component => !CSharpOneOfClassifier.IsUnion(component.Target)))
            {
                var schema = component.Target.ActualSchema;
                if (IsDefinitionTypeSchema(schema))
                {
                    GetOrGenerateTypeName(schema, component.Key);
                }
            }

            foreach (var component in components.Where(static component => CSharpOneOfClassifier.IsUnion(component.Target) && component.Target == component.Original))
            {
#if NET8_0_OR_GREATER
                _namedUnionSchemas.TryAdd(component.Target, component.Key);
#else
                if (!_namedUnionSchemas.ContainsKey(component.Target))
                {
                    _namedUnionSchemas.Add(component.Target, component.Key);
                }
#endif
            }

            if (roots != null)
            {
                RegisterSchemaUsages(roots, definitions.Values.Concat(Types.Keys));
            }

            var selections = components.Where(static component => CSharpOneOfClassifier.IsUnion(component.Target))
                .Select(component => (component.Key, component.Original, Selection: SelectUnion(component.Target, component.Key)!))
                .OrderByDescending(static component => component.Original == component.Selection.Schema);
            foreach (var component in selections)
            {
                if (component.Selection.Mapping != null || IsDefinitionTypeSchema(component.Selection.Schema))
                {
                    GetOrGenerateTypeName(component.Selection.Schema, component.Key);
                }
            }
        }

        /// <inheritdoc />
        public override JsonSchema RemoveNullability(JsonSchema schema)
        {
            return SelectUnion(schema, null)?.Schema ?? base.RemoveNullability(schema);
        }

        /// <summary>Determines whether a schema is a binary response in the selected C# resolution mode.</summary>
        /// <param name="schema">The original schema.</param>
        /// <param name="typeNameHint">The type name used in any diagnostic.</param>
        /// <returns>Whether the C# generator should treat the result as binary.</returns>
        public bool IsBinaryResponseSchema(JsonSchema schema, string? typeNameHint)
        {
            var selection = SelectUnion(schema, typeNameHint);
            if (selection?.Schema.IsBinary == true)
            {
                throw CSharpOneOfClassifier.Unsupported(typeNameHint, "binary response schemas cannot be modeled through oneOf");
            }

            return selection == null && schema.ActualTypeSchema.IsBinary;
        }

        /// <summary>Determines nullability using the same schema projection as C# type resolution.</summary>
        public bool IsNullable(JsonSchema schema, string? hint = null)
        {
            var selection = SelectUnion(schema, hint);
            if (selection == null)
            {
                return schema.IsNullable(Settings.SchemaType);
            }

            return selection.AllowsNull || CSharpOneOfClassifier.AllowsNull(schema) ||
                (Settings.SchemaType == SchemaType.Swagger2 && schema is JsonSchemaProperty { IsRequired: false });
        }

        internal JsonSchema GetPropertyTypeSchema(JsonSchema schema, string hint)
        {
            var selection = SelectUnion(schema, hint);
            return selection == null ? schema.ActualTypeSchema : selection.Schema;
        }

        internal bool HasInheritedUnionWrappers => _oneOfSelections.Values.Any(static selection => selection.IsInheritedWrapper);

        internal int StrictOneOfMappingCount => _strictOneOfMappings.Count;

        internal void ValidateStrictOneOfHierarchies()
        {
            foreach (var type in Types)
            {
                foreach (var baseType in _strictOneOfMappings.Keys)
                {
                    if (type.Key != baseType && type.Key.AllOf.Count != 0 &&
                        CSharpOneOfClassifier.IsOrInherits(type.Key, baseType, type.Value) &&
                        (CSharpOneOfClassifier.GetOwnDiscriminator(type.Key) != null || _strictOneOfMappings.ContainsKey(type.Key)))
                    {
                        throw CSharpOneOfClassifier.Unsupported(type.Value,
                            "a descendant declares a converter that would override the common base's strict discriminator mapping");
                    }
                }
            }
        }


        internal bool TryGetStrictOneOfMapping(JsonSchema schema, out IReadOnlyDictionary<string, JsonSchema> mapping)
        {
            _strictOneOfMappings.TryGetValue(schema, out var selection);
            mapping = selection?.Mapping!;
            return mapping != null;
        }

        internal string? GetStrictOneOfDiscriminator(JsonSchema schema) =>
            _strictOneOfMappings.TryGetValue(schema, out var selection) ? selection.Discriminator : null;

        internal CSharpOneOfClassifier.Selection? GetUnionWrapper(JsonSchema schema)
        {
            return _oneOfSelections.TryGetValue(schema, out var selection) && selection.IsWrapper ? selection : null;
        }

        private bool UsesStrictInheritanceConverter(JsonSchema schema) =>
            _strictOneOfMappings.Keys.Any(parent => SharesHierarchy(schema, parent, null));

        private static bool SharesHierarchy(JsonSchema usage, JsonSchema parent, string? hint) =>
            CSharpOneOfClassifier.IsOrInherits(usage, parent, hint) || CSharpOneOfClassifier.IsOrInherits(parent, usage, hint);

        private static InvalidOperationException OrdinaryBaseConflict(string? hint) => CSharpOneOfClassifier.Unsupported(hint,
            "the base or a descendant is also used outside the union, so a class-level converter would also change ordinary use");

        private CSharpOneOfClassifier.Selection? SelectUnion(JsonSchema usage, string? hint)
        {
            if (Settings.OneOfResolutionMode != CSharpOneOfResolutionMode.Polymorphic)
            {
                return null;
            }

            var schema = CSharpOneOfClassifier.Dereference(usage, hint);
            if (!CSharpOneOfClassifier.IsUnion(schema))
            {
                return null;
            }

            if (_oneOfSelections.TryGetValue(schema, out var previous))
            {
                return previous;
            }

            var selection = CSharpOneOfClassifier.Classify(schema, hint);
            if (selection.UnionSchema is { } inheritedUnion &&
                Settings.JsonLibrary == CSharpJsonLibrary.NewtonsoftJson &&
                _ordinaryTypeUsages.Any(usage => SharesHierarchy(usage, selection.Schema, hint)))
            {
                selection = new CSharpOneOfClassifier.Selection(inheritedUnion, selection.AllowsNull,
                    selection.Discriminator, selection.Mapping, wrapper: true, inheritedWrapper: true);
            }

            if (selection.Mapping is { } mapping)
            {
                if (selection.IsWrapper)
                {
                    if (Settings.JsonLibrary != CSharpJsonLibrary.NewtonsoftJson)
                    {
                        throw CSharpOneOfClassifier.Unsupported(hint, "typed union wrappers currently require Newtonsoft.Json",
                            selection.Schema.AnyOf.Count > 1 ? "anyOf" : "oneOf");
                    }

                    if (schema != selection.Schema)
                    {
                        // Keep the inner wrapper's own nullability, not that of an enclosing oneOf.
                        var inner = SelectUnion(selection.Schema, hint)!;
                        var enclosing = new CSharpOneOfClassifier.Selection(inner.Schema, selection.AllowsNull,
                            inner.Discriminator, inner.Mapping, wrapper: true, inheritedWrapper: inner.IsInheritedWrapper);
                        _oneOfSelections[schema] = enclosing;
                        return enclosing;
                    }

                    if (!_namedUnionSchemas.ContainsKey(selection.Schema))
                    {
                        bool Matches(CSharpOneOfClassifier.Selection candidate) => candidate.Discriminator == selection.Discriminator &&
                            candidate.IsInheritedWrapper == selection.IsInheritedWrapper &&
                            CSharpOneOfClassifier.SameMapping(candidate.Mapping!, mapping);

                        var compatible = _namedUnions.Find(Matches) ?? _inlineUnions.Find(Matches);
                        if (compatible != null)
                        {
                            selection = new CSharpOneOfClassifier.Selection(compatible.Schema, selection.AllowsNull,
                                compatible.Discriminator, compatible.Mapping, wrapper: true, inheritedWrapper: selection.IsInheritedWrapper);
                        }
                        else
                        {
                            _inlineUnions.Add(selection);
                        }
                    }
                    else
                    {
                        // Preserve distinct component identities for named unions, but reuse them for equivalent inline usages.
                        _namedUnions.Add(selection);
                    }
                }
                else
                {
                    if (_ordinaryTypeUsages.Any(usage => CSharpOneOfClassifier.IsOrInherits(usage, selection.Schema, hint)))
                    {
                        throw OrdinaryBaseConflict(hint);
                    }

                    _strictOneOfMappings[selection.Schema] = selection;
                }
            }

            _oneOfSelections[schema] = selection;
            return selection;
        }

        /// <summary>Checks whether the given schema should generate a type.</summary>
        /// <param name="schema">The schema.</param>
        /// <returns>True if the schema should generate a type.</returns>
        protected override bool IsDefinitionTypeSchema(JsonSchema schema)
        {
            if ((schema.IsDictionary && !Settings.InlineNamedDictionaries) ||
                (schema.IsArray && !Settings.InlineNamedArrays) ||
                (schema.IsTuple && !Settings.InlineNamedTuples))
            {
                return true;
            }

            return base.IsDefinitionTypeSchema(schema);
        }

        private string ResolveString(JsonSchema schema, bool isNullable, string? typeNameHint)
        {
            var nullableReferenceType = Settings.GenerateNullableReferenceTypes && isNullable ? "?" : string.Empty;

            if (schema.Format == JsonFormatStrings.Date)
            {
                return isNullable && Settings.DateType?.ToLowerInvariant() != "string"
                    ? Settings.DateType + "?"
                    : Settings.DateType + nullableReferenceType;
            }

            if (schema.Format == JsonFormatStrings.DateTime)
            {
                return isNullable && Settings.DateTimeType?.ToLowerInvariant() != "string"
                    ? Settings.DateTimeType + "?"
                    : Settings.DateTimeType + nullableReferenceType;
            }

            if (schema.Format == JsonFormatStrings.Time)
            {
                return isNullable && Settings.TimeType?.ToLowerInvariant() != "string"
                    ? Settings.TimeType + "?"
                    : Settings.TimeType + nullableReferenceType;
            }

            if (schema.Format is JsonFormatStrings.Duration or JsonFormatStrings.TimeSpan)
            {
                return isNullable && Settings.TimeSpanType?.ToLowerInvariant() != "string"
                    ? Settings.TimeSpanType + "?"
                    : Settings.TimeSpanType + nullableReferenceType;
            }

            if (schema.Format == JsonFormatStrings.Uri)
            {
                return "System.Uri" + nullableReferenceType;
            }

#pragma warning disable 618 // used to resolve type from schemas generated with previous version of the library

            if (schema.Format is JsonFormatStrings.Guid or JsonFormatStrings.Uuid)
            {
                return isNullable ? "System.Guid?" : "System.Guid";
            }

            if (schema.Format is JsonFormatStrings.Base64 or JsonFormatStrings.Byte)
            {
                return "byte[]" + nullableReferenceType;
            }

#pragma warning restore 618

            return "string" + nullableReferenceType;
        }

        private static string ResolveBoolean(bool isNullable)
        {
            return isNullable ? "bool?" : "bool";
        }

        private string ResolveInteger(JsonSchema schema, bool isNullable, string? typeNameHint)
        {
            if (schema.Format == JsonFormatStrings.Byte)
            {
                return isNullable ? "byte?" : "byte";
            }

            if (schema.Format is JsonFormatStrings.Long or "long")
            {
                return isNullable ? "long?" : "long";
            }

            if (schema.Format is JsonFormatStrings.ULong or "ulong")
            {
                return isNullable ? "ulong?" : "ulong";
            }

            if (schema.Format == JsonFormatStrings.Integer)
            {
                return isNullable ? "int?" : "int";
            }

            if (schema.Minimum.HasValue || schema.Maximum.HasValue)
            {
                if (string.IsNullOrEmpty(schema.Format) && schema.Type == JsonObjectType.Integer)
                {
                    // If min/max is defined and not compatible with int32 => use int64
                    if (schema.Minimum < int.MinValue ||
                        schema.Minimum > int.MaxValue ||
                        schema.Maximum < int.MinValue ||
                        schema.Maximum > int.MaxValue)
                    {
                        return isNullable ? "long?" : "long";
                    }
                }
            }

            var integerType = Settings.IntegerType;
            if (string.IsNullOrWhiteSpace(integerType))
            {
                integerType = "int";
            }

            return isNullable ? integerType + "?" : integerType;
        }

        private string ResolveNumber(JsonSchema schema, bool isNullable)
        {
            var numberType = schema.Format switch
            {
                JsonFormatStrings.Decimal => Settings.NumberDecimalType,
                JsonFormatStrings.Double => Settings.NumberDoubleType,
                JsonFormatStrings.Float => Settings.NumberFloatType,
                _ => Settings.NumberType
            };

            if (string.IsNullOrWhiteSpace(numberType))
            {
                numberType = "double";
            }

            return isNullable ? numberType + "?" : numberType;
        }

        private string ResolveArrayOrTuple(JsonSchema schema)
        {
            if (schema.Item != null)
            {
                var itemTypeNameHint = (schema as JsonSchemaProperty)?.Name;
                var itemType = Resolve(schema.Item, IsNullable(schema.Item, itemTypeNameHint), itemTypeNameHint);
                return $"{Settings.ArrayType}<{itemType}>";
            }

            if (schema.Items != null && schema.Items.Count > 0)
            {
                var tupleTypes = schema.Items
                    .Select(i => Resolve(i, IsNullable(i), null))
                    .ToArray();

                return $"System.Tuple<{string.Join(", ", tupleTypes)}>";
            }

            return Settings.ArrayType + "<object>";
        }

        private string ResolveDictionary(JsonSchema schema)
        {
            var valueType = Settings.OneOfResolutionMode == CSharpOneOfResolutionMode.Polymorphic && schema.AdditionalPropertiesSchema is { } value
                ? Resolve(value, IsNullable(value), null)
                : ResolveDictionaryValueType(schema, "object");
            var keyType = ResolveDictionaryKeyType(schema, "string");
            return $"{Settings.DictionaryType}<{keyType}, {valueType}>";
        }
    }
}