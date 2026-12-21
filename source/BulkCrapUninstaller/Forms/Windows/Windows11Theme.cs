/*
    Windows 11-inspired dark theme for the BCU WinForms interface.
    Uses native DWM title-bar styling where available and remains compatible
    with systems that do not support Windows 11 backdrop effects.
*/
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BulkCrapUninstaller.Forms
{
    internal static class Windows11Theme
    {
        private static readonly Color Window = Color.FromArgb(32, 33, 36);
        private static readonly Color Surface = Color.FromArgb(39, 42, 46);
        private static readonly Color Elevated = Color.FromArgb(48, 52, 57);
        private static readonly Color Border = Color.FromArgb(67, 72, 78);
        private static readonly Color Text = Color.FromArgb(238, 240, 243);
        private static readonly Color MutedText = Color.FromArgb(170, 176, 184);
        private static readonly Color Accent = Color.FromArgb(105, 166, 242);
        private static readonly Color Selection = Color.FromArgb(54, 83, 119);

        public static void Apply(Form form)
        {
            if (form == null || form.IsDisposed)
                return;

            form.BackColor = Window;
            form.ForeColor = Text;
            ApplyControls(form);
            ApplyNativeWindowStyle(form);
        }

        private static void ApplyControls(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                control.ForeColor = Text;

                if (control is Form || control is TabPage)
                    control.BackColor = Window;
                else if (control is Panel || control is GroupBox || control is SplitContainer)
                    control.BackColor = Surface;
                else if (control is TextBoxBase || control is ComboBox || control is ListBox ||
                         control is ListView || control is TreeView || control is DataGridView)
                    control.BackColor = Elevated;
                else
                    control.BackColor = Surface;

                if (control is Button button)
                {
                    button.FlatStyle = FlatStyle.Flat;
                    button.FlatAppearance.BorderColor = Border;
                    button.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 65, 72);
                    button.FlatAppearance.MouseDownBackColor = Selection;
                    button.BackColor = Elevated;
                    button.ForeColor = Text;
                }
                else if (control is TextBoxBase textBox)
                {
                    textBox.BorderStyle = BorderStyle.FixedSingle;
                }
                else if (control is ListView listView)
                {
                    listView.BorderStyle = BorderStyle.FixedSingle;
                    listView.FullRowSelect = true;
                    listView.HideSelection = false;
                }
                else if (control is TreeView treeView)
                {
                    treeView.BorderStyle = BorderStyle.FixedSingle;
                    treeView.LineColor = Border;
                }
                else if (control is DataGridView grid)
                {
                    grid.BackgroundColor = Elevated;
                    grid.GridColor = Border;
                    grid.BorderStyle = BorderStyle.None;
                    grid.EnableHeadersVisualStyles = false;
                    grid.ColumnHeadersDefaultCellStyle.BackColor = Surface;
                    grid.ColumnHeadersDefaultCellStyle.ForeColor = Text;
                    grid.DefaultCellStyle.BackColor = Elevated;
                    grid.DefaultCellStyle.ForeColor = Text;
                    grid.DefaultCellStyle.SelectionBackColor = Selection;
                    grid.DefaultCellStyle.SelectionForeColor = Color.White;
                    grid.AlternatingRowsDefaultCellStyle.BackColor = Surface;
                }
                else if (control is TabControl tabs)
                {
                    tabs.BackColor = Window;
                }

                if (control is ToolStrip toolStrip)
                    StyleToolStrip(toolStrip);

                if (control.ContextMenuStrip != null)
                    StyleToolStrip(control.ContextMenuStrip);

                if (control.HasChildren)
                    ApplyControls(control);
            }
        }

        private static void ApplyNativeWindowStyle(Form form)
        {
            try
            {
                // DWMWA_USE_IMMERSIVE_DARK_MODE and rounded window corners.
                int enabled = 1;
                DwmSetWindowAttribute(form.Handle, 20, ref enabled, sizeof(int));
                DwmSetWindowAttribute(form.Handle, 19, ref enabled, sizeof(int));
                int rounded = 2;
                DwmSetWindowAttribute(form.Handle, 33, ref rounded, sizeof(int));

                // Mica is available on Windows 11. Unsupported versions simply ignore it.
                int mica = 2;
                DwmSetWindowAttribute(form.Handle, 38, ref mica, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (ExternalException) { }
        }

        private static void StyleToolStrip(ToolStrip strip)
        {
            strip.BackColor = Surface;
            strip.ForeColor = Text;
            strip.RenderMode = ToolStripRenderMode.Professional;
            strip.Renderer = new DarkToolStripRenderer();
            foreach (ToolStripItem item in strip.Items)
            {
                item.ForeColor = Text;
                if (item is ToolStripDropDownItem dropDown)
                    StyleDropDownItems(dropDown.DropDownItems);
            }
        }

        private static void StyleDropDownItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                item.ForeColor = Text;
                if (item is ToolStripDropDownItem dropDown)
                    StyleDropDownItems(dropDown.DropDownItems);
            }
        }

        private sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
        {
            public DarkToolStripRenderer() : base(new DarkColorTable()) { }
        }

        private sealed class DarkColorTable : ProfessionalColorTable
        {
            public override Color ToolStripGradientBegin => Surface;
            public override Color ToolStripGradientMiddle => Surface;
            public override Color ToolStripGradientEnd => Surface;
            public override Color MenuStripGradientBegin => Surface;
            public override Color MenuStripGradientEnd => Surface;
            public override Color MenuItemSelected => Elevated;
            public override Color MenuItemBorder => Border;
            public override Color MenuItemPressedGradientBegin => Selection;
            public override Color MenuItemPressedGradientMiddle => Selection;
            public override Color MenuItemPressedGradientEnd => Selection;
            public override Color ImageMarginGradientBegin => Surface;
            public override Color ImageMarginGradientMiddle => Surface;
            public override Color ImageMarginGradientEnd => Surface;
            public override Color SeparatorDark => Border;
            public override Color SeparatorLight => Surface;
            public override Color StatusStripGradientBegin => Surface;
            public override Color StatusStripGradientEnd => Surface;
            public override Color ButtonSelectedHighlight => Elevated;
            public override Color ButtonSelectedBorder => Border;
            public override Color ButtonPressedHighlight => Selection;
            public override Color ButtonPressedBorder => Border;
            public override Color CheckBackground => Selection;
            public override Color CheckSelectedBackground => Selection;
            public override Color CheckPressedBackground => Selection;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);
    }
}
