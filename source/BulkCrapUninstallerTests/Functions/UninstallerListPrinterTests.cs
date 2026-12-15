using System;
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests.Functions
{
    [TestClass]
    public class UninstallerListPrinterTests
    {
        [TestMethod]
        public void DistributeColumnWidths_SumsToAvailableWidthAndKeepsProportions()
        {
            var result = UninstallerListPrinter.DistributeColumnWidths(new[] { 250, 150, 100 }, 1000, 24);

            CollectionAssert.AreEqual(new[] { 500, 300, 200 }, result);
            Assert.AreEqual(1000, result.Sum());
        }

        [TestMethod]
        public void DistributeColumnWidths_RespectsMinimumWidth()
        {
            var result = UninstallerListPrinter.DistributeColumnWidths(new[] { 1000, 1 }, 500, 60);

            Assert.AreEqual(500, result.Sum());
            Assert.IsTrue(result.All(width => width >= 60), string.Join(", ", result));
            Assert.IsTrue(result[0] > result[1]);
        }

        [TestMethod]
        public void DistributeColumnWidths_ShrinksMinimumWhenPageIsVeryNarrow()
        {
            var result = UninstallerListPrinter.DistributeColumnWidths(new[] { 100, 100, 100 }, 50, 30);

            Assert.AreEqual(50, result.Sum());
            CollectionAssert.AreEqual(new[] { 17, 17, 16 }, result);
        }

        [TestMethod]
        public void DistributeColumnWidths_HandlesDegenerateInputs()
        {
            CollectionAssert.AreEqual(Array.Empty<int>(), UninstallerListPrinter.DistributeColumnWidths(Array.Empty<int>(), 500, 24));
            CollectionAssert.AreEqual(new[] { 300 }, UninstallerListPrinter.DistributeColumnWidths(new[] { 10 }, 300, 24));
            CollectionAssert.AreEqual(new[] { 0, 0 }, UninstallerListPrinter.DistributeColumnWidths(new[] { 10, 20 }, 0, 24));
        }
    }
}
