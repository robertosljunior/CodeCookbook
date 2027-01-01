using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using CodeCookbook.Testing;

namespace CodeCookbook.Acceptance.Interface;

internal sealed class CheckFailedException(string message) : Exception(message);

/// <summary>Falta uma condição deste computador. O passo não conta como aprovado nem como falha.</summary>
internal sealed class SkippedException(string message) : Exception(message);

/// <summary>
/// Cópia do aplicativo em uma pasta temporária, com nome acentuado e espaços. O processo encerrado ao
/// final é sempre o que esta classe iniciou, pelo identificador guardado na abertura.
/// </summary>
internal sealed class AppUnderTest : IDisposable
{
    private readonly string workspace;
    private readonly List<Process> started = [];
    private Process? process;

    public AppUnderTest(string package)
    {
        Package = package;
        workspace = Path.Combine(Path.GetTempPath(), $"Aceitação CodeCookbook {Guid.NewGuid():N}"[..36]);
        Folder = Path.Combine(workspace, "Meu aplicativo");
        CopyPackage(Folder);
    }

    public string Package { get; }

    public string Folder { get; private set; }

    public string DataPath => Path.Combine(Folder, "data");

    public string RecipesPath => Path.Combine(DataPath, "recipes");

    public uint ProcessId => process is { HasExited: false } running ? (uint)running.Id : 0;

    /// <summary>Verdadeiro se o aplicativo terminou sem que o teste pedisse.</summary>
    public bool HasCrashed => process is { HasExited: true, ExitCode: not 0 };

    public Process Process => process ?? throw new InvalidOperationException("O aplicativo não foi iniciado.");

    public static bool IsAnotherInstanceRunning()
    {
        if (!EventWaitHandle.TryOpenExisting($@"Local\CodeCookbook.v1.{Environment.UserName}.open", out var handle))
        {
            return false;
        }

        handle.Dispose();
        return true;
    }

    /// <summary>
    /// Um passo que falhou pode ter deixado aberto o aplicativo que iniciou. Ele atenderia ao pedido da nova
    /// execução, e o passo seguinte falharia sem motivo próprio.
    /// </summary>
    public void Start(params string[] arguments)
    {
        if (process is { HasExited: false } left)
        {
            left.Kill();
            left.WaitForExit(5000);
        }

        process = Launch(arguments);
    }

    public Process Launch(params string[] arguments)
    {
        var launched = Process.Start(new ProcessStartInfo(Path.Combine(Folder, "CodeCookbook.exe"), arguments)
        {
            // Diretório de trabalho diferente da pasta do aplicativo, como em um atalho do menu Iniciar.
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
        })!;
        started.Add(launched);
        return launched;
    }

    public void CopyPackage(string destination)
    {
        foreach (var file in Directory.EnumerateFiles(Package, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(Package, file);
            if (relative.StartsWith("data" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    public string FolderNamed(string name) => Path.Combine(workspace, name);

    public void MoveTo(string name)
    {
        var next = FolderNamed(name);
        Directory.Move(Folder, next);
        Folder = next;
    }

    public void Use(string folder) => Folder = folder;

    // ---------------------------------------------------------------- janelas

    public Ui Window(string id, int timeout = 5000) =>
        Until.NotNull(() => FindWindow(id), timeout, $"a janela {id} aparecer");

    public Ui? FindWindow(string id)
    {
        // Perguntar às janelas de todos os programas pode demorar mais que os 2 s de um aviso na tela.
        foreach (var window in OwnWindows().Where(IsOnScreen))
        {
            try
            {
                var element = AutomationElement.FromHandle(window);
                if (element.Current.AutomationId == id)
                {
                    return new Ui(element);
                }
            }
            catch (ElementNotAvailableException)
            {
                // A janela fechou durante a procura.
            }
        }

        return null;
    }

    private List<nint> OwnWindows()
    {
        var found = new List<nint>();
        var own = ProcessId;
        Win32.EnumWindows((window, _) =>
        {
            if (own != 0 && Win32.ProcessOf(window) == own)
            {
                found.Add(window);
            }

            return true;
        }, nint.Zero);
        return found;
    }

    public static bool IsOnScreen(nint window) =>
        Win32.IsWindowVisible(window)
        && (Win32.DwmGetWindowAttribute(window, Win32.DwmaCloaked, out var cloaked, sizeof(int)) != 0 || cloaked == 0);

    public bool IsForeground => ProcessId != 0 && Win32.ProcessOf(Win32.GetForegroundWindow()) == ProcessId;

    /// <summary>Entrega ao ícone da bandeja a mesma mensagem que o Explorer enviaria em um clique.</summary>
    public void ClickTray(bool right)
    {
        var targets = OwnWindows().FindAll(window => Win32.ClassOf(window).StartsWith("WindowsForms10", StringComparison.Ordinal));
        if (targets.Count == 0)
        {
            throw new CheckFailedException("a janela do ícone da bandeja não foi encontrada");
        }

        foreach (var target in targets)
        {
            Win32.PostMessage(target, Win32.TrayMouseMessage, nint.Zero, (nint)(right ? Win32.RightButtonUp : Win32.LeftButtonUp));
        }
    }

    public void ChooseInTray(string item)
    {
        ClickTray(right: true);
        var option = Until.NotNull(() => FindMenuItem(item), 3000, $"o menu da bandeja mostrar {item}");
        ((InvokePattern)option.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    private AutomationElement? FindMenuItem(string name)
    {
        foreach (AutomationElement window in AutomationElement.RootElement.FindAll(
            TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, (int)ProcessId)))
        {
            var found = window.FindFirst(TreeScope.Subtree, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
                new PropertyCondition(AutomationElement.NameProperty, name)));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Sai pelo menu da bandeja e espera o processo terminar sozinho.</summary>
    public void Exit()
    {
        if (ProcessId == 0)
        {
            throw new CheckFailedException("o aplicativo já não estava aberto");
        }

        ChooseInTray("Sair");
        if (!Process.WaitForExit(5000))
        {
            throw new CheckFailedException("o processo continuou aberto depois de Sair");
        }
    }

    public void Dispose()
    {
        foreach (var own in started)
        {
            if (!own.HasExited)
            {
                own.Kill();
                own.WaitForExit(5000);
            }

            own.Dispose();
        }

        process = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Directory.Delete(workspace, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }

        Console.WriteLine($"A pasta temporária do teste ficou em {workspace}");
    }
}

/// <summary>Espera curta por uma condição, com verificação frequente.</summary>
internal static class Until
{
    public static void True(Func<bool> condition, int timeout, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.ElapsedMilliseconds > timeout)
            {
                throw new CheckFailedException($"esperei {timeout} ms por {what}");
            }

            Thread.Sleep(5);
        }
    }

    public static T NotNull<T>(Func<T?> find, int timeout, string what)
        where T : class
    {
        T? found = null;
        True(() => (found = find()) is not null, timeout, what);
        return found!;
    }
}

/// <summary>Acesso por identificador de automação, o mesmo caminho usado por leitores de tela.</summary>
internal sealed class Ui(AutomationElement root)
{
    public nint Handle { get; } = root.Current.NativeWindowHandle;

    public bool IsOnScreen => Win32.IsWindow(Handle) && AppUnderTest.IsOnScreen(Handle);

    public AutomationElement? Find(string id) =>
        root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));

    public AutomationElement Get(string id, int timeout = 2000) => Until.NotNull(() => Find(id), timeout, $"{id} aparecer");

    public bool Shows(string id) => Find(id) is { } element && !element.Current.IsOffscreen;

    public bool Focuses(string id) => Find(id) is { } element && element.Current.HasKeyboardFocus;

    public void WaitFocus(string id, int timeout = 2000) => Until.True(() => Focuses(id), timeout, $"{id} receber o foco (está em {FocusedId})");

    public static string FocusedId => Focused.Id;

    /// <summary>Identificador e nome do controle em foco. O nome é o que um leitor de tela fala.</summary>
    public static (string Id, string Name) Focused
    {
        get
        {
            try
            {
                return AutomationElement.FocusedElement?.Current is { } current ? (current.AutomationId, current.Name) : ("", "");
            }
            catch (ElementNotAvailableException)
            {
                return ("", "");
            }
        }
    }

    public string Text(string id) => TextOf(Get(id));

    public static string TextOf(AutomationElement element)
    {
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var value))
        {
            return ((ValuePattern)value).Current.Value;
        }

        return element.TryGetCurrentPattern(TextPattern.Pattern, out var text)
            ? ((TextPattern)text).DocumentRange.GetText(-1)
            : element.Current.Name;
    }

    /// <summary>Código mostrado na prévia, com quebras de linha normalizadas.</summary>
    public string Code(string id) => Lines(Text(id)).TrimEnd('\n');

    public static string Lines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    public void Press(string id) => Press(Get(id));

    public static void Press(AutomationElement element)
    {
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
        {
            ((InvokePattern)invoke).Invoke();
        }
        else if (element.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
        {
            ((TogglePattern)toggle).Toggle();
        }
        else if (element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select))
        {
            ((SelectionItemPattern)select).Select();
        }
        else
        {
            throw new CheckFailedException($"{element.Current.AutomationId} não aceita acionamento por automação");
        }
    }

    public AutomationElement? ByName(string name) =>
        root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));

    public AutomationElement WaitName(string name, int timeout = 2000) => Until.NotNull(() => ByName(name), timeout, $"“{name}” aparecer");

    public IReadOnlyList<string> Results =>
        Find("Resultados") is { } list
            ? [.. list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
                .Cast<AutomationElement>().Select(e => e.Current.Name)]
            : [];

    public void SelectText(string id, string text)
    {
        var element = Get(id);
        var pattern = (TextPattern)element.GetCurrentPattern(TextPattern.Pattern);
        var range = pattern.DocumentRange.FindText(text, backward: false, ignoreCase: false)
            ?? throw new CheckFailedException($"{id} não contém o texto procurado");
        element.SetFocus();
        range.Select();
    }

    /// <summary>Fotografa somente esta janela, mesmo que outra esteja por cima.</summary>
    public void Capture(string path)
    {
        if (!Win32.GetWindowRect(Handle, out var bounds))
        {
            return;
        }

        var (width, height) = (bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        var screen = Win32.GetDC(nint.Zero);
        var memory = Win32.CreateCompatibleDC(screen);
        var bitmap = Win32.CreateCompatibleBitmap(screen, width, height);
        var previous = Win32.SelectObject(memory, bitmap);
        Win32.PrintWindow(Handle, memory, Win32.PrintFullContent);
        Win32.SelectObject(memory, previous);
        UiHost.Invoke(() =>
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, nint.Zero, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(source) } };
            using var file = File.Create(path);
            encoder.Save(file);
        });
        Win32.DeleteObject(bitmap);
        Win32.DeleteDC(memory);
        _ = Win32.ReleaseDC(nint.Zero, screen);
    }
}
