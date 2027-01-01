using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace CodeCookbook.Windows;

/// <summary>Notificação de mudança. O suficiente para este aplicativo, sem biblioteca externa.</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Notify([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Notify(property);
        return true;
    }
}

public sealed class ActionCommand(Action<object?> execute, Func<bool>? canExecute = null) : ICommand
{
    public ActionCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute)
    {
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;

    public void Execute(object? parameter) => execute(parameter);
}
