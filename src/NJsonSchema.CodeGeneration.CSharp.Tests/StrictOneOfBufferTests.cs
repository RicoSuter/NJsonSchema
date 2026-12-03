using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NJsonSchema.CodeGeneration.CSharp.Models;

namespace NJsonSchema.CodeGeneration.CSharp.Tests;

public class StrictOneOfBufferTests
{
    private static readonly Lazy<Assembly> Contracts = new(() =>
    {
        var settings = new CSharpGeneratorSettings { GenerateNullableReferenceTypes = true };
        var utility = settings.TemplateFactory.CreateTemplate("CSharp", "JsonOneOfInheritanceConverter",
            new JsonInheritanceConverterTemplateModel(settings)).Render();
        var generator = typeof(CSharpGenerator).Assembly.GetType(
            "NJsonSchema.CodeGeneration.CSharp.CSharpOneOfUnionGenerator", throwOnError: true);
        var wrapper = (CodeArtifact)generator.GetMethod("Generate", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, ["Union", "public", "$kind", new Dictionary<string, string> { ["node"] = "Variant", ["other"] = "Other" }, true]);
        return CSharpCompiler.AssertCompile($$"""
            #nullable enable
            {{utility}}
            {{wrapper.Code}}
            public sealed class Variant
            {
                [Newtonsoft.Json.JsonProperty("$kind")]
                public string Kind { get; set; } = "node";
                public Node? Next { get; set; }
                public object? Excess { get; set; }
            }
            public sealed class Other { }
            [Newtonsoft.Json.JsonConverter(typeof(JsonOneOfInheritanceConverter), "$kind",
                new string[] { "node" }, new System.Type[] { typeof(Node) })]
            public sealed class Node
            {
                public Union? Next { get; set; }
                public object? Excess { get; set; }
            }
            public static class Factory
            {
                public static Union Wrapper(int levels, object? excess) => new Union(new Variant
                {
                    Next = levels > 1 ? Inheritance(levels - 1, excess) : null,
                    Excess = levels == 1 ? excess : null
                });
                public static Node Inheritance(int levels, object? excess) => new Node
                {
                    Next = levels > 1 ? Wrapper(levels - 1, excess) : null,
                    Excess = levels == 1 ? excess : null
                };
            }
            """, returnAssembly: true);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Both_converters_bound_depth_content_and_tokens_while_reading_and_writing(bool wrapper)
    {
        var settings = new JsonSerializerSettings { MaxDepth = null };
        var type = Contracts.Value.GetType(wrapper ? "Union" : "Node", throwOnError: true);
        const string Prefix = "{\"$kind\":\"node\",\"Excess\":";

        var deep = new string('[', 70) + "0" + new string(']', 70);
        var large = new string('a', 8 * 1024 * 1024);
        var wide = "[" + string.Concat(Enumerable.Repeat("0,", 262144)) + "0]";

        foreach (var (content, limit) in new[] { (deep, "depth"), ("\"" + large + "\"", "content"), (wide, "token") })
        {
            using var reader = new JsonTextReader(new StringReader(Prefix + content + ",\"Tail\":true}"));
            var error = Assert.Throws<JsonSerializationException>(() => JsonSerializer.Create(settings).Deserialize(reader, type));
            Assert.Contains($"buffer {limit} limit", error.Message);
            // The source is still at the offending token, rather than after a fully buffered object.
            Assert.Equal(limit switch
            {
                "depth" => JsonToken.StartArray,
                "content" => JsonToken.String,
                _ => JsonToken.Integer,
            }, reader.TokenType);
        }

        object deepObject = 0;
        for (var i = 0; i < 70; i++)
            deepObject = new[] { deepObject };
        foreach (var (excess, limit) in new[] { (deepObject, "depth"), (large, "content"), (new int[262145], "token") })
        {
            var error = Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(Create(wrapper, 1, excess), settings));
            Assert.Contains($"buffer {limit} limit", error.Message);
        }

        Assert.NotNull(JsonConvert.DeserializeObject(JsonConvert.SerializeObject(Create(wrapper, 4, null), settings), type, settings));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Alternating_converter_types_share_the_recursion_budget_in_both_directions(bool wrapper)
    {
        var settings = new JsonSerializerSettings { MaxDepth = null };
        var type = Contracts.Value.GetType(wrapper ? "Union" : "Node", throwOnError: true);
        var recursiveJson = string.Concat(Enumerable.Repeat("{\"$kind\":\"node\",\"Next\":", 33)) + "null" + new string('}', 33);
        var readError = Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject(recursiveJson, type, settings));
        Assert.Contains("converter recursion limit", readError.Message);
        var writeError = Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(Create(wrapper, 33, null), settings));
        Assert.Contains("converter recursion limit", writeError.Message);

        Assert.NotNull(JsonConvert.DeserializeObject(JsonConvert.SerializeObject(Create(wrapper, 4, null), settings), type, settings));
    }

    [Fact]
    public void Replaying_small_enough_objects_cannot_reset_the_aggregate_content_budget()
    {
        const int Levels = 10;
        var value = new string('a', 1024 * 1024);
        var json = string.Concat(Enumerable.Repeat("{\"$kind\":\"node\",\"Next\":", Levels - 1))
            + "{\"$kind\":\"node\",\"Excess\":\"" + value + "\"}" + new string('}', Levels - 1);
        var type = Contracts.Value.GetType("Union", throwOnError: true);
        var read = Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject(json, type));
        Assert.Contains("buffer content limit", read.Message);
        var write = Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(Create(true, Levels, value)));
        Assert.Contains("buffer content limit", write.Message);
    }

    [Fact]
    public void Custom_DTO_writer_fast_path_is_checked_before_writing_to_the_caller()
    {
        JToken deep = new JValue(0);
        for (var i = 0; i < 70; i++)
            deep = new JArray(deep);
        var payload = new JObject { ["$kind"] = "node", ["Excess"] = deep };
        var variant = Contracts.Value.GetType("Variant", throwOnError: true);
        var settings = new JsonSerializerSettings { Converters = { new CopyingConverter(variant, payload) } };
        var error = Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(Create(true, 1, null), settings));
        Assert.Contains("buffer depth limit", error.Message);
    }

    private sealed class CopyingConverter(Type targetType, JObject payload) : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == targetType;
        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
            => throw new NotSupportedException();
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            using var reader = payload.CreateReader();
            reader.MaxDepth = null;
            writer.WriteToken(reader);
        }
    }

    private static object Create(bool wrapper, int levels, object excess) => Contracts.Value.GetType("Factory", throwOnError: true)
        .GetMethod(wrapper ? "Wrapper" : "Inheritance").Invoke(null, [levels, excess]);
}
