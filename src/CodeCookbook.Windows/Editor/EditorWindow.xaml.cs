using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CodeCookbook.Core.Recipes;
using RecipeText = CodeCookbook.Core.Recipes.Template;

namespace CodeCookbook.Windows.Editor;

/// <summary>Janela comum, com barra de título e presença na barra de tarefas, porque a edição pode demorar.</summary>
public partial class EditorWindow : Window
{
    private readonly EditorViewModel viewModel;
    private bool mayClose;

    public EditorWindow(EditorViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) => Close();
        viewModel.Saved += (_, _) => ForceClose();
        viewModel.Deleted += (_, _) => ForceClose();
        viewModel.CodeEditsRequested += (_, edits) => ApplyEdits(edits);
        viewModel.FocusRequested += (_, name) => Dispatcher.InvokeAsync(() => FocusOn(name), DispatcherPriority.Loaded);
        viewModel.PropertyChanged += OnViewModelChanged;
        UpdateResultColumn();
        Loaded += (_, _) => FocusOn(viewModel.Title.Length == 0 || viewModel.IsExisting ? nameof(EditorViewModel.Title) : nameof(EditorViewModel.Code));
    }

    /// <summary>Fecha sem perguntar. Usado depois de salvar, excluir ou descartar.</summary>
    public void ForceClose()
    {
        mayClose = true;
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeManager.Attach(this);
        TextOptions.SetTextFormattingMode(this, VisualTreeHelper.GetDpi(this).PixelsPerDip < 1.5 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!mayClose && !viewModel.ConfirmClose(ForceClose))
        {
            e.Cancel = true;
            Activate();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        switch (e.Key, Keyboard.Modifiers)
        {
            case (Key.S, ModifierKeys.Control) when !e.IsRepeat:
                viewModel.Save();
                e.Handled = true;
                break;
            case (Key.P, ModifierKeys.Control) when viewModel.ParametrizeCommand.CanExecute(null):
                viewModel.ParametrizeCommand.Execute(null);
                e.Handled = true;
                break;
            case (Key.Return, ModifierKeys.None) when ReferenceEquals(Keyboard.FocusedElement, ParameterName):
                viewModel.ConfirmParameter.Execute(null);
                e.Handled = true;
                break;
            case (Key.Escape, ModifierKeys.None):
                OnEscape();
                e.Handled = true;
                break;
        }
    }

    private void OnEscape()
    {
        if (Menu.IsOpen)
        {
            Menu.Close();
        }
        else if (viewModel.Question is { } question)
        {
            question.Dismiss.Execute(null);
        }
        else if (viewModel.NewParameter is not null)
        {
            viewModel.CancelParameter.Execute(null);
            CodeBox.Focus();
        }
        else
        {
            Close();
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorViewModel.ShowsPreview))
        {
            UpdateResultColumn();
        }
    }

    private void UpdateResultColumn()
    {
        ResultColumn.Width = viewModel.ShowsPreview ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ResultPane.Visibility = viewModel.ShowsPreview ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCodeSelectionChanged(object sender, RoutedEventArgs e)
    {
        // A caixa usa CRLF só enquanto cola; o modelo trabalha com LF. Converte a posição entre os dois.
        var text = CodeBox.Text;
        var start = RecipeText.NormalizeLineBreaks(text[..CodeBox.SelectionStart]).Length;
        viewModel.SetSelection(start, RecipeText.NormalizeLineBreaks(CodeBox.SelectedText).Length);
    }

    /// <summary>Aplica como uma única edição da caixa, então um Ctrl + Z desfaz tudo de uma vez.</summary>
    private void ApplyEdits(IReadOnlyList<TextEdit> edits)
    {
        if (CodeBox.Text.Contains('\r', StringComparison.Ordinal))
        {
            CodeBox.Text = RecipeText.NormalizeLineBreaks(CodeBox.Text);
        }

        CodeBox.BeginChange();
        for (var i = edits.Count - 1; i >= 0; i--)
        {
            CodeBox.Select(edits[i].Start, edits[i].Length);
            CodeBox.SelectedText = edits[i].Replacement;
        }

        CodeBox.EndChange();
        CodeBox.Select(CodeBox.SelectionStart + CodeBox.SelectionLength, 0);
    }

    private void OnAddLanguage(object sender, RoutedEventArgs e)
    {
        Menu.Groups = viewModel.MissingLanguages();
        Menu.OpenBelow(AddLanguage, "A mesma tarefa em outra linguagem. Os campos são compartilhados.");
    }

    private void OnQuestionChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Dispatcher.InvokeAsync(QuestionConfirm.Focus, DispatcherPriority.Loaded);
        }
    }

    private void FocusOn(string name)
    {
        Menu.Close(restoreFocus: false);
        switch (name)
        {
            case nameof(EditorViewModel.Title):
                TitleBox.Focus();
                TitleBox.SelectAll();
                break;
            case nameof(EditorViewModel.NewParameter):
                ParameterName.Focus();
                ParameterName.SelectAll();
                ParameterPanel.BringIntoView();
                break;
            default:
                CodeBox.Focus();
                break;
        }
    }
}
