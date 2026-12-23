using System.Runtime.InteropServices;

namespace Stt.Insertion;

/// <summary>
/// Detects whether the Focus App process runs at a high integrity level (elevated), where
/// non-elevated UIPI would silently drop injected input.
/// </summary>
public interface IIntegrityLevelChecker
{
    bool IsElevated(IntPtr windowHandle);
}

public sealed class Win32IntegrityLevelChecker : IIntegrityLevelChecker
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TOKEN_QUERY = 0x0008;
    private const int TokenIntegrityLevel = 25;
    private const uint SECURITY_MANDATORY_HIGH_RID = 0x3000;
    private const int ERROR_ACCESS_DENIED = 5;

    public bool IsElevated(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
            return false;

        if (NativeGetWindowThreadProcessId(windowHandle, out var processId) == 0 || processId == 0)
            return false;

        var process = NativeOpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == IntPtr.Zero)
            return Marshal.GetLastWin32Error() == ERROR_ACCESS_DENIED;

        try
        {
            if (!NativeOpenProcessToken(process, TOKEN_QUERY, out var token))
                return Marshal.GetLastWin32Error() == ERROR_ACCESS_DENIED;

            try
            {
                NativeGetTokenInformation(token, TokenIntegrityLevel, IntPtr.Zero, 0, out var length);
                if (length == 0)
                    return false;

                var buffer = Marshal.AllocHGlobal((int)length);
                try
                {
                    if (!NativeGetTokenInformation(token, TokenIntegrityLevel, buffer, length, out _))
                        return false;

                    var sid = Marshal.ReadIntPtr(buffer);
                    if (sid == IntPtr.Zero)
                        return false;

                    var countPointer = NativeGetSidSubAuthorityCount(sid);
                    if (countPointer == IntPtr.Zero)
                        return false;

                    var count = Marshal.ReadByte(countPointer);
                    if (count == 0)
                        return false;

                    var ridPointer = NativeGetSidSubAuthority(sid, (uint)(count - 1));
                    if (ridPointer == IntPtr.Zero)
                        return false;

                    var rid = (uint)Marshal.ReadInt32(ridPointer);
                    return rid >= SECURITY_MANDATORY_HIGH_RID;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                NativeCloseHandle(token);
            }
        }
        finally
        {
            NativeCloseHandle(process);
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    private static extern uint NativeGetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", EntryPoint = "OpenProcess", SetLastError = true)]
    private static extern IntPtr NativeOpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("advapi32.dll", EntryPoint = "OpenProcessToken", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeOpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", EntryPoint = "GetTokenInformation", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeGetTokenInformation(
        IntPtr tokenHandle,
        int tokenInformationClass,
        IntPtr tokenInformation,
        uint tokenInformationLength,
        out uint returnLength);

    [DllImport("advapi32.dll", EntryPoint = "GetSidSubAuthority")]
    private static extern IntPtr NativeGetSidSubAuthority(IntPtr pSid, uint nSubAuthority);

    [DllImport("advapi32.dll", EntryPoint = "GetSidSubAuthorityCount")]
    private static extern IntPtr NativeGetSidSubAuthorityCount(IntPtr pSid);

    [DllImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeCloseHandle(IntPtr hObject);
}
