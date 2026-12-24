using System;
using System.ComponentModel;
using System.Security.Principal;

namespace Munii;

internal static class Program
{
    public static int Main(string[] args)
    {
        // This executable has no UI, listeners, generic command execution, or file-write operations.
        if (args.Length != 4 || args[0] != "--ipv4-dns" || !Guid.TryParseExact(args[1], "D", out var adapter))
            return 87;
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 5;
        try
        {
            if (DnsConfiguration.Normalize(args[2]) != args[2] || DnsConfiguration.Normalize(args[3]) != args[3])
                return 87;
            DnsConfiguration.Change(adapter, args[2], args[3]);
            return 0;
        }
        catch (Win32Exception e) { return e.NativeErrorCode == 0 ? 1 : e.NativeErrorCode; }
        catch (ArgumentException) { return 87; }
        catch (Exception) { return 1; }
    }
}
