using System.Reflection;
using Newtonsoft.Json;
using NJsonSchema.CodeGeneration.CSharp;
using NJsonSchema.CodeGeneration.CSharp.Tests;

namespace NJsonSchema.CodeGeneration.Tests.CSharp;

public class StrictOneOfInheritanceSerializationTests
{
    private const string CircleDiscriminator = "circle-v2";
    private const string SquareDiscriminator = "square-v2";
    private const string SchemaJson = """
        {
          "$schema": "http://json-schema.org/draft-04/schema#",
          "title": "Root",
          "type": "object",
          "properties": {
            "envelope": { "$ref": "#/definitions/Envelope" }
          },
          "definitions": {
            "Base": {
              "type": "object",
              "properties": {
                "$kind": { "type": "string" },
                "baseValue": { "type": "string" }
              },
              "required": ["$kind", "baseValue"],
              "discriminator": {
                "propertyName": "$kind",
                "mapping": {
                  "circle-v2": "#/definitions/Circle",
                  "square-v2": "#/definitions/Square"
                }
              }
            },
            "Circle": {
              "allOf": [
                { "$ref": "#/definitions/Base" },
                {
                  "type": "object",
                  "properties": { "radius": { "type": "number", "format": "decimal" } },
                  "required": ["radius"]
                }
              ]
            },
            "Square": {
              "allOf": [
                { "$ref": "#/definitions/Base" },
                {
                  "type": "object",
                  "properties": { "side": { "type": "number", "format": "decimal" } },
                  "required": ["side"]
                }
              ]
            },
            "Unmapped": {
              "allOf": [
                { "$ref": "#/definitions/Base" },
                {
                  "type": "object",
                  "properties": { "note": { "type": "string" } }
                }
              ]
            },
            "Envelope": {
              "type": "object",
              "properties": {
                "payload": {
                  "oneOf": [
                    { "$ref": "#/definitions/Circle" },
                    { "$ref": "#/definitions/Square" }
                  ]
                }
              }
            }
          }
        }
        """;

    private static readonly Lazy<Task<Fixture>> CompiledFixture = new(CreateFixtureAsync);

    [Fact]
    public async Task Generated_strict_inheritance_round_trips_nested_union_variants_with_exact_discriminator_keys_and_decimal_values()
    {
        var fixture = await CompiledFixture.Value;
        // The generated converter buffers JSON; full decimal precision on read requires this caller opt-in.
        var settings = new JsonSerializerSettings { FloatParseHandling = FloatParseHandling.Decimal };
        var radius = 123456789.123456789012345678m;
        var side = 0.0000000000000000000000000001m;

        foreach (var (type, discriminator, valueProperty, value) in new[]
        {
            (fixture.CircleType, CircleDiscriminator, "radius", radius),
            (fixture.SquareType, SquareDiscriminator, "side", side)
        })
        {
            var original = CreateRoot(fixture, CreateVariant(type, valueProperty, value));
            var json = JsonConvert.SerializeObject(original, Formatting.None, settings);

            var payload = ReadPayload(json);
            Assert.Equal(discriminator, (string)payload["$kind"]);
            Assert.NotEqual(type.Name, (string)payload["$kind"]);
            Assert.Equal("base", (string)payload["baseValue"]);
            Assert.Equal(value, (decimal)payload[valueProperty]);

            var roundTripped = JsonConvert.DeserializeObject(json, fixture.RootType, settings);
            var roundTrippedPayload = GetJsonProperty(GetJsonProperty(roundTripped, "envelope"), "payload");
            Assert.Equal(type, roundTrippedPayload.GetType());
            Assert.Equal("base", GetJsonProperty(roundTrippedPayload, "baseValue"));
            Assert.Equal(value, GetJsonProperty(roundTrippedPayload, valueProperty));
        }
    }

    [Fact]
    public async Task Generated_strict_inheritance_rejects_an_unmapped_runtime_variant_on_write()
    {
        var fixture = await CompiledFixture.Value;
        var unmapped = CreateVariant(fixture.UnmappedType, "note", "excluded from the oneOf mapping");
        var root = CreateRoot(fixture, unmapped);

        Assert.ThrowsAny<JsonException>(() => JsonConvert.SerializeObject(root));
    }

    [Theory]
    [InlineData("{\"envelope\":{\"payload\":{\"$kind\":\"unknown\",\"baseValue\":\"base\",\"radius\":1.25}}}")]
    [InlineData("{\"envelope\":{\"payload\":{\"baseValue\":\"base\",\"radius\":1.25}}}")]
    [InlineData("{\"envelope\":{\"payload\":{\"$kind\":\"circle-v2\",\"$kind\":\"square-v2\",\"baseValue\":\"base\",\"radius\":1.25}}}")]
    public async Task Generated_strict_inheritance_rejects_unknown_missing_or_duplicate_discriminators_on_read(string json)
    {
        var fixture = await CompiledFixture.Value;

        Assert.ThrowsAny<JsonException>(() => JsonConvert.DeserializeObject(json, fixture.RootType));
    }

    private static async Task<Fixture> CreateFixtureAsync()
    {
        var schema = await JsonSchema.FromJsonAsync(SchemaJson);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            JsonLibrary = CSharpJsonLibrary.NewtonsoftJson,
            OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic,
            Namespace = "StrictOneOfFixture"
        });
        var generatedCode = generator.GenerateFile();
        var assembly = CSharpCompiler.AssertCompile(generatedCode, returnAssembly: true);

        Type GetGeneratedType(string name) => assembly.GetType("StrictOneOfFixture." + name, throwOnError: true);

        return new Fixture(
            GetGeneratedType("Root"),
            GetGeneratedType("Envelope"),
            GetGeneratedType("Circle"),
            GetGeneratedType("Square"),
            GetGeneratedType("Unmapped"));
    }

    private static Newtonsoft.Json.Linq.JToken ReadPayload(string json)
    {
        using var text = new StringReader(json);
        using var reader = new JsonTextReader(text) { FloatParseHandling = FloatParseHandling.Decimal };
        return Newtonsoft.Json.Linq.JObject.Load(reader)["envelope"]["payload"];
    }

    private static object CreateVariant(Type variantType, string valueProperty, object value)
    {
        var variant = Activator.CreateInstance(variantType);
        SetJsonProperty(variant, "baseValue", "base");
        SetJsonProperty(variant, valueProperty, value);
        return variant;
    }

    private static object CreateRoot(Fixture fixture, object payload)
    {
        var envelope = Activator.CreateInstance(fixture.EnvelopeType);
        SetJsonProperty(envelope, "payload", payload);

        var root = Activator.CreateInstance(fixture.RootType);
        SetJsonProperty(root, "envelope", envelope);
        return root;
    }

    private static void SetJsonProperty(object instance, string jsonName, object value)
    {
        var property = FindJsonProperty(instance.GetType(), jsonName);
        property.SetValue(instance, value);
    }

    private static object GetJsonProperty(object instance, string jsonName) =>
        FindJsonProperty(instance.GetType(), jsonName).GetValue(instance);

    private static PropertyInfo FindJsonProperty(Type type, string jsonName) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Single(property => property.GetCustomAttribute<JsonPropertyAttribute>()?.PropertyName == jsonName);

    private sealed record Fixture(Type RootType, Type EnvelopeType, Type CircleType, Type SquareType, Type UnmappedType);
}
