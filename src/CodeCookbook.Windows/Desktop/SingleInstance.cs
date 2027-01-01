namespace CodeCookbook.Windows.Desktop;

/// <summary>
/// Uma instância por sessão do usuário. A segunda execução só consegue pedir "abra a paleta": o canal são
/// dois eventos nomeados, que não transportam texto, código nem argumentos.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string DefaultName = "CodeCookbook.v1";
    private const int AnyProcess = -1;

    private readonly EventWaitHandle request;
    private readonly EventWaitHandle acknowledged;
    private RegisteredWaitHandle? registration;
    private bool disposed;

    private SingleInstance(EventWaitHandle request, EventWaitHandle acknowledged, bool isFirst)
    {
        this.request = request;
        this.acknowledged = acknowledged;
        IsFirst = isFirst;
    }

    public bool IsFirst { get; }

    /// <summary>
    /// A criação do evento nomeado é atômica no sistema: entre duas inicializações simultâneas, só uma
    /// recebe <c>createdNew</c>. O prefixo Local restringe o nome à sessão atual.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A outra instância foi aberta como administrador.</exception>
    public static SingleInstance Acquire(string name = DefaultName)
    {
        var prefix = $@"Local\{name}.{Environment.UserName}";
        var request = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + ".open", out var createdNew);
        var acknowledged = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + ".ack");
        return new(request, acknowledged, createdNew);
    }

    /// <summary>
    /// Pede à instância existente que abra a paleta. Falso significa que ninguém respondeu, o que acontece
    /// quando a outra estava encerrando. Nesse caso vale tentar assumir o lugar dela.
    /// </summary>
    public bool RequestOpen(TimeSpan timeout)
    {
        // Quem acabou de ser iniciado pela pessoa tem o direito de ceder o primeiro plano.
        NativeMethods.AllowSetForegroundWindow(AnyProcess);
        request.Set();
        return acknowledged.WaitOne(timeout);
    }

    /// <summary>A ação é chamada em uma thread do pool. Quem recebe decide como voltar à interface.</summary>
    public void Listen(Action onOpenRequested)
    {
        registration = ThreadPool.RegisterWaitForSingleObject(
            request,
            (_, _) =>
            {
                acknowledged.Set();
                onOpenRequested();
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>Chamado no início do encerramento, para que o aplicativo possa ser reaberto em seguida.</summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        registration?.Unregister(null);
        request.Dispose();
        acknowledged.Dispose();
    }
}
