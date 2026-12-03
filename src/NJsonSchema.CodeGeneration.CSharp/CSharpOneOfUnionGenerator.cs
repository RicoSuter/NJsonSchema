//-----------------------------------------------------------------------
// <copyright file="CSharpOneOfUnionGenerator.cs" company="NJsonSchema">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// SPDX-License-Identifier: MIT
//-----------------------------------------------------------------------

using System.Linq;
using System.Text;

namespace NJsonSchema.CodeGeneration.CSharp
{
    internal static class CSharpOneOfUnionGenerator
    {
        internal static CodeArtifact Generate(string typeName, string accessModifier, string discriminator,
            IReadOnlyDictionary<string, string> mapping, bool generateNullableReferenceTypes = false)
        {
            if (discriminator is "$type" or "$ref" or "$id" or "$values")
            {
                throw new InvalidOperationException($"Cannot generate oneOf wrapper '{typeName}': its discriminator is reserved by Newtonsoft.Json metadata handling.");
            }

            // The artifact can render in either the client namespace or a separate contracts namespace.
            var typeIdentifiers = new HashSet<string>(mapping.Values.Select(name => name.TrimStart('@')), StringComparer.Ordinal);
            var wrapperIdentifier = typeName.TrimStart('@');
            if (mapping.Count < 2 || typeIdentifiers.Count != mapping.Count || !typeIdentifiers.Add(wrapperIdentifier))
            {
                throw new InvalidOperationException($"Cannot generate oneOf wrapper '{typeName}': expected distinct DTO types for every discriminator value.");
            }

            string MemberName(string name) => wrapperIdentifier == name ? name + "_" : name;
            string NestedTypeName(string name)
            {
                while (!typeIdentifiers.Add(name))
                {
                    name += "_";
                }

                return name;
            }

            var members = mapping.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => (Key: ConversionUtilities.ConvertToStringLiteral(pair.Key, "\"", "\""), Type: pair.Value))
                .ToArray();
            var converter = NestedTypeName("OneOfJsonConverter");
            var payloadWriter = NestedTypeName("PayloadWriter");
            var tryGet = MemberName("TryGet");
            var valueField = MemberName("_value");
            var keyField = MemberName("_key");
            var discriminatorLiteral = ConversionUtilities.ConvertToStringLiteral(discriminator, "\"", "\"");
            var nullable = generateNullableReferenceTypes ? "?" : string.Empty;
            var builder = new StringBuilder();

            builder.Append((string)$$"""
                [global::Newtonsoft.Json.JsonConverter(typeof({{typeName}}.{{converter}}))]
                {{accessModifier}} sealed partial class {{typeName}}
                {
                    private readonly object {{valueField}};
                    private readonly string {{keyField}};
                """).AppendLine();

            foreach (var member in members)
            {
                builder.AppendLine().Append((string)$$"""
                    public {{typeName}}({{member.Type}} value)
                    {
                        if (value == null)
                            throw new global::System.ArgumentNullException(nameof(value));
                        if (value.GetType() != typeof({{member.Type}}))
                            throw new global::System.ArgumentException("The value must have the exact mapped DTO type.", nameof(value));

                        {{valueField}} = value;
                        {{keyField}} = {{member.Key}};
                    }

                    public static implicit operator {{typeName}}({{member.Type}} value)
                        => new {{typeName}}(value);

                    public bool {{tryGet}}(out {{member.Type}}{{nullable}} value)
                    {
                        value = {{keyField}} == {{member.Key}} ? ({{member.Type}}){{valueField}} : null;
                        return value != null;
                    }
                """).AppendLine();
            }

            builder.AppendLine().Append((string)$$"""
                    private sealed class {{converter}} : global::Newtonsoft.Json.JsonConverter
                    {
                        private const string Discriminator = {{discriminatorLiteral}};

                        public {{converter}}() { }

                        public override bool CanConvert(global::System.Type objectType) => objectType == typeof({{typeName}});

                        public override object{{nullable}} ReadJson(global::Newtonsoft.Json.JsonReader reader, global::System.Type objectType, object{{nullable}} existingValue, global::Newtonsoft.Json.JsonSerializer serializer)
                        {
                            if (reader.TokenType == global::Newtonsoft.Json.JsonToken.Null)
                                return null;

                            // Leave date-like discriminators as strings. Preserve the caller's FloatParseHandling:
                            // Decimal preserves high precision, while Double has a wider representable range.
                            var dateParseHandling = reader.DateParseHandling;
                            global::Newtonsoft.Json.Linq.JObject payload;
                            try
                            {
                                reader.DateParseHandling = global::Newtonsoft.Json.DateParseHandling.None;
                                payload = global::Newtonsoft.Json.Linq.JObject.Load(reader, new global::Newtonsoft.Json.Linq.JsonLoadSettings
                                {
                                    DuplicatePropertyNameHandling = global::Newtonsoft.Json.Linq.DuplicatePropertyNameHandling.Error
                                });
                            }
                            finally
                            {
                                reader.DateParseHandling = dateParseHandling;
                            }

                            var discriminator = ReadDiscriminator(payload);
                            RejectTypeOrReferenceMetadata(payload);

                            // Replay the buffered object so DTO converters still see the caller's date and float token settings.
                            using (var text = new global::System.IO.StringReader(payload.ToString(global::Newtonsoft.Json.Formatting.None)))
                            using (var replay = new global::Newtonsoft.Json.JsonTextReader(text)
                            {
                                Culture = reader.Culture,
                                DateFormatString = reader.DateFormatString,
                                DateParseHandling = dateParseHandling,
                                DateTimeZoneHandling = reader.DateTimeZoneHandling,
                                FloatParseHandling = reader.FloatParseHandling,
                                MaxDepth = reader.MaxDepth
                            })
                            {
                                switch (discriminator)
                                {
                """).AppendLine();

            foreach (var member in members)
            {
                builder.Append("                    case ").Append(member.Key).Append(": return new ").Append(typeName)
                    .Append("(ReadVariant<").Append(member.Type).AppendLine(">(replay, serializer));");
            }

            builder.Append((string)$$"""
                                    default: throw new global::Newtonsoft.Json.JsonSerializationException("Unknown oneOf discriminator value.");
                                }
                            }
                        }

                        private static T ReadVariant<T>(global::Newtonsoft.Json.JsonReader reader, global::Newtonsoft.Json.JsonSerializer serializer) where T : class
                        {
                            var value = serializer.Deserialize<T>(reader);
                            if (value == null || value.GetType() != typeof(T))
                                throw new global::Newtonsoft.Json.JsonSerializationException("The serializer did not return the exact mapped oneOf DTO type.");

                            return value;
                        }

                        public override void WriteJson(global::Newtonsoft.Json.JsonWriter writer, object{{nullable}} value, global::Newtonsoft.Json.JsonSerializer serializer)
                        {
                            if (value == null)
                            {
                                writer.WriteNull();
                                return;
                            }

                            var union = ({{typeName}})value;
                            using (var buffer = new {{payloadWriter}}())
                            {
                                serializer.Serialize(buffer, union.{{valueField}});
                                if (!(buffer.Token is global::Newtonsoft.Json.Linq.JObject payload))
                                    throw new global::Newtonsoft.Json.JsonSerializationException("A oneOf DTO must serialize to a JSON object.");

                                var discriminator = ReadDiscriminator(payload);
                                if (discriminator != union.{{keyField}})
                                    throw new global::Newtonsoft.Json.JsonSerializationException("The DTO discriminator does not match the selected oneOf alternative.");

                                RejectTypeOrReferenceMetadata(payload);
                                payload.WriteTo(writer);
                            }
                        }

                        private static string ReadDiscriminator(global::Newtonsoft.Json.Linq.JObject payload)
                        {
                            foreach (var property in payload.Properties())
                            {
                                // Json.NET DTO binding falls back to case-insensitive matching. Do not let a
                                // differently cased property override the discriminator after branch selection.
                                if (property.Name != Discriminator && global::System.String.Equals(property.Name, Discriminator, global::System.StringComparison.OrdinalIgnoreCase))
                                    throw new global::Newtonsoft.Json.JsonSerializationException("The oneOf discriminator name must match its exact casing.");
                            }

                            var token = payload[Discriminator];
                            if (token is global::Newtonsoft.Json.Linq.JValue scalar && scalar.Type == global::Newtonsoft.Json.Linq.JTokenType.String && scalar.Value is string key)
                                return key;

                            throw new global::Newtonsoft.Json.JsonSerializationException("The oneOf payload must contain its required string discriminator.");
                        }

                        private static void RejectTypeOrReferenceMetadata(global::Newtonsoft.Json.Linq.JObject payload)
                        {
                            foreach (var token in payload.Descendants())
                            {
                                if (token is global::Newtonsoft.Json.Linq.JProperty property &&
                                    (property.Name == "$type" || property.Name == "$ref" || property.Name == "$id" || property.Name == "$values"))
                                {
                                    throw new global::Newtonsoft.Json.JsonSerializationException("Unexpected Json.NET metadata on a oneOf value.");
                                }
                            }
                        }

                        private sealed class {{payloadWriter}} : global::Newtonsoft.Json.Linq.JTokenWriter
                        {
                            public override void WritePropertyName(string name)
                            {
                                // JTokenWriter normally replaces duplicate properties. Reject them at the DTO root.
                                if (Top == 1 && Token is global::Newtonsoft.Json.Linq.JObject payload && payload.Property(name) != null)
                                    throw new global::Newtonsoft.Json.JsonSerializationException("The oneOf payload contains a duplicate property.");

                                base.WritePropertyName(name);
                            }
                        }
                    }
                }
                """);

            return new CodeArtifact(typeName, CodeArtifactType.Class, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Contract, builder.ToString());
        }
    }
}
