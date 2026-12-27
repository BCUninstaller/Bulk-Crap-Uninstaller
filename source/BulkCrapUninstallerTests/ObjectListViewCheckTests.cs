using System;
using System.Windows.Forms;
using BrightIdeasSoftware;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class ObjectListViewCheckTests
    {
        [STATestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Space_TogglesFocusedRowWithoutSelection(bool initiallyChecked)
        {
            using var list = new TestListView
            {
                CheckBoxes = true,
                ShowGroups = false,
                UseCompatibleStateImageBehavior = false,
                View = View.Details
            };
            list.Columns.Add(new OLVColumn("Name", "Name"));
            list.CreateControl();
            var app = new { Name = "A" };
            list.Objects = new[] { app };

            if (initiallyChecked)
                list.CheckObject(app);

            var row = list.ModelToItem(app);

            // cclicking empty space clears the selection but the row still has focus!!
            list.FocusedItem = row;
            Assert.AreEqual(0, list.SelectedIndices.Count);

            list.PressSpace();
            Assert.AreEqual(!initiallyChecked, row.Checked);
            Assert.AreEqual(row.Checked, list.IsChecked(app));

            list.ToggleCheckObject(app);
            Assert.AreEqual(initiallyChecked, row.Checked);
            Assert.AreEqual(row.Checked, list.IsChecked(app));
        }

        private sealed class TestListView : ObjectListView
        {
            public void PressSpace()
            {
                const int WM_KEYDOWN = 0x0100;
                var message = Message.Create(Handle, WM_KEYDOWN, (IntPtr)Keys.Space, IntPtr.Zero);
                WndProc(ref message);
            }
        }
    }
}
