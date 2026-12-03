using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using NJsonSchema.CodeGeneration.CSharp;
using NJsonSchema.CodeGeneration.CSharp.Tests;

namespace NJsonSchema.CodeGeneration.Tests.CSharp;

public class StrictOneOfSystemTextJsonSerializationTests
{
    private const string SchemaJson = """
        {
          "title": "Root",
          "type": "object",
          "properties": { "payload": { "$ref": "#/definitions/Choice" } },
          "definitions": {
            "Base": {
              "type": "object",
              "properties": { "$kind": { "type": "string" } },
              "required": ["$kind"],
              "discriminator": {
                "propertyName": "$kind",
                "mapping": {
                  "a\"key": "#/definitions/Left",
                  "b-key": "#/definitions/Right"
                }
              }
            },
            "Left": {
              "allOf": [
                { "$ref": "#/definitions/Base" },
                {
                  "type": "object",
                  "properties": {
                    "amount": { "type": "number", "format": "decimal" },
                    "next": { "$ref": "#/definitions/Choice" }
                  },
                  "required": ["amount"]
                }
              ]
            },
            "Right": {
              "allOf": [
                { "$ref": "#/definitions/Base" },
                { "type": "object", "properties": { "flag": { "type": "boolean" } } }
              ]
            },
            "Unmapped": {
              "allOf": [
                { "$ref": "#/definitions/Left" },
                { "type": "object", "properties": { "unmapped": { "type": "string" } } }
              ]
            },
            "Choice": {
              "oneOf": [{ "$ref": "#/definitions/Left" }, { "$ref": "#/definitions/Right" }]
            }
          }
        }
        """;

    private static readonly Lazy<Task<Assembly>> CompiledFixture = new(() => CompileAsync(nullable: true));

    [Fact]
    public async Task Round_trips_a_late_tag_and_a_nested_same_base_union_with_caller_options()
    {
        var assembly = await CompiledFixture.Value;
        var root = GetType(assembly, "Root");
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString };
        options.Converters.Add(new BooleanAsStringConverter());
        const string json = """
            {"payload":{"amount":"123456789.123456789012345678","next":{"flag":"yes","$kind":"b-key"},"$kind":"a\"key"}}
            """;

        var model = JsonSerializer.Deserialize(json, root, options);
        var payload = root.GetProperty("Payload").GetValue(model);
        Assert.Equal(GetType(assembly, "Left"), payload.GetType());
        Assert.Equal(123456789.123456789012345678m, payload.GetType().GetProperty("Amount").GetValue(payload));
        var nested = payload.GetType().GetProperty("Next").GetValue(payload);
        Assert.Equal(GetType(assembly, "Right"), nested.GetType());

        using var wire = JsonDocument.Parse(JsonSerializer.Serialize(model, root, options));
        var data = wire.RootElement.GetProperty("payload");
        Assert.Equal("a\"key", data.GetProperty("$kind").GetString());
        Assert.Single(data.EnumerateObject(), property => property.Name == "$kind");
        Assert.Equal("123456789.123456789012345678", data.GetProperty("amount").GetString());
        Assert.Equal("b-key", data.GetProperty("next").GetProperty("$kind").GetString());
        Assert.Equal("yes", data.GetProperty("next").GetProperty("flag").GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"$kind\":null}")]
    [InlineData("{\"$kind\":1}")]
    [InlineData("{\"$kind\":\"Right\"}")]
    [InlineData("{\"$kind\":\"B-key\"}")]
    [InlineData("{\"$kind\":\"b-key\",\"$kind\":\"b-key\"}")]
    [InlineData("{\"$kind\":\"b-key\",\"\\u0024kind\":\"b-key\"}")]
    [InlineData("{\"$kind\":\"b-key\",\"$Kind\":\"b-key\"}")]
    [InlineData("{\"$kind\":\"b-key\",\"flag\":true,\"flag\":false}")]
    public async Task Rejects_invalid_union_values(string json)
    {
        var assembly = await CompiledFixture.Value;
        var baseType = GetType(assembly, "Base");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(json, baseType));
    }

    [Fact]
    public async Task Rejects_an_unmapped_subclass_and_a_cycle()
    {
        var assembly = await CompiledFixture.Value;
        var baseType = GetType(assembly, "Base");
        var unmapped = Activator.CreateInstance(GetType(assembly, "Unmapped"));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(unmapped, baseType));

        var leftType = GetType(assembly, "Left");
        var left = Activator.CreateInstance(leftType);
        leftType.GetProperty("Next").SetValue(left, left);
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(left, baseType));
    }

    [Fact]
    public async Task Retains_a_tag_bound_by_the_concrete_contract_but_rejects_conflicting_output()
    {
        var assembly = await CompiledFixture.Value;
        var baseType = GetType(assembly, "Base");
        var rightType = GetType(assembly, "Right");
        string boundTag = null;
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(contract =>
        {
            if (contract.Type != rightType)
                return;

            var property = contract.CreateJsonPropertyInfo(typeof(string), "$kind");
            property.IsRequired = true;
            property.Set = (_, value) => boundTag = (string)value;
            property.Get = _ => boundTag;
            contract.Properties.Add(property);
        });
        var options = new JsonSerializerOptions { TypeInfoResolver = resolver, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

        var model = JsonSerializer.Deserialize("{\"$kind\":\"b-key\"}", baseType, options);
        Assert.Equal("b-key", boundTag);
        using var output = JsonDocument.Parse(JsonSerializer.Serialize(model, baseType, options));
        Assert.Single(output.RootElement.EnumerateObject(), property => property.Name == "$kind");
        boundTag = "other";
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(model, baseType, options));
    }

    [Fact]
    public async Task Nearest_common_base_dispatches_even_with_a_legacy_ancestor_and_escaped_mapping_key()
    {
        var schema = JsonNode.Parse(SchemaJson);
        var definitions = schema["definitions"];
        var baseSchema = definitions["Base"];
        definitions["Ancestor"] = JsonNode.Parse("""
            {
              "type": "object",
              "properties": { "ancestorTag": { "type": "string" } },
              "required": ["ancestorTag"],
              "discriminator": {
                "propertyName": "ancestorTag",
                "mapping": { "ancestor\"key": "#/definitions/Left" }
              }
            }
            """);
        baseSchema["allOf"] = JsonNode.Parse("""[{ "$ref": "#/definitions/Ancestor" }]""");
        var code = await GenerateAsync(schema.ToJsonString(), nullable: false);
        var assembly = CSharpCompiler.AssertCompile(code, returnAssembly: true);
        var model = JsonSerializer.Deserialize("{\"amount\":1,\"$kind\":\"a\\\"key\"}", GetType(assembly, "Base"));
        Assert.Equal(GetType(assembly, "Left"), model.GetType());
    }

    [Fact]
    public async Task Native_style_is_diagnosed_and_legacy_does_not_emit_the_strict_helper()
    {
        var error = await Record.ExceptionAsync(() => GenerateAsync(SchemaJson, nullable: true, native: true));
        Assert.Contains("does not support the native System.Text.Json polymorphic serialization style", error?.ToString(), StringComparison.Ordinal);

        var legacy = await GenerateAsync(SchemaJson, nullable: true, native: true, mode: CSharpOneOfResolutionMode.Legacy);
        Assert.Contains("JsonPolymorphic", legacy, StringComparison.Ordinal);
        Assert.DoesNotContain("JsonOneOfSystemTextJsonConverter", legacy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Base_as_variant_is_diagnosed()
    {
        var selfMapping = SchemaJson
            .Replace("\"b-key\": \"#/definitions/Right\"", "\"b-key\": \"#/definitions/Base\"")
            .Replace("{ \"$ref\": \"#/definitions/Right\" }]", "{ \"$ref\": \"#/definitions/Base\" }]");
        var error = await Record.ExceptionAsync(() => GenerateAsync(selfMapping, nullable: true));
        Assert.Contains("mapping the common base to itself is not supported", error?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Compiles_with_nullable_reference_types_disabled()
    {
        await CompileAsync(nullable: false);
    }

    private static Type GetType(Assembly assembly, string name) => assembly.GetType("StrictStjFixture." + name, throwOnError: true);

    private static async Task<Assembly> CompileAsync(bool nullable) =>
        CSharpCompiler.AssertCompile(await GenerateAsync(SchemaJson, nullable), returnAssembly: true);

    private static async Task<string> GenerateAsync(string json, bool nullable, bool native = false,
        CSharpOneOfResolutionMode mode = CSharpOneOfResolutionMode.Polymorphic)
    {
        var schema = await JsonSchema.FromJsonAsync(json);
        return new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            Namespace = "StrictStjFixture",
            JsonLibrary = CSharpJsonLibrary.SystemTextJson,
            JsonPolymorphicSerializationStyle = native ? CSharpJsonPolymorphicSerializationStyle.SystemTextJson : CSharpJsonPolymorphicSerializationStyle.NJsonSchema,
            OneOfResolutionMode = mode,
            GenerateNullableReferenceTypes = nullable
        }).GenerateFile();
    }

    private sealed class BooleanAsStringConverter : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetString() == "yes";

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) => writer.WriteStringValue(value ? "yes" : "no");
    }
}
