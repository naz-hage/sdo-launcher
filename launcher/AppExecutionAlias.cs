using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Ntools
{
    /// <summary>
    /// Provides functionality to work with AppExecutionAlias files on Windows.
    /// </summary>
    internal static class AppExecutionAlias
    {
        private const uint AppExecLinkTag = 0x8000001B;
        private const uint GenericRead = 0x80000000;
        private const uint OpenReparsePoint = 0x00200000;
        private const uint GetReparsePoint = 0x000900A8;


        /// <summary>
        /// Opens an AppExecutionAlias for the specified path.
        /// </summary>
        /// <param name="path">The path to the AppExecutionAlias.</param>
        /// <param name="executable">The resolved target path of the executable.</param>
        /// <returns>A SafeFileHandle representing the opened alias.</returns>
        internal static SafeFileHandle Open(string path, out string executable)
        {
            executable = path;
            if (!OperatingSystem.IsWindows() ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
            {
                return null;
            }

            using var probe = OpenReparsePointHandle(path, 0);
            var buffer = ReadReparsePoint(probe, path);
            if (BitConverter.ToUInt32(buffer, 0) != AppExecLinkTag)
            {
                return null;
            }

            var handle = OpenReparsePointHandle(path, GenericRead);
            try
            {
                buffer = ReadReparsePoint(handle, path);
                if (BitConverter.ToUInt32(buffer, 0) != AppExecLinkTag)
                {
                    throw new InvalidDataException($"App execution alias '{path}' changed during resolution.");
                }

                var dataLength = BitConverter.ToUInt16(buffer, 4);
                if (dataLength < 4 || dataLength + 8 > buffer.Length ||
                    (dataLength - 4) % 2 != 0 || BitConverter.ToUInt32(buffer, 8) != 3)
                {
                    throw new InvalidDataException($"Unsupported app execution alias format in '{path}'.");
                }

                // Version 3 contains package family, entry point, executable, and application type.
                var fields = new UnicodeEncoding(false, false, true)
                    .GetString(buffer, 12, dataLength - 4).Split('\0');
                if (fields.Length != 5 || fields[0].Length == 0 || fields[1].Length == 0 ||
                    !Path.IsPathFullyQualified(fields[2]) || fields[3] != "0" || fields[4].Length != 0)
                {
                    throw new InvalidDataException($"Unsupported app execution alias target in '{path}'.");
                }

                executable = fields[2];
                return handle;
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Opens a reparse point for reading.
        /// </summary>
        /// <param name="path">The path to the reparse point.</param>
        /// <param name="access">The desired access for the reparse point.</param>
        /// <returns>A SafeFileHandle representing the opened reparse point.</returns>
        private static SafeFileHandle OpenReparsePointHandle(string path, uint access)
        {
            var handle = CreateFile(path, access, FileShare.Read, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero);
            if (!handle.IsInvalid)
            {
                return handle;
            }

            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, $"Cannot open reparse point '{path}'.");
        }

        /// <summary>
        /// Reads the contents of a reparse point.
        /// </summary>
        /// <param name="handle">The handle to the reparse point.</param>
        /// <param name="path">The path to the reparse point.</param>
        /// <returns>A byte array containing the reparse point data.</returns>
        private static byte[] ReadReparsePoint(SafeFileHandle handle, string path)
        {
            var buffer = new byte[16 * 1024];
            if (!DeviceIoControl(handle, GetReparsePoint, IntPtr.Zero, 0, buffer, buffer.Length, out var bytesReturned, IntPtr.Zero))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Cannot read reparse point '{path}'.");
            }

            if (bytesReturned < 8)
            {
                throw new InvalidDataException($"Invalid reparse point '{path}'.");
            }

            Array.Resize(ref buffer, bytesReturned);
            return buffer;
        }

        /// <summary>
        /// Opens an AppExecutionAlias for the specified executable.
        /// </summary>
        /// <param name="executable">The path to the executable.</param>
        /// <param name="target">The resolved target path of the executable.</param>
        /// <returns>An AppExecutionAlias representing the opened alias.</returns>
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(
            string fileName, uint desiredAccess, FileShare shareMode, IntPtr securityAttributes,
            FileMode creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(
            SafeFileHandle device, uint controlCode, IntPtr inputBuffer, int inputBufferSize,
            byte[] outputBuffer, int outputBufferSize, out int bytesReturned, IntPtr overlapped);
    }
}
