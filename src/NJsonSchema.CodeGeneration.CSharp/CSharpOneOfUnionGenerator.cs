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
            => GenerateCore(typeName, accessModifier, discriminator, mapping, generateNullableReferenceTypes, inherited: false);

        internal static CodeArtifact GenerateInherited(string typeName, string accessModifier, string discriminator,
            IReadOnlyDictionary<string, string> mapping, bool generateNullableReferenceTypes)
            => GenerateCore(typeName, accessModifier, discriminator, mapping, generateNullableReferenceTypes, inherited: true);

        private static CodeArtifact GenerateCore(string typeName, string accessModifier, string discriminator,
            IReadOnlyDictionary<string, string> mapping, bool generateNullableReferenceTypes, bool inherited)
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
                .Select(pair => (Key: ConversionUtilities.ConvertToStringLiteral(pair.Key, "\"", "\""),
                    Type: pair.Value, Handler: "on" + pair.Value.TrimStart('@')))
                .ToArray();
            var converter = NestedTypeName("OneOfJsonConverter");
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

            var match = MemberName("Match");
            var resultType = NestedTypeName("TResult");
            AppendMatch(returnsValue: true);
            AppendMatch(returnsValue: false);

            void AppendMatch(bool returnsValue)
            {
                var signature = returnsValue ? $"{resultType} {match}<{resultType}>" : $"void {match}";
                builder.AppendLine().Append("    public ").Append(signature).AppendLine("(");
                for (var i = 0; i < members.Length; i++)
                {
                    var member = members[i];
                    var callback = returnsValue
                        ? $"global::System.Func<{member.Type}, {resultType}>"
                        : $"global::System.Action<{member.Type}>";
                    builder.Append("        ").Append(callback).Append(' ').Append(member.Handler)
                        .AppendLine(i == members.Length - 1 ? ")" : ",");
                }

                builder.AppendLine("    {");
                foreach (var member in members)
                {
                    builder.Append("        if (").Append(member.Handler).AppendLine(" == null)");
                    builder.Append("            throw new global::System.ArgumentNullException(nameof(").Append(member.Handler).AppendLine("));");
                }

                builder.AppendLine().Append("        switch (").Append(keyField).AppendLine(")");
                builder.AppendLine("        {");
                foreach (var member in members)
                {
                    builder.Append("            case ").Append(member.Key).AppendLine(":");
                    builder.Append(returnsValue ? "                return " : "                ");
                    builder.Append(member.Handler).Append("((").Append(member.Type).Append(')').Append(valueField).AppendLine(");");
                    if (!returnsValue)
                    {
                        builder.AppendLine("                return;");
                    }
                }

                builder.AppendLine("            default:");
                builder.AppendLine("                throw new global::System.InvalidOperationException(\"The union has no mapped variant.\");");
                builder.AppendLine("        }").AppendLine("    }");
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

                            using (JsonOneOfBuffer.EnterRead())
                                return ReadObject(reader, serializer);
                        }

                        private static object ReadObject(global::Newtonsoft.Json.JsonReader reader, global::Newtonsoft.Json.JsonSerializer serializer)
                        {
                            // Leave date-like discriminators as strings. Preserve the caller's FloatParseHandling:
                            // Decimal preserves high precision, while Double has a wider representable range.
                            var dateParseHandling = reader.DateParseHandling;
                            global::Newtonsoft.Json.Linq.JObject payload;
                            try
                            {
                                reader.DateParseHandling = global::Newtonsoft.Json.DateParseHandling.None;
                                payload = JsonOneOfBuffer.Load(reader);
                            }
                            finally
                            {
                                reader.DateParseHandling = dateParseHandling;
                            }

                            var discriminator = ReadDiscriminator(payload);
                            RejectTypeOrReferenceMetadata(payload);

                            switch (discriminator)
                            {
                """).AppendLine();

            foreach (var member in members)
            {
                builder.Append("                case ").Append(member.Key).Append(": return new ").Append(typeName)
                    .Append("(ReadVariant<").Append(member.Type).AppendLine(">(payload, reader, serializer));");
            }

            builder.Append((string)$$"""
                                default: throw new global::Newtonsoft.Json.JsonSerializationException("Unknown oneOf discriminator value.");
                            }
                        }

                        private static T ReadVariant<T>(global::Newtonsoft.Json.Linq.JObject payload, global::Newtonsoft.Json.JsonReader reader, global::Newtonsoft.Json.JsonSerializer serializer) where T : class
                        {
                """).AppendLine();

            if (inherited)
            {
                builder.AppendLine("""
                            var contract = serializer.ContractResolver.ResolveContract(typeof(T));
                            using (var suppression = SuppressInheritanceConverter(contract, reading: true))
                            {
                                // A wire-only discriminator is not input to the DTO contract (including extension data).
                                if (suppression != null && !HasDiscriminatorMember(contract))
                                    payload.Remove(Discriminator);

                                return DeserializeVariant<T>(payload, reader, serializer);
                            }
                        }

                        private static bool HasDiscriminatorMember(global::Newtonsoft.Json.Serialization.JsonContract contract)
                        {
                            var member = (contract as global::Newtonsoft.Json.Serialization.JsonObjectContract)?
                                .Properties.GetProperty(Discriminator, global::System.StringComparison.Ordinal);
                            return member != null && !member.Ignored && member.UnderlyingName != null && member.DeclaringType != null;
                        }

                        private static T DeserializeVariant<T>(global::Newtonsoft.Json.Linq.JObject payload, global::Newtonsoft.Json.JsonReader reader, global::Newtonsoft.Json.JsonSerializer serializer) where T : class
                        {
                """);
            }

            builder.Append((string)$$"""
                            // Replay the buffered object so DTO converters still see the caller's date and float token settings.
                            using (var text = new global::System.IO.StringReader(payload.ToString(global::Newtonsoft.Json.Formatting.None)))
                            using (var replay = new global::Newtonsoft.Json.JsonTextReader(text)
                            {
                                Culture = reader.Culture,
                                DateFormatString = reader.DateFormatString,
                                DateParseHandling = reader.DateParseHandling,
                                DateTimeZoneHandling = reader.DateTimeZoneHandling,
                                FloatParseHandling = reader.FloatParseHandling,
                                MaxDepth = reader.MaxDepth
                            })
                            {
                                var value = serializer.Deserialize<T>(replay);
                                if (value == null || value.GetType() != typeof(T))
                                    throw new global::Newtonsoft.Json.JsonSerializationException("The serializer did not return the exact mapped oneOf DTO type.");

                                return value;
                            }
                        }

                        public override void WriteJson(global::Newtonsoft.Json.JsonWriter writer, object{{nullable}} value, global::Newtonsoft.Json.JsonSerializer serializer)
                        {
                            if (value == null)
                            {
                                writer.WriteNull();
                                return;
                            }

                            using (JsonOneOfBuffer.EnterWrite())
                                WriteObject(writer, ({{typeName}})value, serializer);
                        }

                        private static void WriteObject(global::Newtonsoft.Json.JsonWriter writer, {{typeName}} union, global::Newtonsoft.Json.JsonSerializer serializer)
                        {
                            using (var buffer = new JsonOneOfBuffer.ObjectWriter())
                            {
                """).AppendLine();

            if (inherited)
            {
                builder.Append((string)$$"""
                                var contract = serializer.ContractResolver.ResolveContract(union.{{valueField}}.GetType());
                                var suppression = SuppressInheritanceConverter(contract, reading: false);
                                using (suppression)
                                    serializer.Serialize(buffer, union.{{valueField}});
                """).AppendLine();
            }
            else
            {
                builder.Append((string)$$"""
                                serializer.Serialize(buffer, union.{{valueField}});
                """).AppendLine();
            }

            builder.AppendLine("""
                                if (!(buffer.Token is global::Newtonsoft.Json.Linq.JObject payload))
                                    throw new global::Newtonsoft.Json.JsonSerializationException("A oneOf DTO must serialize to a JSON object.");

                                JsonOneOfBuffer.CheckWrittenObject(payload);
                """);

            if (inherited)
            {
                builder.Append((string)$$"""
                                if (suppression != null && payload[Discriminator] == null)
                                {
                                    JsonOneOfBuffer.CountAddedDiscriminator(Discriminator, union.{{keyField}});
                                    payload.AddFirst(new global::Newtonsoft.Json.Linq.JProperty(Discriminator, union.{{keyField}}));
                                }
                """).AppendLine();
            }

            builder.Append((string)$$"""
                                var discriminator = ReadDiscriminator(payload);
                                if (discriminator != union.{{keyField}})
                                    throw new global::Newtonsoft.Json.JsonSerializationException("The DTO discriminator does not match the selected oneOf alternative.");

                                RejectTypeOrReferenceMetadata(payload);
                                payload.WriteTo(writer);
                            }
                        }

                """).AppendLine();

            if (inherited)
            {
                builder.Append((string)$$"""
                        private static global::System.IDisposable{{nullable}} SuppressInheritanceConverter(global::Newtonsoft.Json.Serialization.JsonContract contract, bool reading)
                        {
                            // Bypass only the generated converter's next check on this resolved instance.
                            // Caller-supplied converters and all nested values retain normal dispatch.
                            if (contract.Converter is JsonInheritanceConverter legacy)
                                return reading ? legacy.SuppressRead() : legacy.SuppressWrite();
                            if (contract.Converter is JsonOneOfInheritanceConverter strict)
                                return reading ? strict.SuppressRead() : strict.SuppressWrite();
                            return null;
                        }

                """).AppendLine();
            }

            builder.Append((string)"""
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
                    }
                }
                """);

            return new CodeArtifact(typeName, CodeArtifactType.Class, CodeArtifactLanguage.CSharp, CodeArtifactCategory.Contract, builder.ToString());
        }
    }
}
