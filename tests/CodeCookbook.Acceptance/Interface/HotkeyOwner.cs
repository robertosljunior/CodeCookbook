using System.Runtime.InteropServices;
using CodeCookbook.Testing;

namespace CodeCookbook.Acceptance.Interface;

/// <summary>Ocupa uma combinação, como faria outro programa.</summary>
internal sealed class HotkeyOwner : IDisposable
{
    private const int Id = 77;

    public HotkeyOwner(ushort[] keys)
    {
        uint modifiers = Win32.ModNoRepeat;
        foreach (var key in keys[..^1])
        {
            modifiers |= key switch
            {
                Keyboard.Alt => 1u,
                Keyboard.Control => 2u,
                Keyboard.Shift => 4u,
                _ => throw new ArgumentException("Modificador desconhecido", nameof(keys)),
            };
        }

        IsRegistered = UiHost.Invoke(() => Win32.RegisterHotKey(nint.Zero, Id, modifiers, keys[^1]));
    }

    public bool IsRegistered { get; }

    public void Dispose()
    {
        if (IsRegistered)
        {
            UiHost.Invoke(() => Win32.UnregisterHotKey(nint.Zero, Id));
        }
    }
}

/// <summary>Conexões abertas pelo processo, lidas da tabela do próprio Windows.</summary>
internal static partial class Connections
{
    private const int TcpOwnerPidAll = 5;
    private const int UdpOwnerPid = 1;

    public static int CountOf(uint process)
    {
        var total = 0;
        foreach (var family in new[] { 2, 23 })
        {
            total += Count(process, family, tcp: true) + Count(process, family, tcp: false);
        }

        return total;
    }

    private static int Count(uint process, int family, bool tcp)
    {
        var size = 0;
        _ = tcp ? GetExtendedTcpTable(nint.Zero, ref size, false, family, TcpOwnerPidAll, 0) : GetExtendedUdpTable(nint.Zero, ref size, false, family, UdpOwnerPid, 0);
        size += 4096;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            var error = tcp ? GetExtendedTcpTable(buffer, ref size, false, family, TcpOwnerPidAll, 0) : GetExtendedUdpTable(buffer, ref size, false, family, UdpOwnerPid, 0);
            if (error != 0)
            {
                throw new InvalidOperationException($"A tabela de conexões não pôde ser lida ({error}).");
            }

            // Tamanho de cada linha e posição do identificador do processo, conforme iphlpapi.h.
            var (row, offset) = (tcp, family) switch
            {
                (true, 2) => (24, 20),
                (true, _) => (56, 52),
                (false, 2) => (12, 8),
                _ => (28, 24),
            };
            var count = Marshal.ReadInt32(buffer);
            var found = 0;
            for (var i = 0; i < count; i++)
            {
                found += (uint)Marshal.ReadInt32(buffer, 4 + (i * row) + offset) == process ? 1 : 0;
            }

            return found;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [LibraryImport("iphlpapi.dll")]
    private static partial int GetExtendedTcpTable(nint table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool sort, int family, int kind, uint reserved);

    [LibraryImport("iphlpapi.dll")]
    private static partial int GetExtendedUdpTable(nint table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool sort, int family, int kind, uint reserved);
}

internal sealed record MonitorArea(nint Handle, Win32.Rect Work, double Scale);

internal static partial class Monitors
{
    private delegate bool MonitorVisitor(nint monitor, nint context, nint bounds, nint state);

    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Size;
        public Win32.Rect Bounds;
        public Win32.Rect Work;
        public uint Flags;
    }

    /// <summary>O monitor principal vem primeiro.</summary>
    public static IReadOnlyList<MonitorArea> All()
    {
        var found = new List<(MonitorArea Area, bool IsPrimary)>();
        EnumDisplayMonitors(nint.Zero, nint.Zero, (monitor, _, _, _) =>
        {
            var info = new Info { Size = (uint)Marshal.SizeOf<Info>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                _ = GetDpiForMonitor(monitor, 0, out var dpi, out _);
                found.Add((new(monitor, info.Work, dpi / 96.0), (info.Flags & 1) == 1));
            }

            return true;
        }, nint.Zero);
        return [.. found.OrderByDescending(f => f.IsPrimary).Select(f => f.Area)];
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayMonitors(nint context, nint clip, MonitorVisitor visitor, nint state);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref Info info);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
}
