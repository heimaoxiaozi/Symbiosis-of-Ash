namespace SOA.Core
{
    /// <summary>可注入随机源，测试中可固定种子；Runtime 可包一层 UnityEngine.Random。</summary>
    public interface IRandom
    {
        float Value(); // [0,1)
    }

    public class SystemRandom : IRandom
    {
        readonly System.Random _r;
        public SystemRandom(int seed) { _r = new System.Random(seed); }
        public float Value() => (float)_r.NextDouble();
    }
}
