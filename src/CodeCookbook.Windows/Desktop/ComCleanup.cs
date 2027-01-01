using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace CodeCookbook.Windows.Desktop;

/// <summary>
/// Adia a liberação de objetos COM para quando a interface está ociosa. O serviço de texto do Windows cria
/// vários a cada mudança em uma caixa de texto. Por padrão, o .NET aproveita cada criação para liberar os
/// antigos e cede a vez ao finalizador, o que somava até 120 ms por tecla.
/// </summary>
internal static class ComCleanup
{
    /// <summary>Chame uma vez, na thread da interface.</summary>
    public static void MoveToIdle()
    {
        Thread.CurrentThread.DisableComObjectEagerCleanup();
        ComponentDispatcher.ThreadIdle += (_, _) =>
        {
            if (Marshal.AreComObjectsAvailableForCleanup())
            {
                Marshal.CleanupUnusedObjectsInCurrentContext();
            }
        };
    }
}
