using NUnit.Framework;

namespace AncientWarfare.Tests
{
    public class SmokeTest
    {
        [Test]
        public void HeadlessPipelineWorks()
        {
            Assert.AreEqual(4, 2 + 2);
        }
    }
}