using NJsonSchema.CodeGeneration.CSharp;
using NJsonSchema.CodeGeneration.CSharp.Tests;

namespace NJsonSchema.CodeGeneration.Tests.CSharp;

public class NumberTests
{
    [Fact]
    public async Task When_number_has_no_format_then_default_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema);

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_number_has_decimal_format_then_decimal_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number"",
                        ""format"": ""decimal""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema);

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_number_has_double_format_then_double_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number"",
                        ""format"": ""double""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema);

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_number_has_float_format_then_float_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number"",
                        ""format"": ""float""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema);

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_number_type_setting_is_defined_then_setting_type_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            NumberType = "customNumberType"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
    }

    [Fact]
    public async Task When_number_type_setting_is_whitespace_then_double_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            NumberType = " \t\n"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_number_type_setting_is_null_then_double_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number"",
                        ""nullable"": true
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            NumberType = null!
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }
   
    [Fact]
    public async Task When_number_float_type_setting_is_defined_then_setting_type_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number"",
                        ""format"":""float"",
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            NumberFloatType = "customFloatType"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
    }

    [Fact]
    public async Task When_number_double_type_setting_is_defined_then_setting_type_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number"",
                        ""format"":""double"",
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            NumberDoubleType = "customDoubleType"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
    }

    [Fact]
    public async Task When_number_decimal_type_setting_is_defined_then_setting_type_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""amount"" : {
                        ""type"":""number"",
                        ""format"":""decimal"",
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            NumberDecimalType = "customDecimalType"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
    }

    [Fact]
    public async Task When_integer_has_no_format_then_default_int_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"", 
                ""properties"": {
                    ""count"" : {
                        ""type"":""integer""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema);

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_integer_type_setting_is_defined_then_setting_type_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"",
                ""properties"": {
                    ""count"" : {
                        ""type"":""integer""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            IntegerType = "long"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        await VerifyHelper.Verify(code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_integer_has_int32_format_and_integer_type_is_long_then_int_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"",
                ""properties"": {
                    ""count"" : {
                        ""type"":""integer"",
                        ""format"":""int32""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            IntegerType = "long"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        Assert.Contains("public int Count", code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_integer_has_int64_format_and_integer_type_is_int_then_long_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"",
                ""properties"": {
                    ""count"" : {
                        ""type"":""integer"",
                        ""format"":""int64""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema);

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        Assert.Contains("public long Count", code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_integer_has_uint32_format_then_uint_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"",
                ""required"": [ ""count"", ""limit"" ],
                ""properties"": {
                    ""count"" : {
                        ""type"":""integer"",
                        ""format"":""uint32""
                    },
                    ""optionalCount"" : {
                        ""type"":[""integer"", ""null""],
                        ""format"":""uint32""
                    },
                    ""limit"" : {
                        ""type"":""integer"",
                        ""format"":""uint32"",
                        ""default"":4294967295
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            ClassStyle = CSharpClassStyle.Poco,
            IntegerType = "long"
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        Assert.Contains("public uint Count", code);
        Assert.Contains("public uint? OptionalCount", code);
        Assert.Contains("public uint Limit { get; set; } = 4294967295U;", code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_uint32_integer_has_exclusive_range_then_range_attribute_is_adjusted()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"",
                ""properties"": {
                    ""count"" : {
                        ""type"":""integer"",
                        ""format"":""uint32"",
                        ""minimum"":0,
                        ""exclusiveMinimum"":true,
                        ""maximum"":4294967295,
                        ""exclusiveMaximum"":true
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema);

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        Assert.Contains("Range(1U, 4294967294U)", code);
        CSharpCompiler.AssertCompile(code);
    }

    [Fact]
    public async Task When_integer_type_setting_is_null_then_int_is_generated()
    {
        // Arrange
        var json =
            @"{
                ""type"": ""object"",
                ""properties"": {
                    ""count"" : {
                        ""type"":""integer""
                    }
                }
            }";
        var schema = await JsonSchema.FromJsonAsync(json);
        var generator = new CSharpGenerator(schema, new CSharpGeneratorSettings
        {
            IntegerType = null
        });

        // Act
        var code = generator.GenerateFile("MyClass");

        // Assert
        Assert.Contains("public int Count", code);
        CSharpCompiler.AssertCompile(code);
    }
}