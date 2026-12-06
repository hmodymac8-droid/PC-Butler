// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !WINDOWS
using System.Runtime.InteropServices;

namespace PCButler.Core;

/// <summary>Linux: whether a file belongs to the user running PC Butler (.NET has no call for a file's owner).</summary>
internal static class UnixOwner
{
    [DllImport("libc", SetLastError = true)] private static extern uint geteuid();
    [DllImport("libc", SetLastError = true, EntryPoint = "stat")] private static extern int Stat(string path, byte[] buffer);

    private static uint? me;

    public static bool IsMine(string path)
    {
        try
        {
            me ??= geteuid();
            // struct stat: st_uid sits at byte 28 on x86-64 and at 24 on 64-bit ARM.
            var offset = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 28 : 24;
            var buffer = new byte[256];
            return Stat(path, buffer) == 0 && BitConverter.ToUInt32(buffer, offset) == me;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return true;
        }
    }
}
#endif
