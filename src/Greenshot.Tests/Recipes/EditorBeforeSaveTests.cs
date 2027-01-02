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
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Greenshot.Base;
using Greenshot.Base.Core;
using Greenshot.Base.Core.Enums;
using Greenshot.Base.Core.Export;
using Greenshot.Base.Core.FileFormat;
using Greenshot.Base.Interfaces;
using Greenshot.Base.Interfaces.Plugin;
using Greenshot.Base.Recipes;
using Greenshot.Base.Recipes.Pipeline;
using Greenshot.Editor.Destinations;
using Greenshot.Recipes.Pipeline;
using Xunit;

namespace Greenshot.Tests.Recipes
{
    /// <summary>
    /// The editor opens before the file of the capture is saved: what the user does in the meantime is neither in the file nor lost.
    /// </summary>
    public sealed class EditorBeforeSaveTests : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"editor_first_{Guid.NewGuid():N}.png");

        public EditorBeforeSaveTests() => TestEnvironment.EnsureInitialized();

        public void Dispose() => File.Delete(_path);

        /// <summary>
        /// Stands for the editor: keeps the surface and runs what the user does when it is shown
        /// </summary>
        private sealed class FakeEditor : DestinationBase
        {
            private readonly Action<ISurface> _shown;

            public FakeEditor(Action<ISurface> shown) => _shown = shown;

            public override string Designation => EditorDestination.DESIGNATION;
            public override DestinationDescriptor Descriptor { get; } = new DestinationDescriptor("Editor", 1);

            public override async Task<ExportResult> ExportAsync(ExportRequest request, CancellationToken cancellationToken)
            {
                await request.Source.UseSurfaceAsync(surface =>
                {
                    _shown(surface);
                    return true;
                }, cancellationToken);
                return ExportResult.Succeeded(clearsModified: false, keepsCapture: true);
            }
        }

        private static CaptureFlowContext CreateContext(string path, string format = WellKnownFileFormats.Png)
        {
            var bitmap = new Bitmap(64, 48);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Blue);
            }

            var capture = new Capture(bitmap);
            capture.CaptureDetails.Filename = path;
            var context = new CaptureFlowContext(new CaptureRecipe("editor_first", "Editor first")) { Payload = new CapturePayload(capture) };
            context.Properties["Destination.PromptQuality"] = false;
            context.Properties["Destination.CopyPathToClipboard"] = false;
            context.Properties["Destination.SurfaceOutputSettings"] = new SurfaceOutputSettings(format);
            context.Payload.EnsureSurface().Modified = true;
            return context;
        }

        private static Task DispatchAsync(CaptureFlowContext context, Action<ISurface> shown)
            => Task.Run(() => new DestinationDispatcher().DispatchAsync(context, new IDestination[] { new Greenshot.Destinations.FileDestination(), new FakeEditor(shown) }));

        [Fact]
        public async Task Editor_OpensBeforeTheFileIsThere_AndKnowsThatTheSaveRuns()
        {
            using var context = CreateContext(_path);
            var surface = context.Payload.Surface;
            bool? fileExisted = null, pending = null;

            await DispatchAsync(context, shown =>
            {
                fileExisted = File.Exists(_path);
                pending = shown.HasPendingSave();
            });

            Assert.False(fileExisted);
            Assert.True(pending);
            Assert.True(File.Exists(_path));
            Assert.False(surface.HasPendingSave());
            Assert.Equal(_path, surface.LastSaveFullPath);
            Assert.False(surface.Modified);
            surface.Dispose();
        }

        [Fact]
        public async Task ChangeDuringTheSave_IsNotInTheFile_AndTheCaptureStaysModified()
        {
            using var context = CreateContext(_path);
            var surface = (Greenshot.Editor.Drawing.Surface)context.Payload.Surface;

            await DispatchAsync(context, _ =>
            {
                using var graphics = Graphics.FromImage(surface.Image);
                graphics.Clear(Color.Red);
                surface.Modified = true;
            });

            Assert.True(surface.Modified);
            Assert.Equal(_path, surface.LastSaveFullPath);
            using (var saved = new Bitmap(_path))
            {
                Assert.Equal(Color.Blue.ToArgb(), saved.GetPixel(10, 10).ToArgb());
            }
            surface.Dispose();
        }

        [Fact]
        public async Task FailedSave_EndsThePendingSave_AndTheCaptureStaysModifiedWithoutAFile()
        {
            using var context = CreateContext(@"1:\Inaccessible_Path_xyz123\output.png");
            var surface = context.Payload.Surface;
            bool opened = false;

            await Assert.ThrowsAsync<DestinationExportException>(() => DispatchAsync(context, _ => opened = true));

            Assert.True(opened);
            Assert.False(surface.HasPendingSave());
            Assert.True(surface.Modified);
            Assert.Null(surface.LastSaveFullPath);
            surface.Dispose();
        }

        [Fact]
        public async Task AskForFilename_SavesFirst()
        {
            // Not interactive here, so it is saved without the dialog, but the order is the one with a dialog
            using var context = CreateContext(_path);
            context.Properties["Destination.AskForFilename"] = true;
            context.UserInteraction = null;
            var surface = context.Payload.Surface;
            bool? fileExisted = null;

            await DispatchAsync(context, _ => fileExisted = File.Exists(_path));

            Assert.True(fileExisted);
            surface.Dispose();
        }

        [Fact]
        public async Task GreenshotFormat_SavesFirst()
        {
            // It is made from the elements of the surface itself, not from the snapshot
            string path = Path.ChangeExtension(_path, ".greenshot");
            try
            {
                using var context = CreateContext(path, WellKnownFileFormats.Greenshot);
                var surface = context.Payload.Surface;
                bool? fileExisted = null;

                await DispatchAsync(context, _ => fileExisted = File.Exists(path));

                Assert.True(fileExisted);
                surface.Dispose();
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
