//-----------------------------------------------------------------------
// <copyright file="CSharpGenerator.cs" company="NJsonSchema">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// SPDX-License-Identifier: MIT
// <author>Rico Suter, mail@rsuter.com</author>
//-----------------------------------------------------------------------

using System.Linq;
using NJsonSchema.CodeGeneration.CSharp.Models;

namespace NJsonSchema.CodeGeneration.CSharp
{
    /// <summary>The CSharp code generator.</summary>
    public class CSharpGenerator : GeneratorBase
    {
        private readonly CSharpTypeResolver _resolver;

        /// <summary>Initializes a new instance of the <see cref="CSharpGenerator"/> class.</summary>
        /// <param name="rootObject">The root object to search for all JSON Schemas.</param>
        public CSharpGenerator(object rootObject)
            : this(rootObject, new CSharpGeneratorSettings())
        {
        }

        /// <summary>Initializes a new instance of the <see cref="CSharpGenerator"/> class.</summary>
        /// <param name="rootObject">The root object to search for all JSON Schemas.</param>
        /// <param name="settings">The generator settings.</param>
        public CSharpGenerator(object rootObject, CSharpGeneratorSettings settings)
            : this(rootObject, settings, new CSharpTypeResolver(settings))
        {
        }

        /// <summary>Initializes a new instance of the <see cref="CSharpGenerator"/> class.</summary>
        /// <param name="rootObject">The root object to search for all JSON Schemas.</param>
        /// <param name="settings">The generator settings.</param>
        /// <param name="resolver">The resolver.</param>
        public CSharpGenerator(object rootObject, CSharpGeneratorSettings settings, CSharpTypeResolver resolver)
            : base(rootObject, resolver, settings)
        {
            _resolver = resolver;
            Settings = settings;
        }

        /// <summary>Gets the generator settings.</summary>
        public CSharpGeneratorSettings Settings { get; }

        /// <inheritdoc />
        public override IEnumerable<CodeArtifact> GenerateTypes(JsonSchema schema, string? typeNameHint)
        {
            _resolver.RegisterSchemaUsages([schema], schema.Definitions.Values);
            return base.GenerateTypes(schema, typeNameHint);
        }

        /// <inheritdoc />
        public override IEnumerable<CodeArtifact> GenerateTypes()
        {
            if (RootObject is JsonSchema)
            {
                _resolver.RegisterSchemaUsages([], _resolver.Types.Keys);
            }
            var priorStrictMappings = _resolver.StrictOneOfMappingCount;
            var baseArtifacts = base.GenerateTypes();
            if (_resolver.StrictOneOfMappingCount != priorStrictMappings)
            {
                // Model construction discovers property/item unions while it registers their types.
                // Re-emit with all strict mappings available, including bases rendered before a later property.
                baseArtifacts = base.GenerateTypes();
            }
            _resolver.ValidateStrictOneOfHierarchies();
            var artifacts = new List<CodeArtifact>();

            if (baseArtifacts.Any(r => r.Code.Contains("JsonInheritanceConverter")))
            {
                if (Settings.ExcludedTypeNames?.Contains("JsonInheritanceAttribute") != true)
                {
                    var template = Settings.TemplateFactory.CreateTemplate("CSharp", "JsonInheritanceAttribute", new JsonInheritanceConverterTemplateModel(Settings));
                    artifacts.Add(new CodeArtifact("JsonInheritanceAttribute", CodeArtifactType.Class, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Utility, template));
                }

                if (Settings.ExcludedTypeNames?.Contains("JsonInheritanceConverter") != true)
                {
                    var model = new JsonInheritanceConverterTemplateModel(Settings)
                    {
                        IncludeOneOfWrapperSupport = _resolver.HasInheritedUnionWrappers
                    };
                    var template = Settings.TemplateFactory.CreateTemplate("CSharp", "JsonInheritanceConverter", model);
                    artifacts.Add(new CodeArtifact("JsonInheritanceConverter", CodeArtifactType.Class, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Utility, template));
                }
            }

            const string strictConverter = CSharpTypeResolver.StrictInheritanceConverterName;
            const string oneOfBuffer = CSharpTypeResolver.OneOfBufferName;
            if (baseArtifacts.Any(r => r.Code.Contains("typeof(" + strictConverter + ")") || r.Code.Contains(oneOfBuffer + ".")))
            {
                AddOneOfUtility(strictConverter, oneOfBuffer);
            }

            const string strictSystemTextJsonConverter = CSharpTypeResolver.StrictSystemTextJsonConverterName;
            if (baseArtifacts.Any(r => r.Code.Contains("typeof(" + strictSystemTextJsonConverter + "<")))
            {
                AddOneOfUtility(strictSystemTextJsonConverter, strictSystemTextJsonConverter + "Attribute");
            }

            if (baseArtifacts.Any(r => r.Code.Contains("DateFormatConverter")))
            {
                if (Settings.ExcludedTypeNames?.Contains("DateFormatConverter") != true)
                {
                    var template = Settings.TemplateFactory.CreateTemplate("CSharp", "DateFormatConverter", new DateFormatConverterTemplateModel(Settings));
                    artifacts.Add(new CodeArtifact("DateFormatConverter", CodeArtifactType.Class, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Utility, template));
                }
            }

            return baseArtifacts.Concat(artifacts);

            void AddOneOfUtility(string name, string companionName)
            {
                if (Settings.ExcludedTypeNames?.Contains(name) == true)
                {
                    return;
                }

                if (_resolver.Types.Values.Any(typeName => typeName == name || typeName == companionName))
                {
                    throw CSharpOneOfClassifier.Unsupported(name, "a custom type name conflicts with oneOf serialization support");
                }

                var template = Settings.TemplateFactory.CreateTemplate("CSharp", name, new JsonInheritanceConverterTemplateModel(Settings));
                artifacts.Add(new CodeArtifact(name, CodeArtifactType.Class, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Utility, template));
            }
        }

        /// <inheritdoc />
        protected override string GenerateFile(IEnumerable<CodeArtifact> artifacts)
        {
            var model = new FileTemplateModel
            {
                Namespace = Settings.Namespace ?? string.Empty,
                GenerateNullableReferenceTypes = Settings.GenerateNullableReferenceTypes,
                TypesCode = artifacts.Concatenate()
            };

            var template = Settings.TemplateFactory.CreateTemplate("CSharp", "File", model);
            return ConversionUtilities.TrimWhiteSpaces(template.Render());
        }

        /// <summary>Generates the type.</summary>
        /// <param name="schema">The schema.</param>
        /// <param name="typeNameHint">The type name hint.</param>
        /// <returns>The code.</returns>
        protected override CodeArtifact GenerateType(JsonSchema schema, string typeNameHint)
        {
            var typeName = _resolver.GetOrGenerateTypeName(schema, typeNameHint);

            if (_resolver.GetUnionWrapper(schema) is { } union)
            {
                var mapping = union.Mapping!.ToDictionary(static pair => pair.Key,
                    pair => _resolver.GetOrGenerateTypeName(pair.Value, pair.Value.Title), StringComparer.Ordinal);
                return union.IsInheritedWrapper
                    ? CSharpOneOfUnionGenerator.GenerateInherited(typeName, Settings.TypeAccessModifier,
                        union.Discriminator!, mapping, Settings.GenerateNullableReferenceTypes)
                    : CSharpOneOfUnionGenerator.Generate(typeName, Settings.TypeAccessModifier,
                        union.Discriminator!, mapping, Settings.GenerateNullableReferenceTypes);
            }

            if (schema.IsEnumeration)
            {
                return GenerateEnum(schema, typeName);
            }
            else
            {
                return GenerateClass(schema, typeName);
            }
        }

        private CodeArtifact GenerateClass(JsonSchema schema, string typeName)
        {
            var model = new ClassTemplateModel(typeName, Settings, _resolver, schema, RootObject);

            RenamePropertyWithSameNameAsClass(typeName, model._properties);

            var template = Settings.TemplateFactory.CreateTemplate("CSharp", "Class", model);
            return new CodeArtifact(typeName, model.BaseClassName, CodeArtifactType.Class, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Contract, template);
        }

        private static void RenamePropertyWithSameNameAsClass(string typeName, List<PropertyModel> properties)
        {
            PropertyModel? propertyWithSameNameAsClass = null;
            for (var i = 0; i < properties.Count; i++)
            {
                var p = properties[i];
                if (p.PropertyName == typeName)
                {
                    propertyWithSameNameAsClass = p;
                    break;
                }
            }

            if (propertyWithSameNameAsClass != null)
            {
                var number = 1;
                var candidate = typeName + number;
                while (properties.Exists(p => p.PropertyName == candidate))
                {
                    number++;
                    candidate = typeName + number;
                }

                propertyWithSameNameAsClass.PropertyName += number;
            }
        }

        private CodeArtifact GenerateEnum(JsonSchema schema, string typeName)
        {
            var model = new EnumTemplateModel(typeName, schema, Settings);
            var template = Settings.TemplateFactory.CreateTemplate("CSharp", "Enum", model);
            return new CodeArtifact(typeName, CodeArtifactType.Enum, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Contract, template);
        }
    }
}
