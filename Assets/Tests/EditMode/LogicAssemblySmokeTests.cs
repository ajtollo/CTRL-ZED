using CtrlZed.Logic;
using NUnit.Framework;

namespace CtrlZed.Tests
{
    public class LogicAssemblySmokeTests
    {
        [Test]
        public void TestsCanReachLogicAssembly()
        {
            // Compiles only if the test assembly references CtrlZed.Logic.
            Assert.AreEqual("CtrlZed.Logic", LogicAssembly.Name);
        }
    }
}
