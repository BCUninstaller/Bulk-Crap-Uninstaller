using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Junk.Finders.Registry;

namespace BulkCrapUninstallerTests.Functions
{
    [TestClass]
    public class ComScannerTests
    {
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("  ")]
        [DataRow("\\")]
        [DataRow(" \\ ")]
        public void CleanProgIdTreatsBlankAsMissing(string progId)
        {
            Assert.IsNull(ComScanner.CleanProgId(progId));
        }

        [TestMethod]
        [DataRow("Contoso.Document")]
        [DataRow("Contoso.Document.1")]
        public void CleanProgIdKeepsRealNames(string progId)
        {
            Assert.AreEqual(progId, ComScanner.CleanProgId(progId));
        }
    }
}
