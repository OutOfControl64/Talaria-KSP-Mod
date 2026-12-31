using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

public class JsonReaderTest {
  [Fact]
  public void ParsesAllValueKinds() {
    var root = (Dictionary<string, object>)JsonReader.Parse(
        "﻿ { \"a\": [1, -2.5e3, true, false, null], " +
        "\"s\": \"x\\\"\\\\\\/\\n\\u0394v\", \"o\": {} }");
    var a = (List<object>)root["a"];
    Assert.Equal(new object[] {1.0, -2500.0, true, false, null}, a);
    Assert.Equal("x\"\\/\nΔv", root["s"]);
    Assert.Empty((Dictionary<string, object>)root["o"]);
  }

  [Fact]
  public void KeepsNonAsciiText() {
    Assert.Equal("Lévy", JsonReader.Parse("\"Lévy\""));
  }

  [Fact]
  public void RoundTripsDoubles() {
    Assert.Equal(0.1 + 0.2, JsonReader.Parse(Json.Number(0.1 + 0.2)));
  }

  [Theory]
  [InlineData("")]
  [InlineData("{")]
  [InlineData("[1,]")]
  [InlineData("{\"a\" 1}")]
  [InlineData("\"unterminated")]
  [InlineData("tru")]
  [InlineData("1 2")]
  [InlineData("{'a': 1}")]
  [InlineData("\"bad \\q escape\"")]
  public void RejectsMalformedInput(string text) {
    Assert.Throws<FormatException>(() => JsonReader.Parse(text));
  }

  [Fact]
  public void LimitsTheNesting() {
    string Nested(int depth) =>
        new string('[', depth) + new string(']', depth);
    Assert.NotNull(JsonReader.Parse(Nested(JsonReader.MaxDepth)));
    Assert.Throws<FormatException>(
        () => JsonReader.Parse(Nested(JsonReader.MaxDepth + 1)));
    // Not a stack overflow.
    Assert.Throws<FormatException>(
        () => JsonReader.Parse(new string('[', 1000000)));
    // Siblings do not count.
    Assert.NotNull(JsonReader.Parse(
        "[" + string.Join(",", Enumerable.Repeat("{\"a\":[1]}", 200)) + "]"));
  }

  [Fact]
  public void WritesNonFiniteNumbersAsNull() {
    Assert.Equal("[1.5,null,null,null]",
                 Json.Array(1.5, double.NaN, double.PositiveInfinity,
                            double.NegativeInfinity));
    Assert.Null(((Dictionary<string, object>)
                 JsonReader.Parse("{" + Json.Field("x", double.NaN) + "}"))
                    ["x"]);
  }
}

}  // namespace Talaria.Tests
