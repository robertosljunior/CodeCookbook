using System.Runtime.InteropServices;

namespace CodeCookbook.Acceptance.Interface;

/// <summary>Chamadas usadas somente pelo teste: entrada de teclado, captura da própria janela e bloqueio da área de transferência.</summary>
internal static partial class Win32
{
    internal const uint KeyUp = 0x0002;
    internal const uint Unicode = 0x0004;
    internal const uint InputKeyboard = 1;
    internal const int DwmaCloaked = 14;
    internal const uint PrintFullContent = 2;
    internal const uint ModNoRepeat = 0x4000;
    internal const uint RightButtonUp = 0x0205;
    internal const uint LeftButtonUp = 0x0202;

    /// <summary>Muda só a posição: sem tamanho, sem ordem e sem ativar.</summary>
    internal const uint PositionOnly = 0x0001 | 0x0004 | 0x0010;

    /// <summary>Mensagem que o Explorer envia ao ícone da bandeja criado pelo Windows Forms.</summary>
    internal const uint TrayMouseMessage = 0x0400 + 1024;

    internal delegate bool WindowVisitor(nint window, nint state);

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    internal struct Input
    {
        [FieldOffset(0)]
        public uint Type;

        [FieldOffset(8)]
        public ushort Key;

        [FieldOffset(10)]
        public ushort Scan;

        [FieldOffset(12)]
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    internal static partial uint SendInput(uint count, [In] Input[] inputs, int size);

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowVisible(nint window);

    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EnumWindows(WindowVisitor visitor, nint state);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    internal static unsafe partial int GetClassName(nint window, char* name, int capacity);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    internal static partial nint GetKeyboardLayout(uint thread);

    [LibraryImport("user32.dll", EntryPoint = "VkKeyScanExW")]
    internal static partial short VkKeyScanEx(ushort character, nint layout);

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    internal static partial uint MapVirtualKey(uint code, uint type);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetLastInputInfo(ref LastInputInfo info);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    internal static partial uint GetClipboardSequenceNumber();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    internal static partial int ReleaseDC(nint window, nint context);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PrintWindow(nint window, nint context, uint flags);

    [LibraryImport("gdi32.dll")]
    internal static partial nint CreateCompatibleDC(nint context);

    [LibraryImport("gdi32.dll")]
    internal static partial nint CreateCompatibleBitmap(nint context, int width, int height);

    [LibraryImport("gdi32.dll")]
    internal static partial nint SelectObject(nint context, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DeleteDC(nint context);

    internal static uint ProcessOf(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var process);
        return process;
    }

    internal static unsafe string ClassOf(nint window)
    {
        var buffer = stackalloc char[128];
        return new string(buffer, 0, Math.Max(0, GetClassName(window, buffer, 128)));
    }
}
