using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BulkCrapUninstaller;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests.Functions
{
    [TestClass]
    public class InstallationVerifierTests
    {
        [TestMethod]
        public void FindBrokenAssemblies_ReportsMissingAssembly()
        {
            var references = new[] { new AssemblyName("Missing.Test.Assembly") };

            var result = InstallationVerifier.FindBrokenAssemblies(references,
                name => throw new FileNotFoundException("missing", name.Name));

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("Missing.Test.Assembly.dll", result[0]);
        }

        [TestMethod]
        public void FindBrokenAssemblies_ReportsBlockedOrCorruptedAssembly()
        {
            var references = new[] { new AssemblyName("Blocked.Test.Assembly") };

            var result = InstallationVerifier.FindBrokenAssemblies(references,
                name => throw new BadImageFormatException("blocked"));

            CollectionAssert.AreEqual(new[] { "Blocked.Test.Assembly.dll" }, result);
        }

        [TestMethod]
        public void FindBrokenAssemblies_ReportsTransitiveMissingAssemblyOnlyOnce()
        {
            var rootName = typeof(Program).Assembly.GetName();
            var references = new[] { rootName, new AssemblyName(rootName.Name) };

            var result = InstallationVerifier.FindBrokenAssemblies(references, name =>
            {
                if (string.Equals(name.Name, rootName.Name, StringComparison.OrdinalIgnoreCase))
                    return typeof(Program).Assembly;
                if (string.Equals(name.Name, "KlocTools", StringComparison.OrdinalIgnoreCase))
                    throw new FileNotFoundException("missing", name.Name);
                return Assembly.Load(name);
            });

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("KlocTools.dll", result[0]);
        }

        [TestMethod]
        public void FindBrokenAssemblies_CurrentApplicationHasAllReferences()
        {
            var result = InstallationVerifier.FindBrokenAssemblies(typeof(Program).Assembly, Assembly.Load);

            Assert.AreEqual(0, result.Count, "Missing references: " + string.Join(", ", result));
        }
    }
}
