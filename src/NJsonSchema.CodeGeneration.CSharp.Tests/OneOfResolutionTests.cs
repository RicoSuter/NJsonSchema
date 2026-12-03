using NJsonSchema.CodeGeneration.CSharp;

namespace NJsonSchema.CodeGeneration.Tests.CSharp
{
    public class OneOfResolutionTests
    {
        [Fact]
        public async Task Polymorphic_mode_resolves_reversed_siblings_to_the_common_base()
        {
            var dogThenCat = await GenerateAsync(CreateAnimalUnion("Dog", "Cat"));
            var catThenDog = await GenerateAsync(CreateAnimalUnion("Cat", "Dog"));

            AssertPropertyType(dogThenCat, "Animal", "Pet");
            AssertPropertyType(catThenDog, "Animal", "Pet");
        }

        [Fact]
        public async Task Polymorphic_mode_uses_mapping_for_a_base_self_variant_even_when_its_key_differs_from_its_name()
        {
            var code = await GenerateAsync("""
                {
                  "type": "object",
                  "properties": {
                    "Pet": {
                      "oneOf": [
                        { "$ref": "#/definitions/Dog" },
                        { "$ref": "#/definitions/Animal" }
                      ]
                    }
                  },
                  "definitions": {
                    "Animal": {
                      "type": "object",
                      "required": ["kind"],
                      "properties": { "kind": { "type": "string" } },
                      "discriminator": {
                        "propertyName": "kind",
                        "mapping": {
                          "animal-base": "#/definitions/Animal",
                          "dog": "#/definitions/Dog"
                        }
                      }
                    },
                    "Dog": {
                      "allOf": [
                        { "$ref": "#/definitions/Animal" },
                        { "type": "object", "properties": { "bark": { "type": "boolean" } } }
                      ]
                    }
                  }
                }
                """);

            AssertPropertyType(code, "Animal", "Pet");
        }

        [Fact]
        public async Task Polymorphic_mode_walks_multilevel_inheritance_to_the_nearest_common_base()
        {
            var code = await GenerateAsync("""
                {
                  "type": "object",
                  "properties": {
                    "Creature": {
                      "oneOf": [
                        { "$ref": "#/definitions/PersianCat" },
                        { "$ref": "#/definitions/GoldenRetriever" }
                      ]
                    }
                  },
                  "definitions": {
                    "Animal": {
                      "type": "object",
                      "required": ["kind"],
                      "properties": { "kind": { "type": "string" } },
                      "discriminator": {
                        "propertyName": "kind",
                        "mapping": {
                          "persian-cat": "#/definitions/PersianCat",
                          "golden-retriever": "#/definitions/GoldenRetriever"
                        }
                      }
                    },
                    "Mammal": {
                      "allOf": [
                        { "$ref": "#/definitions/Animal" },
                        { "type": "object", "properties": { "furColor": { "type": "string" } } }
                      ]
                    },
                    "PersianCat": {
                      "allOf": [
                        { "$ref": "#/definitions/Mammal" },
                        { "type": "object", "properties": { "whiskers": { "type": "integer" } } }
                      ]
                    },
                    "GoldenRetriever": {
                      "allOf": [
                        { "$ref": "#/definitions/Mammal" },
                        { "type": "object", "properties": { "goodWithKids": { "type": "boolean" } } }
                      ]
                    }
                  }
                }
                """);

            AssertPropertyType(code, "Mammal", "Creature");
        }

        [Fact]
        public async Task Polymorphic_mode_preserves_null_from_an_explicit_null_alternative()
        {
            var code = await GenerateAsync("""
                {
                  "type": "object",
                  "properties": {
                    "Pet": {
                      "oneOf": [
                        { "type": "null" },
                        { "$ref": "#/definitions/PetDetails" }
                      ]
                    }
                  },
                  "definitions": {
                    "PetDetails": {
                      "type": "object",
                      "properties": { "name": { "type": "string" } }
                    }
                  }
                }
                """, nullableReferenceTypes: true);

            AssertPropertyType(code, "PetDetails?", "Pet");
        }

        [Fact]
        public async Task Polymorphic_mode_preserves_null_on_a_nullable_object_alternative()
        {
            var code = await GenerateAsync("""
                {
                  "type": "object",
                  "properties": {
                    "Payload": {
                      "oneOf": [
                        {
                          "type": ["object", "null"],
                          "properties": { "value": { "type": "string" } }
                        }
                      ]
                    }
                  }
                }
                """, nullableReferenceTypes: true);

            AssertPropertyType(code, "Payload?", "Payload");
        }

        [Fact]
        public async Task Polymorphic_mode_resolves_inline_objects_and_named_oneOf_aliases()
        {
            var code = await GenerateAsync("""
                {
                  "type": "object",
                  "properties": {
                    "InlineChoice": {
                      "oneOf": [
                        { "type": "null" },
                        {
                          "type": "object",
                          "properties": { "inlineValue": { "type": "string" } }
                        }
                      ]
                    },
                    "NamedChoice": { "$ref": "#/definitions/NamedChoice" }
                  },
                  "definitions": {
                    "NamedChoice": {
                      "oneOf": [
                        { "type": "null" },
                        { "$ref": "#/definitions/Pet" }
                      ]
                    },
                    "Pet": {
                      "type": "object",
                      "properties": { "name": { "type": "string" } }
                    }
                  }
                }
                """, nullableReferenceTypes: true);

            AssertPropertyType(code, "InlineChoice?", "InlineChoice");
            AssertPropertyType(code, "Pet?", "NamedChoice");
            Assert.DoesNotContain("public partial class NamedChoice", code);
        }

        [Fact]
        public async Task Polymorphic_mode_rejects_a_discriminator_mapping_that_disagrees_with_variant_values()
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await GenerateAsync("""
                    {
                      "type": "object",
                      "properties": {
                        "Pet": {
                          "oneOf": [
                            { "$ref": "#/definitions/Dog" },
                            { "$ref": "#/definitions/Cat" }
                          ],
                          "discriminator": {
                            "propertyName": "kind",
                            "mapping": {
                              "dog": "#/definitions/Cat",
                              "cat": "#/definitions/Dog"
                            }
                          }
                        }
                      },
                      "definitions": {
                        "Dog": {
                          "type": "object",
                          "required": ["kind"],
                          "properties": { "kind": { "type": "string", "enum": ["dog"] } }
                        },
                        "Cat": {
                          "type": "object",
                          "required": ["kind"],
                          "properties": { "kind": { "type": "string", "enum": ["cat"] } }
                        }
                      }
                    }
                    """));

            Assert.Contains("Unsupported C# oneOf", exception.Message);
        }

        [Fact]
        public async Task Polymorphic_mode_rejects_primitive_alternatives()
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await GenerateAsync("""
                    {
                      "type": "object",
                      "properties": {
                        "Choice": {
                          "oneOf": [
                            { "type": "string" },
                            { "type": "integer" }
                          ]
                        }
                      }
                    }
                    """));

            Assert.Contains("Unsupported C# oneOf", exception.Message);
        }

        [Fact]
        public async Task Polymorphic_mode_rejects_a_mixed_object_and_primitive_union()
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await GenerateAsync("""
                    {
                      "type": "object",
                      "properties": {
                        "Choice": {
                          "oneOf": [
                            {
                              "type": "object",
                              "properties": { "name": { "type": "string" } }
                            },
                            { "type": "string" }
                          ]
                        }
                      }
                    }
                    """));

            Assert.Contains("Unsupported C# oneOf", exception.Message);
        }

        [Fact]
        public async Task Polymorphic_mode_rejects_a_self_referential_oneOf_without_recursing_forever()
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await GenerateAsync("""
                    {
                      "type": "object",
                      "properties": {
                        "Choice": { "$ref": "#/definitions/Choice" }
                      },
                      "definitions": {
                        "Choice": {
                          "oneOf": [
                            { "$ref": "#/definitions/Choice" }
                          ]
                        }
                      }
                    }
                    """));

            Assert.Contains("Unsupported C# oneOf", exception.Message);
            Assert.Contains("cyclic", exception.Message);
        }

        [Fact]
        public async Task OneOf_resolution_defaults_to_legacy_and_keeps_the_first_non_null_alternative()
        {
            var settings = new CSharpGeneratorSettings();
            Assert.Equal(CSharpOneOfResolutionMode.Legacy, settings.OneOfResolutionMode);

            var code = await GenerateAsync(CreateAnimalUnion("Dog", "Cat"), settings);

            AssertPropertyType(code, "Dog", "Pet");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Nullable_alias_does_not_rename_the_named_wrapper(bool aliasFirst)
        {
            const string choice = """
                "Choice": {
                  "oneOf": [{ "$ref": "#/definitions/Left" }, { "$ref": "#/definitions/Right" }],
                  "discriminator": { "propertyName": "kind", "mapping": {
                    "left": "#/definitions/Left", "right": "#/definitions/Right"
                  } }
                }
                """;
            const string alias = """
                "MaybeChoice": { "oneOf": [{ "$ref": "#/definitions/Choice" }, { "type": "null" }] }
                """;
            var code = await GenerateAsync($$"""
                { "type": "object", "properties": {
                    "selected": { "$ref": "#/definitions/Choice" },
                    "optional": { "$ref": "#/definitions/MaybeChoice" }
                  }, "definitions": {
                    {{(aliasFirst ? $"{alias}, {choice}" : $"{choice}, {alias}")}},
                    "Left": { "type": "object", "required": ["kind"], "properties": { "kind": { "type": "string" } } },
                    "Right": { "type": "object", "required": ["kind"], "properties": { "kind": { "type": "string" } } }
                  }
                }
                """, nullableReferenceTypes: true);

            AssertPropertyType(code, "Choice", "Selected");
            AssertPropertyType(code, "Choice?", "Optional");
            Assert.Contains("sealed partial class Choice", code);
            Assert.DoesNotContain("sealed partial class MaybeChoice", code);
        }

        [Fact]
        public async Task Equivalent_inline_union_reuses_its_named_wrapper()
        {
            var code = await GenerateAsync("""
                {
                  "type": "object",
                  "properties": {
                    "inline": {
                      "oneOf": [{ "$ref": "#/definitions/Right" }, { "$ref": "#/definitions/Left" }, { "type": "null" }],
                      "discriminator": { "propertyName": "kind", "mapping": { "r": "#/definitions/Right", "l": "#/definitions/Left" } }
                    },
                    "named": { "$ref": "#/definitions/Selection" }
                  },
                  "definitions": {
                    "Selection": {
                      "oneOf": [{ "$ref": "#/definitions/Left" }, { "$ref": "#/definitions/Right" }],
                      "discriminator": { "propertyName": "kind", "mapping": { "l": "#/definitions/Left", "r": "#/definitions/Right" } }
                    },
                    "Left": { "type": "object", "required": ["kind"], "properties": { "kind": { "type": "string" } } },
                    "Right": { "type": "object", "required": ["kind"], "properties": { "kind": { "type": "string" } } }
                  }
                }
                """, nullableReferenceTypes: true);

            AssertPropertyType(code, "Selection?", "Inline");
            AssertPropertyType(code, "Selection", "Named");
            Assert.DoesNotContain("sealed partial class Inline", code);
        }

        [Fact]
        public async Task Helper_name_cannot_collide_with_a_generated_DTO()
        {
            var json = Newtonsoft.Json.Linq.JObject.Parse(CreateAnimalUnion("Dog", "Cat"));
            json["definitions"]["JsonOneOfInheritanceConverter"] = Newtonsoft.Json.Linq.JObject.Parse(
                """{ "type": "object", "properties": { "dtoValue": { "type": "string" } } }""");
            var code = await GenerateAsync(json.ToString());

            Assert.Contains("internal sealed class JsonOneOfInheritanceConverter :", code);
            Assert.Contains("partial class JsonOneOfInheritanceConverter2", code);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Union_discriminator_property_must_repeat_the_inherited_schema(bool sameReference)
        {
            var json = Newtonsoft.Json.Linq.JObject.Parse(CreateAnimalUnion("Dog", "Cat"));
            json["definitions"]["DiscriminatorValue"] = Newtonsoft.Json.Linq.JObject.Parse(
                """{ "type": "string", "enum": ["dog", "cat"] }""");
            json["definitions"]["DifferentDiscriminatorValue"] = Newtonsoft.Json.Linq.JObject.Parse(
                """{ "type": "string", "enum": ["dog"] }""");
            json["definitions"]["Animal"]["properties"]["kind"] = new Newtonsoft.Json.Linq.JObject { ["$ref"] = "#/definitions/DiscriminatorValue" };
            var sibling = sameReference ? "DiscriminatorValue" : "DifferentDiscriminatorValue";
            json["properties"]["Pet"]["properties"] = new Newtonsoft.Json.Linq.JObject
            {
                ["kind"] = new Newtonsoft.Json.Linq.JObject { ["$ref"] = "#/definitions/" + sibling }
            };

            if (sameReference)
            {
                AssertPropertyType(await GenerateAsync(json.ToString()), "Animal", "Pet");
            }
            else
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => GenerateAsync(json.ToString()));
                Assert.Contains("must repeat the discriminator schema", error.GetBaseException().Message);
            }
        }

        [Theory]
        [InlineData("Animal")]
        [InlineData("Dog")]
        public async Task A_shared_converter_cannot_silently_change_an_ordinary_use(string dto)
        {
            var json = Newtonsoft.Json.Linq.JObject.Parse(CreateAnimalUnion("Dog", "Cat"));
            json["properties"]["Ordinary"] = new Newtonsoft.Json.Linq.JObject { ["$ref"] = "#/definitions/" + dto };

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => GenerateAsync(json.ToString()));
            Assert.Contains("would also change ordinary use", error.GetBaseException().Message);
        }

        private static string CreateAnimalUnion(string first, string second) => $$"""
            {
              "type": "object",
              "properties": {
                "Pet": {
                  "oneOf": [
                    { "$ref": "#/definitions/{{first}}" },
                    { "$ref": "#/definitions/{{second}}" }
                  ]
                }
              },
              "definitions": {
                "Animal": {
                  "type": "object",
                  "required": ["kind"],
                  "properties": { "kind": { "type": "string" } },
                  "discriminator": {
                    "propertyName": "kind",
                    "mapping": {
                      "dog": "#/definitions/Dog",
                      "cat": "#/definitions/Cat"
                    }
                  }
                },
                "Dog": {
                  "allOf": [
                    { "$ref": "#/definitions/Animal" },
                    { "type": "object", "properties": { "bark": { "type": "boolean" } } }
                  ]
                },
                "Cat": {
                  "allOf": [
                    { "$ref": "#/definitions/Animal" },
                    { "type": "object", "properties": { "lives": { "type": "integer" } } }
                  ]
                }
              }
            }
            """;

        private static async Task<string> GenerateAsync(string schemaJson, CSharpGeneratorSettings settings = null,
            bool nullableReferenceTypes = false)
        {
            var schema = await JsonSchema.FromJsonAsync(schemaJson);
            settings ??= new CSharpGeneratorSettings
            {
                OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic
            };
            settings.GenerateNullableReferenceTypes = nullableReferenceTypes;

            return new CSharpGenerator(schema, settings).GenerateFile("Root");
        }

        private static void AssertPropertyType(string code, string typeName, string propertyName)
        {
            Assert.Contains($"public {typeName} {propertyName}", code);
        }
    }
}
