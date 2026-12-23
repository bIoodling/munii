using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Munii;

internal sealed record Plan(string Id, string Name)
{
    public override string ToString() => Name;
}

internal sealed class PowerPlan : ISetting
{
    public string Id => "power.active-plan";

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")]
    private static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr subgroup,
        uint access, uint index, [Out] byte[] buffer, ref uint size);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr subgroup,
        IntPtr setting, [Out] byte[]? buffer, ref uint size);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    private static void Check(uint result)
    {
        if (result != 0) throw new Win32Exception((int)result);
    }

    public string Read()
    {
        Check(PowerGetActiveScheme(IntPtr.Zero, out var pointer));
        try { return Marshal.PtrToStructure<Guid>(pointer).ToString("D"); }
        finally { LocalFree(pointer); }
    }

    public void Write(string value)
    {
        var guid = Guid.Parse(value);
        Check(PowerSetActiveScheme(IntPtr.Zero, ref guid));
    }

    public static IReadOnlyList<Plan> Available()
    {
        var plans = new List<Plan>();
        for (uint index = 0; ; index++)
        {
            var data = new byte[16];
            uint size = (uint)data.Length;
            uint result = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, index, data, ref size);
            if (result == 259) break;
            Check(result);
            var guid = new Guid(data);
            plans.Add(new Plan(guid.ToString("D"), FriendlyName(guid)));
        }
        return plans;
    }

    private static string FriendlyName(Guid guid)
    {
        uint size = 0;
        uint result = PowerReadFriendlyName(IntPtr.Zero, ref guid, IntPtr.Zero, IntPtr.Zero, null, ref size);
        if (result != 0 && result != 234) Check(result);
        if (size == 0) return guid.ToString("D");
        var buffer = new byte[size];
        Check(PowerReadFriendlyName(IntPtr.Zero, ref guid, IntPtr.Zero, IntPtr.Zero, buffer, ref size));
        return Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }
}
