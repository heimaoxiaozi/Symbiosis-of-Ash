using System.Collections.Generic;
using NUnit.Framework;
using SOA.Core.Save;

namespace SOA.Tests
{
    /// <summary>纯 C# JSON 读写核心（Core/Save/Json.cs）。</summary>
    public class JsonTests
    {
        [Test]
        public void Write_IntegersHaveNoDecimalPoint_FloatsRoundTrip()
        {
            var map = new Dictionary<string, object> { ["i"] = 5, ["f"] = 642.5, ["neg"] = -3 };
            string s = Json.Write(map);
            Assert.That(s, Does.Contain("\"i\":5"));
            Assert.That(s, Does.Contain("\"f\":642.5"));
            Assert.That(s, Does.Contain("\"neg\":-3"));
        }

        [Test]
        public void Write_EscapesStrings()
        {
            string s = Json.Write("a\"b\\c\nd\t");
            Assert.That(s, Is.EqualTo("\"a\\\"b\\\\c\\nd\\t\""));
        }

        [Test]
        public void Parse_NestedStructure()
        {
            var o = Json.Parse("{ \"a\": [1, 2, 3], \"b\": { \"c\": true, \"d\": null }, \"e\": \"hi\" }");
            var map = (Dictionary<string, object>)o;
            var a = (List<object>)map["a"];
            Assert.That(a.Count, Is.EqualTo(3));
            Assert.That((double)a[1], Is.EqualTo(2d));
            var b = (Dictionary<string, object>)map["b"];
            Assert.That((bool)b["c"], Is.True);
            Assert.That(b["d"], Is.Null);
            Assert.That(map["e"], Is.EqualTo("hi"));
        }

        [Test]
        public void Parse_HandlesUnicodeEscapeAndEmptyContainers()
        {
            var map = (Dictionary<string, object>)Json.Parse("{\"u\":\"\\u0041\",\"arr\":[],\"obj\":{}}");
            Assert.That(map["u"], Is.EqualTo("A"));
            Assert.That(((List<object>)map["arr"]).Count, Is.EqualTo(0));
            Assert.That(((Dictionary<string, object>)map["obj"]).Count, Is.EqualTo(0));
        }

        [Test]
        public void RoundTrip_PreservesValues()
        {
            var root = new Dictionary<string, object>
            {
                ["name"] = "蚀日残影",
                ["list"] = new List<object> { "x", 1, true, null },
                ["nested"] = new Dictionary<string, object> { ["k"] = -2.25 },
            };
            string once = Json.Write(root);
            var reparsed = Json.Parse(once);
            Assert.That(Json.Write(reparsed), Is.EqualTo(once));
        }

        [Test]
        public void Parse_RejectsTrailingGarbage()
        {
            Assert.Throws<JsonException>(() => Json.Parse("{} junk"));
        }

        [Test]
        public void Parse_RejectsUnterminatedString()
        {
            Assert.Throws<JsonException>(() => Json.Parse("{\"a\": \"oops}"));
        }

        [Test]
        public void Pretty_IsParseableBack()
        {
            var root = new Dictionary<string, object> { ["a"] = 1, ["b"] = new List<object> { 2, 3 } };
            string pretty = Json.Write(root, pretty: true);
            Assert.That(pretty, Does.Contain("\n"));
            var map = (Dictionary<string, object>)Json.Parse(pretty);
            Assert.That((double)map["a"], Is.EqualTo(1d));
        }
    }
}
