using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk.Confidence;

namespace BulkCrapUninstallerTests.Junk
{
    [TestClass]
    public class ConfidenceGeneratorsTests
    {
        private static ApplicationUninstallerEntry CreateEntry(string name, string publisher = null)
        {
            return new ApplicationUninstallerEntry { RawDisplayName = name, Publisher = publisher };
        }

        [TestMethod]
        public void MatchStringToProductName_IdenticalName_IsPerfectMatch()
        {
            var result = ConfidenceGenerators.MatchStringToProductName(CreateEntry("Contoso Editor"), "Contoso Editor");

            Assert.AreEqual(0, result);
        }

        [TestMethod]
        public void MatchStringToProductName_IgnoresCaseAndUnderscores()
        {
            var result = ConfidenceGenerators.MatchStringToProductName(CreateEntry("Contoso Editor"), "CONTOSO_editor");

            Assert.AreEqual(0, result);
        }

        [TestMethod]
        public void MatchStringToProductName_FolderNameExtendsProductName_IsDodgyMatch()
        {
            var result = ConfidenceGenerators.MatchStringToProductName(CreateEntry("Contoso Editor"), "Contoso Editor Data Store");

            Assert.AreEqual(2, result);
        }

        [TestMethod]
        public void MatchStringToProductName_UnrelatedName_DoesNotMatch()
        {
            var result = ConfidenceGenerators.MatchStringToProductName(CreateEntry("Contoso Editor"), "Fabrikam Camera Tools");

            Assert.AreEqual(-1, result);
        }

        [TestMethod]
        [DataRow("Git", "git")]
        [DataRow("Tool", "tool")]
        public void MatchStringToProductName_NamesOfFourCharactersOrLess_DoNotMatch(string productName, string folderName)
        {
            var result = ConfidenceGenerators.MatchStringToProductName(CreateEntry(productName), folderName);

            Assert.AreEqual(-1, result);
        }

        [TestMethod]
        [Ignore("#520: a generic product name such as \"Update\" matches as strongly as a specific name")]
        public void MatchStringToProductName_GenericProductName_ScoresLowerThanSpecificName()
        {
            var generic = ConfidenceGenerators.MatchStringToProductName(CreateEntry("Update"), "Update");
            var specific = ConfidenceGenerators.MatchStringToProductName(CreateEntry("Contoso Editor"), "Contoso Editor");

            Assert.IsTrue(generic < specific);
        }
    }
}
