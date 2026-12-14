using System.Runtime.Serialization;
using Newtonsoft.Json;
using NJsonSchema.CodeGeneration.Tests;
using NJsonSchema.NewtonsoftJson.Converters;

namespace NJsonSchema.Tests.Generation
{
    public class JsonInheritanceConverterTests
    {
        private static readonly JsonSerializer DefaultSerializer = JsonSerializer.CreateDefault();

        [KnownType(typeof(ClassA))]
        public class BaseClass
        {
            public string PropertyA { get; set; } = "defaultA";
        }

        public class ClassA : BaseClass
        {
            public string PropertyB { get; set; } = "defaultB";
        }

        [Fact]
        public async Task When_serializing_discriminator_property_is_set()
        {
            // Arrange
            var objA = new ClassA();
            var stringWriter = new StringWriter();
            var textWriter = new JsonTextWriter(stringWriter);

            // Act
            new JsonInheritanceConverter("discriminator").WriteJson(textWriter, objA, DefaultSerializer);

            // Assert
            await VerifyHelper.Verify(stringWriter.ToString());
        }

        [Fact]
        public async Task When_serializing_discriminator_property_is_overwritten_if_already_present()
        {
            // Arrange
            var objA = new ClassA();
            var stringWriter = new StringWriter();
            var jsonWriter = new JsonTextWriter(stringWriter);

            // Act
            new JsonInheritanceConverter("PropertyA").WriteJson(jsonWriter, objA, DefaultSerializer);

            // Assert
            await VerifyHelper.Verify(stringWriter.ToString());
        }

        [Fact]
        public void When_deserializing_type_is_resolved_using_discriminator_value()
        {
            // Arrange
            var json = @"
                {
                    ""PropertyA"":""v1"",
                    ""PropertyB"":""v2"",
                    ""discriminator"":""ClassA""
                }";
            var jsonReader = new JsonTextReader(new StringReader(json));

            // Act
            var obj = new JsonInheritanceConverter("discriminator").ReadJson(jsonReader, typeof(BaseClass), null, DefaultSerializer);

            // Assert
            Assert.IsType<ClassA>(obj);

            var objA = (ClassA)obj;
            Assert.Equal("v1", objA.PropertyA);
            Assert.Equal("v2", objA.PropertyB);
        }

        [Fact]
        public void When_deserializing_existing_property_is_populated_with_discriminator_value()
        {
            // Arrange
            var json = @"
                {
                    ""PropertyA"":""ClassA"",
                    ""PropertyB"":""v2""
                }";
            var jsonReader = new JsonTextReader(new StringReader(json));

            // Act
            var obj = new JsonInheritanceConverter("PropertyA").ReadJson(jsonReader, typeof(BaseClass), null, DefaultSerializer);

            // Assert
            Assert.IsType<ClassA>(obj);

            var objA = (ClassA)obj;
            Assert.Equal("ClassA", objA.PropertyA);
            Assert.Equal("v2", objA.PropertyB);
        }

        [JsonConverter(typeof(JsonInheritanceConverter), "kind")]
        [JsonInheritance("dog", typeof(Dog))]
        public abstract class Animal
        {
        }

        public class Dog : Animal
        {
            [JsonProperty("name")]
            public string Name { get; set; }
        }

        public class Puppy : Dog
        {
        }

        public class Owner
        {
            [JsonProperty("puppy")]
            public Puppy Puppy { get; set; }
        }

        [Fact]
        public void When_deserializing_subclass_of_mapped_type_then_requested_type_is_kept()
        {
            // Arrange
            var json = @"{""puppy"":{""kind"":""dog"",""name"":""Rex""}}";

            // Act
            var owner = JsonConvert.DeserializeObject<Owner>(json);

            // Assert
            var puppy = Assert.IsType<Puppy>(owner.Puppy);
            Assert.Equal("Rex", puppy.Name);
        }

        [Fact]
        public void When_deserializing_base_type_then_mapped_subtype_is_created()
        {
            // Arrange
            var json = @"{""kind"":""dog"",""name"":""Rex""}";

            // Act
            var animal = JsonConvert.DeserializeObject<Animal>(json);

            // Assert
            var dog = Assert.IsType<Dog>(animal);
            Assert.Equal("Rex", dog.Name);
        }
    }
}
