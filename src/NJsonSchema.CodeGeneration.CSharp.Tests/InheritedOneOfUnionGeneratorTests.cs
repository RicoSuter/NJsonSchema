using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NJsonSchema.CodeGeneration.CSharp.Models;

namespace NJsonSchema.CodeGeneration.CSharp.Tests;

public class InheritedOneOfUnionGeneratorTests
{
    private static readonly Lazy<Assembly> Contracts = new(() =>
    {
        var settings = new CSharpGeneratorSettings { GenerateNullableReferenceTypes = true };
        var model = new JsonInheritanceConverterTemplateModel(settings) { IncludeOneOfWrapperSupport = true };
        string Render(string template) => settings.TemplateFactory.CreateTemplate("CSharp", template, model).Render();

        // Exercise the emitted wrapper independently of classifier and naming decisions.
        var generator = typeof(CSharpGenerator).Assembly.GetType("NJsonSchema.CodeGeneration.CSharp.CSharpOneOfUnionGenerator", throwOnError: true)!;
        var mapping = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["dog"] = "Dog", ["bird"] = "Bird", ["fish"] = "Fish", ["plain"] = "Plain"
        };
        var artifact = (CodeArtifact)generator.GetMethod("GenerateInherited", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, ["Choice", "public", "kind", mapping, true]);

        return CSharpCompiler.AssertCompile($$"""
            #nullable enable
            namespace InheritedContracts
            {
                {{artifact.Code}}
                {{Render("JsonInheritanceConverter")}}
                {{Render("JsonInheritanceAttribute")}}
                {{Render("JsonOneOfInheritanceConverter")}}

                [Newtonsoft.Json.JsonConverter(typeof(JsonInheritanceConverter), "kind")]
                [JsonInheritance("dog", typeof(Unmapped))]
                [JsonInheritance("legacy-dog", typeof(Dog))]
                [JsonInheritance("legacy-bird", typeof(Bird))]
                public class Animal { }

                public class Dog : Animal
                {
                    public Animal? Child { get; set; }
                    public decimal Price { get; set; }
                }
                public class Unmapped : Dog { }
                public class Bird : Animal { }

                [Newtonsoft.Json.JsonConverter(typeof(JsonOneOfInheritanceConverter), "kind",
                    new string[] { "strict-fish" }, new System.Type[] { typeof(Fish) })]
                public class Fish
                {
                    [Newtonsoft.Json.JsonProperty("kind", Required = Newtonsoft.Json.Required.Always)]
                    public string Kind { get; set; } = "";
                }

                public class Plain
                {
                    [Newtonsoft.Json.JsonProperty("kind")]
                    public string? Kind { get; set; }
                }
            }
            """, returnAssembly: true);
    });

    [Fact]
    public void Wrapper_bypasses_only_the_immediate_inherited_converter_and_writes_its_own_key()
    {
        var settings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            MissingMemberHandling = MissingMemberHandling.Error,
            FloatParseHandling = FloatParseHandling.Decimal,
        };
        const decimal price = 1234567890.123456789012345678m;
        const string json = """{"kind":"dog","child":{"kind":"legacy-bird"},"price":1234567890.123456789012345678}""";
        var wrapped = JsonConvert.DeserializeObject(json, ContractType("Choice"), settings);
        var dog = GetAlternative(wrapped, "Dog");
        Assert.IsType(ContractType("Dog"), dog);
        Assert.IsType(ContractType("Bird"), dog.GetType().GetProperty("Child")!.GetValue(dog));
        Assert.Equal(price, dog.GetType().GetProperty("Price")!.GetValue(dog));

        using var reader = new JsonTextReader(new StringReader(JsonConvert.SerializeObject(wrapped, settings)))
        {
            FloatParseHandling = FloatParseHandling.Decimal,
        };
        var output = JObject.Load(reader);
        Assert.Equal(3, output.Count);
        Assert.Equal("dog", (string)output["kind"]);
        Assert.Equal("legacy-bird", (string)output["child"]["kind"]);
        Assert.Equal(price, (decimal)output["price"]);

        // The legacy hierarchy still resolves its own wire key to the other runtime type.
        Assert.IsType(ContractType("Unmapped"), JsonConvert.DeserializeObject("""{"kind":"dog"}""", ContractType("Animal"), settings));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject("""{"kind":"legacy-bird"}""", ContractType("Choice"), settings));
        var exactDogConstructor = ContractType("Choice").GetConstructor([ContractType("Dog")])!;
        Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() =>
            exactDogConstructor.Invoke([Activator.CreateInstance(ContractType("Unmapped"))])).InnerException);
    }

    [Fact]
    public void Wrapper_keeps_actual_discriminator_members_and_does_not_fill_in_plain_DTO_keys()
    {
        var type = ContractType("Choice");
        var wrapped = JsonConvert.DeserializeObject("""{"kind":"fish"}""", type);
        var fish = GetAlternative(wrapped, "Fish");
        var kind = fish.GetType().GetProperty("Kind")!;
        Assert.Equal("fish", kind.GetValue(fish));
        Assert.Equal("fish", (string)JObject.Parse(JsonConvert.SerializeObject(wrapped))["kind"]);

        kind.SetValue(fish, "strict-fish");
        Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(wrapped));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject("""{"kind":"fish","Kind":"strict-fish"}""", type));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(
            Activator.CreateInstance(type, Activator.CreateInstance(ContractType("Plain")))));
    }

    private static Type ContractType(string name) => Contracts.Value.GetType("InheritedContracts." + name, throwOnError: true)!;

    private static object GetAlternative(object wrapped, string typeName)
    {
        var args = new object[1];
        Assert.True((bool)wrapped.GetType().GetMethod("TryGet", [ContractType(typeName).MakeByRefType()])!.Invoke(wrapped, args));
        return args[0];
    }
}
