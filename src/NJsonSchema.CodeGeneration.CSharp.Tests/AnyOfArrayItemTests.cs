using System.Collections;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NJsonSchema.CodeGeneration.CSharp.Tests;

namespace NJsonSchema.CodeGeneration.CSharp;

public class AnyOfArrayItemTests
{
    private const string SchemaJson = """
        {
          "type": "object",
          "properties": {
            "First": { "type": "array", "items": {
              "anyOf": [ { "$ref": "#/definitions/Ping" }, { "$ref": "#/definitions/Pong" }, { "$ref": "#/definitions/Stop" } ],
              "discriminator": { "propertyName": "kind", "mapping": { "ping": "#/definitions/Ping", "pong": "#/definitions/Pong", "stop": "#/definitions/Stop" } }
            } },
            "Second": { "type": "array", "items": {
              "anyOf": [ { "$ref": "#/definitions/Stop" }, { "$ref": "#/definitions/Ping" }, { "$ref": "#/definitions/Pong" } ],
              "discriminator": { "propertyName": "kind", "mapping": { "stop": "#/definitions/Stop", "pong": "#/definitions/Pong", "ping": "#/definitions/Ping" } }
            } }
          },
          "definitions": {
            "Ping": { "type": "object", "required": ["kind"], "properties": { "kind": { "type": "string", "enum": ["ping"] } } },
            "Pong": { "type": "object", "required": ["kind"], "properties": { "kind": { "type": "string", "enum": ["pong"] } } },
            "Stop": { "type": "object", "required": ["kind"], "properties": { "kind": { "type": "string", "enum": ["stop"] } } }
          }
        }
        """;

    [Fact]
    public async Task Equivalent_inline_arrays_share_a_wrapper_and_round_trip_mixed_items()
    {
        var code = await GenerateAsync(SchemaJson);
        var assembly = CSharpCompiler.AssertCompile(code, returnAssembly: true);
        var root = assembly.GetType("AnyOfFixture.Root", throwOnError: true);
        var first = root.GetProperty("First");
        var second = root.GetProperty("Second");
        Assert.Equal(first.PropertyType, second.PropertyType);
        Assert.NotEqual(typeof(object), first.PropertyType.GetGenericArguments()[0]);

        const string input = """{ "First": [{ "kind": "ping" }, { "kind": "pong" }, { "kind": "stop" }] }""";
        var result = JsonConvert.DeserializeObject(input, root);
        var items = ((IEnumerable)first.GetValue(result)).Cast<object>().ToArray();
        Assert.Equal(3, items.Length);
        var typeNames = new[] { "Ping", "Pong", "Stop" };
        for (var i = 0; i < items.Length; i++)
        {
            var variant = assembly.GetType("AnyOfFixture." + typeNames[i], throwOnError: true);
            var accessor = items[i].GetType().GetMethod("TryGet", [variant.MakeByRefType()]);
            var arguments = new object[1];
            Assert.True((bool)accessor.Invoke(items[i], arguments));
            Assert.Equal(variant, arguments[0].GetType());
        }
        Assert.True(JToken.DeepEquals(JObject.Parse(input)["First"], JObject.Parse(JsonConvert.SerializeObject(result))["First"]));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject(
            """{ "First": [{ "kind": "unknown" }] }""", root));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_or_incomplete_discriminator_reports_a_diagnostic(bool incomplete)
    {
        var schema = JObject.Parse(SchemaJson);
        var items = (JObject)schema["properties"]["First"]["items"];
        if (incomplete)
        {
            ((JObject)items["discriminator"]["mapping"]).Remove("stop");
        }
        else
        {
            items.Remove("discriminator");
        }
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => GenerateAsync(schema.ToString()));
        Assert.Contains("Unsupported C# anyOf", exception.GetBaseException().Message);
        Assert.Contains("complete, unambiguous discriminator mapping", exception.GetBaseException().Message);
    }

    private static async Task<string> GenerateAsync(string json)
    {
        var schema = await JsonSchema.FromJsonAsync(json);
        return new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            Namespace = "AnyOfFixture",
            OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic,
        }).GenerateFile("Root");
    }
}
