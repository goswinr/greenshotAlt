/*
 * Greenshot - a free and open source screenshot tool
 * Copyright (C) 2007-2026 Thomas Braun, Jens Klingen, Robin Krom
 * 
 * For more information see: https://getgreenshot.org/
 * The Greenshot project is hosted on GitHub https://github.com/greenshot/greenshot
 * 
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 * 
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 * 
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <https://www.gnu.org/licenses/>.
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Greenshot.Editor.Drawing;
using Greenshot.Editor.Forms;
using Greenshot.Editor.Tabs;
using Xunit;

namespace Greenshot.Tests.Editor
{
    /// <summary>
    /// The bin button of the editor deletes the file of the shown tab and closes this tab. The tests replace the deletion,
    /// nothing goes to the Recycle Bin.
    /// </summary>
    public class DeleteFileAndCloseTests
    {
        private const string FirstFile = @"C:\GreenshotTest\first.png";
        private const string SecondFile = @"C:\GreenshotTest\second.png";

        public DeleteFileAndCloseTests() => TestEnvironment.EnsureInitialized();

        [Fact]
        public void Button_IsOnlyActiveWhenTheShownTabHasAFile()
        {
            RunWithEditor((editor, button) =>
            {
                var first = editor.SelectedTab;
                Assert.False(button.Enabled);

                first.SetImagePath(FirstFile);
                Assert.True(button.Enabled);

                var second = AddTab(editor);
                Assert.False(button.Enabled);

                editor.SelectTab(first);
                Assert.True(button.Enabled);

                // A crop which waits for Confirm or Cancel disables the tool bar
                var crop = new CropContainer(first.Surface) { Left = 20, Top = 20, Width = 100, Height = 80 };
                first.Surface.AddElement(crop, false);
                first.Surface.SelectElement(crop);
                Assert.False(button.Enabled);

                first.Surface.RemoveElement(crop, false);
                Assert.True(button.Enabled);

                // Everything in the tool bar is enabled again after a crop, but not the bin of a capture without a file
                editor.SelectTab(second);
                Assert.False(button.Enabled);
            });
        }

        [Fact]
        public void Button_DeletesOnlyTheFileOfTheShownTabAndClosesIt()
        {
            RunWithEditor((editor, button) =>
            {
                var deleted = new List<string>();
                editor.DeleteFile = (path, _) =>
                {
                    deleted.Add(path);
                    return true;
                };
                var first = editor.SelectedTab;
                first.SetImagePath(FirstFile);
                var second = AddTab(editor);
                second.SetImagePath(SecondFile);
                // Changes after saving are not asked for
                second.Surface.Modified = true;

                button.PerformClick();

                Assert.Equal(new[] { SecondFile }, deleted);
                Assert.Same(first, Assert.Single(editor.Tabs));
                Assert.Same(first, editor.SelectedTab);
                Assert.True(button.Enabled);
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Tab_StaysOpenWhenTheFileIsNotDeleted(bool fails)
        {
            RunWithEditor((editor, button) =>
            {
                editor.DeleteFile = (_, _) => fails ? throw new IOException("In use") : false;
                AddTab(editor).SetImagePath(SecondFile);

                button.PerformClick();

                Assert.Equal(2, editor.Tabs.Count);
                Assert.Equal(fails, editor.SelectedTab.StatusIsError);
                Assert.True(button.Enabled);
            });
        }

        [Fact]
        public void Button_StaysAtTheRightEndOfTheToolBar()
        {
            RunWithEditor((editor, button) =>
            {
                var toolBar = button.Owner;
                Assert.Contains(toolBar.Items.Cast<ToolStripItem>(), item => item.Name == "btnSave");
                foreach (int width in new[] { 900, 1200, 700 })
                {
                    editor.Width = width;
                    Application.DoEvents();
                    Assert.InRange(toolBar.Width, width - 40, width);
                    Assert.InRange(toolBar.DisplayRectangle.Right - button.Bounds.Right, 0, 4);
                    Assert.False(toolBar.OverflowButton.Visible);
                    // Aligned right WinForms leaves it out of the UI Automation tree, see ToolStripEx.RightItem
                    Assert.Equal(ToolStripItemAlignment.Left, button.Alignment);
                }

                // Too narrow for all buttons: others go into the overflow menu, the bin doesn't
                editor.MinimumSize = Size.Empty;
                editor.Width = 250;
                Application.DoEvents();
                Assert.True(toolBar.OverflowButton.Visible);
                Assert.Equal(ToolStripItemPlacement.Main, button.Placement);
                Assert.InRange(button.Bounds.Right, 0, toolBar.Width);
            });
        }

        private static EditorTab AddTab(ImageEditorForm editor) => editor.AddTab(new Surface(new Bitmap(300, 200)), true, false);

        private static void RunWithEditor(Action<ImageEditorForm, ToolStripButton> test)
        {
            Exception failure = null;
            var uiThread = new Thread(() =>
            {
                try
                {
                    using var editor = new ImageEditorForm(new Surface(new Bitmap(300, 200)), true, false);
                    editor.Show();
                    var button = (ToolStripButton)typeof(ImageEditorForm).GetField("btnDeleteFile", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(editor);
                    test(editor, button);
                    // Disposed and not closed: closing stores the placement in greenshot.ini, which the tests don't have
                    editor.Hide();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            uiThread.SetApartmentState(ApartmentState.STA);
            uiThread.Start();
            Assert.True(uiThread.Join(TimeSpan.FromSeconds(30)), "The editor test timed out.");
            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
    }
}
