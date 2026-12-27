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
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Dapplo.Ini;
using Dapplo.Windows.Common.Structs;
using Greenshot.Editor.Configuration;
using Greenshot.Editor.Drawing;
using Greenshot.Editor.Forms;
using Xunit;

namespace Greenshot.Tests.Editor
{
    /// <summary>
    /// With "Match the editor window size to the capture" there is no empty space around the capture
    /// </summary>
    public class EditorWindowFitTests
    {
        private static readonly Size CaptureSize = new(700, 430);

        public EditorWindowFitTests() => TestEnvironment.EnsureInitialized();

        [Theory]
        [InlineData(false, 400, 400)]
        [InlineData(true, 400, 400)]
        [InlineData(false, 1000, 700)]
        [InlineData(true, 1000, 700)]
        public void NewWindow_HasNoEmptySpaceAroundTheCapture(bool tabs, int lastWidth, int lastHeight)
        {
            RunWithEditor(tabs, new Size(lastWidth, lastHeight), (editor, canvasArea) =>
            {
                Assert.Equal(tabs, editor.TabStrip.Visible);
                Assert.Equal(CaptureSize, canvasArea.ClientSize);
            });
        }

        [Fact]
        public void WindowWithScrollBars_HasNoEmptySpaceAfterItIsFitted()
        {
            RunWithEditor(false, new Size(1000, 700), (editor, canvasArea) =>
            {
                editor.Location = Point.Empty;
                editor.Size = new Size(500, 400);
                Application.DoEvents();
                Assert.True(canvasArea.HorizontalScroll.Visible && canvasArea.VerticalScroll.Visible);

                // The window is fitted again when the capture gets another size, e.g. after a crop
                typeof(ImageEditorForm).GetMethod("SurfaceSizeChanged", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(editor, new object[] { editor, EventArgs.Empty });
                Application.DoEvents();
                Assert.Equal(CaptureSize, canvasArea.ClientSize);
            });
        }

        private static void RunWithEditor(bool tabs, Size lastWindowSize, Action<ImageEditorForm, Panel> test)
        {
            Exception failure = null;
            var uiThread = new Thread(() =>
            {
                var configuration = IniConfigRegistry.GetSection<IEditorConfiguration>();
                bool tabsBefore = configuration.EditorTabs;
                var positionBefore = configuration.WindowNormalPosition;
                try
                {
                    configuration.EditorTabs = tabs;
                    // The new window starts where the last one was closed
                    configuration.WindowNormalPosition = new NativeRect(10, 10, lastWindowSize.Width, lastWindowSize.Height);
                    using var editor = new ImageEditorForm(new Surface(new Bitmap(CaptureSize.Width, CaptureSize.Height)), true, true);
                    editor.Show();
                    Application.DoEvents();
                    var canvasArea = (Panel)typeof(ImageEditorForm).GetField("panel1", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(editor);
                    test(editor, canvasArea);
                    // Disposed and not closed: closing stores the placement in greenshot.ini, which the tests don't have
                    editor.Hide();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    configuration.EditorTabs = tabsBefore;
                    configuration.WindowNormalPosition = positionBefore;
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
