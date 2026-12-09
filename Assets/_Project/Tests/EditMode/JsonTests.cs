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
        public void Write_LargeIntegersExact_NoDoublePrecisionLoss()
        {
            var map = new Dictionary<string, object>
            {
                ["ts"] = 1764979200L,                 // Unix 时间戳
                ["big"] = 9007199254740993L,           // 超过 double 安全整数范围
                ["i"] = 42,
            };
            string s = Json.Write(map);
            Assert.That(s, Does.Contain("\"ts\":1764979200"));
            Assert.That(s, Does.Contain("\"big\":9007199254740993"));
            Assert.That(s, Does.Contain("\"i\":42"));
        }

        [Test]
        public void Parse_ScientificNotation()
        {
            var arr = (List<object>)Json.Parse("[1e3, -2.5E-2, 0.0]");
            Assert.That((double)arr[0], Is.EqualTo(1000d));
            Assert.That((double)arr[1], Is.EqualTo(-0.025d));
            Assert.That((double)arr[2], Is.EqualTo(0d));
        }

        [Test]
        public void RoundTrip_ControlCharsAndQuotesInString()
        {
            var original = "line1\nline2\tTAB\u0001ctrl\"q\\b/";
            var root = new Dictionary<string, object> { ["s"] = original };
            string once = Json.Write(root);
            // 控制字符必须被转义（不出现裸换行/裸 0x01）
            Assert.That(once, Does.Contain("\\n"));
            Assert.That(once, Does.Contain("\\u0001"));
            var back = (Dictionary<string, object>)Json.Parse(once);
            Assert.That(back["s"], Is.EqualTo(original));
        }

        [Test]
        public void NegativeFloat_RoundTrips()
        {
            var root = new Dictionary<string, object> { ["x"] = -2.25, ["y"] = -3.0 };
            var back = (Dictionary<string, object>)Json.Parse(Json.Write(root));
            Assert.That((double)back["x"], Is.EqualTo(-2.25d));
            Assert.That((double)back["y"], Is.EqualTo(-3d));
        }

        [Test]
        public void Parse_RejectsMalformedNumber()
        {
            Assert.Throws<JsonException>(() => Json.Parse("12.3.4"));
        }

        [Test]
        public void Parse_RejectsEmptyAndUnterminatedContainers()
        {
            Assert.Throws<JsonException>(() => Json.Parse(""));
            Assert.Throws<JsonException>(() => Json.Parse("[1, 2"));
            Assert.Throws<JsonException>(() => Json.Parse("{\"a\":1"));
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
