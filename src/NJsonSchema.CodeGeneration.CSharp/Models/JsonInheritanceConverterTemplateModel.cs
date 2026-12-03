//-----------------------------------------------------------------------
// <copyright file="JsonInheritanceConverterTemplateModel.cs" company="NJsonSchema">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// SPDX-License-Identifier: MIT
// <author>Rico Suter, mail@rsuter.com</author>
//-----------------------------------------------------------------------

namespace NJsonSchema.CodeGeneration.CSharp.Models
{
    /// <summary>The JsonInheritanceConverterTemplateModel.</summary>
    public class JsonInheritanceConverterTemplateModel
    {
        private readonly CSharpGeneratorSettings _settings;

        /// <summary>The DateFormatConverterTemplateModel.</summary>
        public JsonInheritanceConverterTemplateModel(CSharpGeneratorSettings settings)
        {
            _settings = settings;
        }

        /// <summary>Gets whether inherited union wrappers need to bind their exact mapped DTO.</summary>
        public bool IncludeOneOfWrapperSupport { get; set; }

        /// <summary>Gets a value indicating whether nullable reference types are enabled.</summary>
        public bool GenerateNullableReferenceTypes => _settings.GenerateNullableReferenceTypes;

        /// <summary>Gets a value indicating whether to use System.Text.Json</summary>
        public bool UseSystemTextJson => _settings.JsonLibrary == CSharpJsonLibrary.SystemTextJson;

        /// <summary>Gets a value indicating whether to use System.Text.Json polymorphic serialization</summary>
        public bool UseSystemTextJsonPolymorphicSerialization => _settings.JsonPolymorphicSerializationStyle == CSharpJsonPolymorphicSerializationStyle.SystemTextJson;
    }
}
