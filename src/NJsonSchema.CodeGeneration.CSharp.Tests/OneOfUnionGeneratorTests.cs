using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace NJsonSchema.CodeGeneration.CSharp.Tests;

public class OneOfUnionGeneratorTests
{
    private const string Discriminator = "$ki\"nd\\\n";
    private const string EscapedKey = "qu\"oted\\\t\u2028";
    private const string DateKey = "2026-12-03T10:00:00Z";
    private const decimal PreciseValue = 1234567890.123456789012345678m;
    private static readonly Dictionary<string, string> Mapping = new(StringComparer.Ordinal)
    {
        ["One"] = "@OneOfJsonConverter",
        ["one"] = "PayloadWriter",
        [EscapedKey] = "Third",
        [DateKey] = "Fourth",
        ["five"] = "Fifth",
        ["six"] = "Sixth"
    };

    private static readonly Lazy<Assembly> Contracts = new(() =>
    {
        var literal = SymbolDisplay.FormatLiteral(Discriminator, quote: true);
        var dtoTypes = string.Join("\n", Mapping.Values.Select(type => $$"""
            public class {{type}}
            {
                [global::Newtonsoft.Json.JsonProperty({{literal}}, Required = global::Newtonsoft.Json.Required.Always)]
                public {{(type == "Third" ? "ThirdKind Kind { get; set; }" : "string Kind { get; set; } = \"\";")}}
                public decimal PreciseValue { get; set; }
                public double HugeValue { get; set; }
                public object? Custom { get; set; }
                public TryGetHolder? Nested { get; set; }
            }
            """));
        var artifact = Generate("TryGet", "internal", Mapping, nullable: true);
        var settings = new CSharpGeneratorSettings { GenerateNullableReferenceTypes = true };
        var support = settings.TemplateFactory.CreateTemplate("CSharp", "JsonOneOfInheritanceConverter",
            new NJsonSchema.CodeGeneration.CSharp.Models.JsonInheritanceConverterTemplateModel(settings)).Render();
        return CSharpCompiler.AssertCompile($$"""
            #nullable enable
            namespace Separate.Contracts
            {
                {{artifact.Code}}
                {{support}}
                {{dtoTypes}}
                public class UnmappedSubtype : PayloadWriter { }
                [global::Newtonsoft.Json.JsonConverter(typeof(global::Newtonsoft.Json.Converters.StringEnumConverter))]
                public enum ThirdKind
                {
                    [global::System.Runtime.Serialization.EnumMember(Value = {{SymbolDisplay.FormatLiteral(EscapedKey, quote: true)}})]
                    Allowed
                }
                public class TryGetHolder
                {
                    [global::Newtonsoft.Json.JsonProperty(Required = global::Newtonsoft.Json.Required.Always)]
                    internal TryGet Value { get; set; } = null!;
                }
                public static class Factory
                {
                    public static string MatchValue()
                    {
                        var union = new TryGet(new Third { Kind = ThirdKind.Allowed });
                        return union.Match(
                            onThird: dto => dto.Kind.ToString(),
                            onFourth: _ => "wrong",
                            onFifth: _ => "wrong",
                            onOneOfJsonConverter: _ => "wrong",
                            onPayloadWriter: _ => "wrong",
                            onSixth: _ => "wrong");
                    }

                    public static string MatchAction()
                    {
                        var union = new TryGet(new PayloadWriter { Kind = "one" });
                        var name = "";
                        union.Match(
                            onThird: _ => { throw new global::System.InvalidOperationException(); },
                            onFourth: _ => { throw new global::System.InvalidOperationException(); },
                            onFifth: _ => { throw new global::System.InvalidOperationException(); },
                            onOneOfJsonConverter: _ => { throw new global::System.InvalidOperationException(); },
                            onPayloadWriter: dto => { name = dto.Kind; },
                            onSixth: _ => { throw new global::System.InvalidOperationException(); });
                        return name;
                    }

                    public static object CreateImplicit()
                    {
                        TryGet union = new Third { Kind = ThirdKind.Allowed };
                        return union.TryGet_(out Third? dto) ? dto! : throw new global::System.InvalidOperationException();
                    }
                }
            }
            """, returnAssembly: true);
    });

    [Fact]
    public void Match_dispatches_only_the_selected_typed_handler()
    {
        var factory = ContractType("Factory");
        Assert.Equal("Allowed", factory.GetMethod("MatchValue")!.Invoke(null, null));
        Assert.Equal("one", factory.GetMethod("MatchAction")!.Invoke(null, null));
    }

    [Fact]
    public void Six_variants_round_trip_with_exact_flat_contract_and_caller_settings()
    {
        var artifact = Generate("TryGet", "internal", Mapping, nullable: true);
        Assert.Equal(CodeArtifactCategory.Contract, artifact.Category);
        Assert.Equal("TryGet", artifact.TypeName);
        var reordered = Mapping.Reverse().ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        Assert.Equal(artifact.Code, Generate("TryGet", "internal", reordered, nullable: true).Code);

        var settings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            FloatParseHandling = FloatParseHandling.Decimal,
        };

        foreach (var (key, type) in Mapping)
        {
            var dtoType = ContractType(type.TrimStart('@'));
            var dto = Activator.CreateInstance(dtoType);
            var kind = dtoType.GetProperty("Kind")!;
            var expectedKind = kind.PropertyType.IsEnum ? Enum.Parse(kind.PropertyType, "Allowed") : key;
            kind.SetValue(dto, expectedKind);
            dtoType.GetProperty("PreciseValue")!.SetValue(dto, PreciseValue);
            var wrapped = Activator.CreateInstance(ContractType("TryGet"), dto);

            var json = JsonConvert.SerializeObject(wrapped, settings);
            using var jsonReader = new JsonTextReader(new StringReader(json)) { FloatParseHandling = FloatParseHandling.Decimal, DateParseHandling = DateParseHandling.None };
            var payload = JObject.Load(jsonReader);
            Assert.Equal(5, payload.Count);
            Assert.Equal(key, (string)payload[Discriminator]);
            Assert.Equal(PreciseValue, (decimal)payload["preciseValue"]);

            var read = JsonConvert.DeserializeObject(json, ContractType("TryGet"), settings);
            var args = new object[] { null };
            var tryGet = read.GetType().GetMethod("TryGet_", [dtoType.MakeByRefType()]);
            Assert.True((bool)tryGet.Invoke(read, args));
            Assert.Equal(dtoType, args[0].GetType());
            Assert.Equal(expectedKind, kind.GetValue(args[0]));
            Assert.Equal(PreciseValue, dtoType.GetProperty("PreciseValue")!.GetValue(args[0]));
        }

        Assert.IsType(ContractType("Third"), ContractType("Factory").GetMethod("CreateImplicit")!.Invoke(null, null));
    }

    [Fact]
    public void Date_like_key_survives_nested_union_and_default_reader_accepts_large_double()
    {
        var context = ContractType("TryGet");
        var discriminatorName = JsonConvert.ToString(Discriminator);
        var json = $$"""
            { {{discriminatorName}}: "One", "HugeValue": 1e100, "Nested": {
                "Value": { {{discriminatorName}}: "{{DateKey}}" }
            } }
            """;
        var wrapped = JsonConvert.DeserializeObject(json, context);
        var result = JsonConvert.SerializeObject(wrapped);
        using var reader = new JsonTextReader(new StringReader(result)) { DateParseHandling = DateParseHandling.None };
        var payload = JObject.Load(reader);
        Assert.Equal(1e100, (double)payload["HugeValue"]);
        Assert.Equal(DateKey, (string)payload["Nested"]!["Value"]![Discriminator]);
    }

    [Fact]
    public void Custom_DTO_converter_receives_caller_date_tokens_and_owns_wire_discriminator()
    {
        var variant = ContractType("PayloadWriter");
        var settings = new JsonSerializerSettings { DateParseHandling = DateParseHandling.DateTimeOffset };
        settings.Converters.Add(new PayloadConverter(variant,
            write: writer =>
            {
                writer.WriteStartObject();
                writer.WritePropertyName(Discriminator);
                writer.WriteValue("one");
                writer.WriteEndObject();
            },
            read: reader =>
            {
                var payload = JObject.Load(reader);
                Assert.Equal(JTokenType.Date, payload["custom"]!.Type);
                Assert.IsType<DateTimeOffset>(((JValue)payload["custom"]!).Value);
                var dto = Activator.CreateInstance(variant);
                variant.GetProperty("Kind")!.SetValue(dto, "one");
                return dto;
            }));
        var json = $$"""{ {{JsonConvert.ToString(Discriminator)}}: "one", "custom": "{{DateKey}}" }""";
        var union = JsonConvert.DeserializeObject(json, ContractType("TryGet"), settings);
        Assert.Equal("one", (string)JObject.Parse(JsonConvert.SerializeObject(union, settings))[Discriminator]);
    }

    [Fact]
    public void Rejects_missing_unknown_nonstring_duplicate_and_case_alias_discriminators()
    {
        var type = ContractType("TryGet");
        var discriminatorName = JsonConvert.ToString(Discriminator);
        var wrongCase = JsonConvert.ToString(Discriminator.ToUpperInvariant());
        foreach (var json in new[]
        {
            "{}", "[]", "{ " + discriminatorName + ": 3 }", "{ " + discriminatorName + ": null }",
            "{ " + discriminatorName + ": 'ONE' }", "{ " + wrongCase + ": 'One' }",
            "{ " + discriminatorName + ": 'One', " + discriminatorName + ": 'One' }",
            "{ " + discriminatorName + ": 'One', " + wrongCase + ": 'one' }",
        })
        {
            Assert.ThrowsAny<JsonException>(() => JsonConvert.DeserializeObject(json, type));
        }

        Assert.Null(JsonConvert.DeserializeObject("null", type));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject("{}", ContractType("TryGetHolder")));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject("{\"Value\": null}", ContractType("TryGetHolder")));
    }

    [Fact]
    public void Rejects_invalid_constructor_values_and_inconsistent_serialized_DTO_discriminator()
    {
        var unionType = ContractType("TryGet");
        var variant = ContractType("PayloadWriter");
        var constructor = unionType.GetConstructor([variant]);
        Assert.IsType<ArgumentNullException>(Assert.Throws<TargetInvocationException>(() => constructor.Invoke([null])).InnerException);
        Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => constructor.Invoke([Activator.CreateInstance(ContractType("UnmappedSubtype"))])).InnerException);

        var dto = Activator.CreateInstance(variant);
        variant.GetProperty("Kind")!.SetValue(dto, "One");
        var union = constructor.Invoke([dto]);
        Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(union));

        var settings = new JsonSerializerSettings();
        settings.Converters.Add(new PayloadConverter(variant, writer =>
        {
            writer.WriteStartObject();
            writer.WritePropertyName(Discriminator);
            writer.WriteValue("One");
            writer.WritePropertyName(Discriminator, escape: false);
            writer.WriteValue("one");
            writer.WriteEndObject();
        }));
        var duplicate = Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(union, settings));
        Assert.Contains("duplicate", duplicate.Message);

        settings.Converters[0] = new PayloadConverter(variant, writer =>
        {
            writer.WriteStartObject();
            writer.WriteEndObject();
        });
        var missing = Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(union, settings));
        Assert.Contains("required string discriminator", missing.Message);
    }

    [Fact]
    public void Type_metadata_cannot_activate_an_unmapped_payload_type()
    {
        var discriminatorName = JsonConvert.ToString(Discriminator);
        var settings = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto };
        var subtype = JsonConvert.ToString(ContractType("UnmappedSubtype").AssemblyQualifiedName);
        var json = "{ \"$type\": " + subtype + ", " + discriminatorName + ": 'one' }";
        var error = Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject(json, ContractType("TryGet"), settings));
        Assert.Contains("metadata", error.Message);
    }

    private static Type ContractType(string type) => Contracts.Value.GetType("Separate.Contracts." + type, throwOnError: true)!;

    // Exercise the sidecar independently of resolver registration without exposing an internal generator as public API.
    private static CodeArtifact Generate(string typeName, string accessModifier, IReadOnlyDictionary<string, string> mapping, bool nullable)
    {
        var generator = typeof(CSharpGenerator).Assembly.GetType("NJsonSchema.CodeGeneration.CSharp.CSharpOneOfUnionGenerator", throwOnError: true)!;
        return (CodeArtifact)generator.GetMethod("Generate", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [typeName, accessModifier, Discriminator, mapping, nullable]);
    }

    private sealed class PayloadConverter(Type variant, Action<JsonWriter> write, Func<JsonReader, object> read = null) : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == variant;
        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
            => read?.Invoke(reader) ?? throw new NotSupportedException();
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => write(writer);
    }
}
