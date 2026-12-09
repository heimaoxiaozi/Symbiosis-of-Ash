// NUnitLite 入口：执行本程序集中的全部 NUnit 测试。
// 用法：dotnet run --project tools/CoreTests -c Release [-- NUnitLite 参数]
//   例：-- --where "class == SOA.Tests.UtilityAITests"   只跑某个测试类
//       -- --noresult                                      不生成 TestResult.xml
// 返回码：0 = 全部通过；>0 = 失败的测试数；<0 = 运行器错误。
namespace SOA.CoreTests
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            return new NUnitLite.AutoRun(typeof(Program).Assembly).Execute(args);
        }
    }
}
