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
using System.IO;
using System.Runtime.InteropServices;

namespace Greenshot.Base.Native
{
    /// <summary>
    /// Deletes files like the Windows Explorer does: into the Recycle Bin
    /// </summary>
    public static class RecycleBin
    {
        // FOF_NOCONFIRMATION is left out on purpose: with it a file which can't go to the Recycle Bin is deleted permanently
        // without any question, also with FOF_WANTNUKEWARNING
        [Flags]
        private enum OperationFlags : uint
        {
            // No progress window
            Silent = 0x4,
            AllowUndo = 0x40,
            NoErrorUi = 0x400,
            // An error is returned instead of skipping the file
            EarlyFailure = 0x100000
        }

        private static readonly Guid FileOperationClassId = new Guid("3ad05575-8857-4850-9277-11b85bdb8e09");

        /// <summary>
        /// Move the file to the Recycle Bin. Windows only asks when the user wants that (in the properties of the Recycle Bin), or when
        /// the file would be deleted permanently because it can't go there (e.g. on a network share). Call it on the UI thread.
        /// </summary>
        /// <param name="path">The full path of the file</param>
        /// <param name="ownerHandle">The window for the question</param>
        /// <returns>true when the file is gone, false when the user answered the question with no</returns>
        /// <exception cref="IOException">The file can't be deleted, e.g. it is missing or in use</exception>
        public static bool Delete(string path, IntPtr ownerHandle)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(new FileNotFoundException().Message, path);
            }

            IShellItem item = null;
            IFileOperation operation = null;
            try
            {
                Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out item));
                operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(FileOperationClassId, true));
                Marshal.ThrowExceptionForHR(operation.SetOperationFlags(OperationFlags.Silent | OperationFlags.AllowUndo | OperationFlags.NoErrorUi
                    | OperationFlags.EarlyFailure));
                Marshal.ThrowExceptionForHR(operation.SetOwnerWindow(ownerHandle));
                Marshal.ThrowExceptionForHR(operation.DeleteItem(item, IntPtr.Zero));
                int result = operation.PerformOperations();
                if (!File.Exists(path))
                {
                    return true;
                }

                const int cancelled = unchecked((int)0x800704C7), cancelledByUser = unchecked((int)0x80270000);
                if (result is cancelled or cancelledByUser)
                {
                    return false;
                }

                Marshal.ThrowExceptionForHR(result);
                if (operation.GetAnyOperationsAborted(out bool aborted) >= 0 && aborted)
                {
                    return false;
                }

                throw new IOException($"The file still exists: {path}");
            }
            catch (Exception ex) when (ex is not IOException)
            {
                throw new IOException(ex.Message, ex);
            }
            finally
            {
                if (operation != null)
                {
                    Marshal.ReleaseComObject(operation);
                }

                if (item != null)
                {
                    Marshal.ReleaseComObject(item);
                }
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        // Only passed on, its methods are not used
        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
        }

        // Only the used methods have their parameters, the others keep the order of the interface
        [ComImport]
        [Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            void Advise();
            void Unadvise();
            [PreserveSig]
            int SetOperationFlags(OperationFlags flags);
            void SetProgressMessage();
            void SetProgressDialog();
            void SetProperties();
            [PreserveSig]
            int SetOwnerWindow(IntPtr ownerHandle);
            void ApplyPropertiesToItem();
            void ApplyPropertiesToItems();
            void RenameItem();
            void RenameItems();
            void MoveItem();
            void MoveItems();
            void CopyItem();
            void CopyItems();
            [PreserveSig]
            int DeleteItem([MarshalAs(UnmanagedType.Interface)] IShellItem item, IntPtr progressSink);
            void DeleteItems();
            void NewItem();
            [PreserveSig]
            int PerformOperations();
            [PreserveSig]
            int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }
    }
}
