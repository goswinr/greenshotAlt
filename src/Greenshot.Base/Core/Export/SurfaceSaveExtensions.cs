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
using System.Threading.Tasks;
using Greenshot.Base.Interfaces;

namespace Greenshot.Base.Core.Export
{
    /// <summary>
    /// The editor shows a capture while its file is still being saved (<see cref="ISurface.PendingSave"/>)
    /// </summary>
    public static class SurfaceSaveExtensions
    {
        // A save can hang, e.g. on a network share which is gone: closing or saving the capture must still work then
        private static readonly TimeSpan MaximumWait = TimeSpan.FromSeconds(10);

        public static bool HasPendingSave(this ISurface surface) => surface.PendingSave is { IsCompleted: false };

        /// <summary>
        /// Wait until the save which runs for the surface is done. Afterwards LastSaveFullPath and Modified are right.
        /// </summary>
        /// <returns>false when the save still runs after the maximum wait</returns>
        public static async Task<bool> WaitForPendingSaveAsync(this ISurface surface)
        {
            if (!surface.HasPendingSave())
            {
                return true;
            }

            // Continues on the thread of the caller, the UI thread for the editor
            await Task.WhenAny(surface.PendingSave, Task.Delay(MaximumWait));
            return !surface.HasPendingSave();
        }
    }
}
