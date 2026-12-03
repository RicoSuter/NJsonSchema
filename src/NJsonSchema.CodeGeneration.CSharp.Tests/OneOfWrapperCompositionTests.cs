using System.Collections;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NJsonSchema.CodeGeneration.CSharp;
using NJsonSchema.CodeGeneration.CSharp.Tests;

namespace NJsonSchema.CodeGeneration.Tests.CSharp;

public class OneOfWrapperCompositionTests
{
    private const string SchemaJson = """
        {
          "type": "object",
          "properties": {
            "Choice": { "$ref": "#/definitions/NamedChoice" },
            "Container": {
              "type": "object",
              "properties": {
                "Choices": {
                  "type": "array",
                  "items": { "$ref": "#/definitions/NamedChoice" }
                },
                "ByName": {
                  "type": "object",
                  "additionalProperties": { "$ref": "#/definitions/NamedChoice" }
                }
              }
            },
            "InlineChoices": {
              "type": "array",
              "items": {
                "oneOf": [
                  { "$ref": "#/definitions/CreatedEvent" },
                  { "$ref": "#/definitions/DeletedEvent" }
                ],
                "discriminator": {
                  "propertyName": "eventType",
                  "mapping": {
                    "created": "#/definitions/CreatedEvent",
                    "deleted": "#/definitions/DeletedEvent"
                  }
                }
              }
            },
            "InlineByName": {
              "type": "object",
              "additionalProperties": {
                "oneOf": [
                  { "$ref": "#/definitions/TextPayload" },
                  { "$ref": "#/definitions/CountPayload" }
                ],
                "discriminator": {
                  "propertyName": "payloadType",
                  "mapping": {
                    "text": "#/definitions/TextPayload",
                    "count": "#/definitions/CountPayload"
                  }
                }
              }
            }
          },
          "definitions": {
            "NamedChoice": {
              "oneOf": [
                { "$ref": "#/definitions/Dog" },
                { "$ref": "#/definitions/Cat" }
              ],
              "discriminator": {
                "propertyName": "kind",
                "mapping": {
                  "dog": "#/definitions/Dog",
                  "cat": "#/definitions/Cat"
                }
              }
            },
            "Dog": {
              "type": "object",
              "required": ["kind", "BarkCount"],
              "properties": {
                "kind": { "type": "string" },
                "BarkCount": { "type": "integer" }
              }
            },
            "Cat": {
              "type": "object",
              "required": ["kind", "Lives"],
              "properties": {
                "kind": { "type": "string" },
                "Lives": { "type": "integer" }
              }
            },
            "CreatedEvent": {
              "type": "object",
              "required": ["eventType", "Actor"],
              "properties": {
                "eventType": { "type": "string" },
                "Actor": { "type": "string" }
              }
            },
            "DeletedEvent": {
              "type": "object",
              "required": ["eventType", "RecordId"],
              "properties": {
                "eventType": { "type": "string" },
                "RecordId": { "type": "integer" }
              }
            },
            "TextPayload": {
              "type": "object",
              "required": ["payloadType", "Text"],
              "properties": {
                "payloadType": { "type": "string" },
                "Text": { "type": "string" }
              }
            },
            "CountPayload": {
              "type": "object",
              "required": ["payloadType", "Count"],
              "properties": {
                "payloadType": { "type": "string" },
                "Count": { "type": "integer" }
              }
            }
          }
        }
        """;

    [Fact]
    public async Task Named_and_inline_wrappers_compose_through_nested_arrays_and_dictionaries()
    {
        var schema = await JsonSchema.FromJsonAsync(SchemaJson);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            Namespace = "OneOfWrapperCompositionFixture",
            OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic,
            JsonLibrary = CSharpJsonLibrary.NewtonsoftJson
        });
        var generatedCode = generator.GenerateFile("Root");
        var assembly = CSharpCompiler.AssertCompile(generatedCode, returnAssembly: true);
        var rootType = assembly.GetType("OneOfWrapperCompositionFixture.Root", throwOnError: true);
        var input = """
            {
              "Choice": { "kind": "dog", "BarkCount": 3 },
              "Container": {
                "Choices": [
                  { "kind": "cat", "Lives": 9 },
                  { "kind": "dog", "BarkCount": 2 }
                ],
                "ByName": {
                  "first": { "kind": "dog", "BarkCount": 1 },
                  "second": { "kind": "cat", "Lives": 7 }
                }
              },
              "InlineChoices": [
                { "eventType": "created", "Actor": "Ada" },
                { "eventType": "deleted", "RecordId": 42 }
              ],
              "InlineByName": {
                "first": { "payloadType": "text", "Text": "hello" },
                "second": { "payloadType": "count", "Count": 5 }
              }
            }
            """;

        var root = JsonConvert.DeserializeObject(input, rootType);
        var choice = GetJsonProperty(root, "Choice");
        AssertMappedDto(choice, "Dog");

        var container = GetJsonProperty(root, "Container");
        var choices = ((IEnumerable)GetJsonProperty(container, "Choices")).Cast<object>().ToArray();
        Assert.Equal(2, choices.Length);
        AssertMappedDto(choices[0], "Cat");
        AssertMappedDto(choices[1], "Dog");

        var byName = (IDictionary)GetJsonProperty(container, "ByName");
        AssertMappedDto(byName["first"], "Dog");
        AssertMappedDto(byName["second"], "Cat");

        var inlineChoices = ((IEnumerable)GetJsonProperty(root, "InlineChoices")).Cast<object>().ToArray();
        Assert.Equal(2, inlineChoices.Length);
        AssertMappedDto(inlineChoices[0], "CreatedEvent");
        AssertMappedDto(inlineChoices[1], "DeletedEvent");

        var inlineByName = (IDictionary)GetJsonProperty(root, "InlineByName");
        AssertMappedDto(inlineByName["first"], "TextPayload");
        AssertMappedDto(inlineByName["second"], "CountPayload");

        var serialized = JObject.Parse(JsonConvert.SerializeObject(root));
        Assert.Equal("dog", (string)serialized["Choice"]["kind"]);
        Assert.Equal("cat", (string)serialized["Container"]["Choices"][0]["kind"]);
        Assert.Equal("dog", (string)serialized["Container"]["ByName"]["first"]["kind"]);
        Assert.Equal("created", (string)serialized["InlineChoices"][0]["eventType"]);
        Assert.Equal("count", (string)serialized["InlineByName"]["second"]["payloadType"]);

        var roundTripped = JsonConvert.DeserializeObject(serialized.ToString(), rootType);
        AssertMappedDto(GetJsonProperty(roundTripped, "Choice"), "Dog");
        var roundTrippedContainer = GetJsonProperty(roundTripped, "Container");
        AssertMappedDto(((IEnumerable)GetJsonProperty(roundTrippedContainer, "Choices")).Cast<object>().First(), "Cat");
        AssertMappedDto(((IDictionary)GetJsonProperty(roundTrippedContainer, "ByName"))["second"], "Cat");
        AssertMappedDto(((IEnumerable)GetJsonProperty(roundTripped, "InlineChoices")).Cast<object>().First(), "CreatedEvent");
        AssertMappedDto(((IDictionary)GetJsonProperty(roundTripped, "InlineByName"))["second"], "CountPayload");
    }

    private static void AssertMappedDto(object wrapper, string expectedTypeName)
    {
        var tryGetMethods = wrapper.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.Name == "TryGet" && method.GetParameters().Length == 1)
            .ToArray();
        Assert.NotEmpty(tryGetMethods);

        foreach (var method in tryGetMethods)
        {
            var arguments = new object[] { null };
            if ((bool)method.Invoke(wrapper, arguments))
            {
                Assert.Equal(expectedTypeName, arguments[0].GetType().Name);
                return;
            }
        }

        Assert.Fail($"No generated TryGet overload matched {expectedTypeName}.");
    }

    private static object GetJsonProperty(object instance, string jsonName) => FindJsonProperty(instance.GetType(), jsonName).GetValue(instance);

    private static PropertyInfo FindJsonProperty(Type type, string jsonName) => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Single(property => property.GetCustomAttribute<JsonPropertyAttribute>()?.PropertyName == jsonName);
}
