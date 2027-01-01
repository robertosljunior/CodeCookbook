using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using CodeCookbook.Core.Search;
using CodeCookbook.Windows.Controls;
using CodeCookbook.Windows.Desktop;

namespace CodeCookbook.Windows.Palette;

/// <summary>
/// Janela da paleta. Cuida de foco, teclado, posição e tamanho; as decisões ficam em
/// <see cref="PaletteViewModel"/>. Ocultar não encerra o aplicativo.
/// </summary>
public partial class PaletteWindow : Window
{
    /// <summary>Abaixo desta largura, lista e detalhe se alternam. O botão de copiar fica sempre no rodapé.</summary>
    private const double CompactWidth = 760;

    /// <summary>Altura para mostrar tudo com quatro linhas de código, sem contar os campos.</summary>
    private const double HeightWithoutFields = 440;
    private const double FieldRowHeight = 85;

    /// <summary>O resumo e a linha de filtros, que saem de cena durante o preenchimento quando falta espaço.</summary>
    private const double HeightFreedByFocus = 70;
    private const double SideBySideWidth = 640;
    private const double TinyHeight = 400;

    private readonly PaletteViewModel viewModel;
    private readonly ForegroundReturn foreground = new();
    private nint handle;
    private bool isCompact;
    private bool isPlacing;
    private bool isDetailPending;
    private Size sizeBeforeMove;

    public PaletteWindow(PaletteViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        viewModel.SearchFocusRequested += (_, _) => FocusSearch(selectAll: true);
        viewModel.FieldFocusRequested += (_, field) => FocusField(field);
        viewModel.PropertyChanged += OnViewModelChanged;
        Menu.Closed += (_, _) => viewModel.CloseMenus();
        SizeChanged += (_, _) => UpdateLayoutMode();
        AddHandler(CodeView.CopyFailedEvent, new RoutedEventHandler((_, _) => viewModel.Show(new(CodeView.CopyFailedMessage, StatusKind.Problem))));
    }

    /// <summary>A pessoa redimensionou a janela. Não é disparado pelo ajuste automático ao monitor.</summary>
    public event EventHandler<Size>? Resized;

    public Size PreferredSize { get; set; } = new(980, 620);

    public bool HideWhenInactive { get; set; } = true;

    public nint Handle => handle;

    /// <summary>
    /// Prepara a janela antes do primeiro uso: cria o identificador, mede, desenha e compila o que for
    /// necessário, sem aparecer na tela. O atalho então só precisa mostrar o que já está pronto.
    /// </summary>
    public void Warm()
    {
        handle = new WindowInteropHelper(this).EnsureHandle();
        WindowPlacement.Cloak(handle, true);
        ShowActivated = false;
        Opacity = 0;
        viewModel.ShowDetail();
        Show();
        UpdateLayout();
        Hide();
        Opacity = 1;
        ShowActivated = true;
        WindowPlacement.Cloak(handle, false);
    }

    /// <summary>Mostra no monitor ativo com a busca em foco. Com a janela já aberta, só traz para a frente.</summary>
    public void Open(OpenSource source)
    {
        foreground.Remember();
        if (!IsVisible)
        {
            Place(source);
            Show();
        }

        Activate();
        NativeMethods.SetForegroundWindow(handle);
        if (!viewModel.IsAdjusting)
        {
            FocusSearch(selectAll: true);
        }
    }

    /// <summary>
    /// Sai de cena enquanto o editor ou as preferências estão abertos. Consulta, filtros e campos
    /// preenchidos continuam, pois a pessoa volta ao mesmo ponto em seguida.
    /// </summary>
    public void Suspend()
    {
        if (IsVisible)
        {
            Menu.Close(restoreFocus: false);
            Hide();
        }
    }

    public void HideAndReturnFocus()
    {
        if (!IsVisible)
        {
            return;
        }

        Menu.Close(restoreFocus: false);
        if (IsActive)
        {
            // Antes de ocultar, este ainda é o processo em primeiro plano, e o Windows aceita a troca.
            foreground.Restore();
        }

        Hide();

        viewModel.Reset();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(OnWindowMessage);
        ThemeManager.Attach(this);
        UpdateTextRendering(VisualTreeHelper.GetDpi(this));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UpdateTextRendering(newDpi);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!HideWhenInactive || !IsVisible || viewModel.HasWorkInProgress)
        {
            return;
        }

        // Espera a outra janela assumir o foco, para não o devolver a quem a pessoa acabou de deixar.
        Dispatcher.InvokeAsync(
            () =>
            {
                if (IsVisible && !IsActive)
                {
                    HideAndReturnFocus();
                }
            },
            DispatcherPriority.Background);
    }

    /// <summary>Fechar pela barra de tarefas ou por Alt + F4 também só oculta.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.IsExiting)
        {
            e.Cancel = true;
            HideAndReturnFocus();
        }

        base.OnClosing(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.Tab)
        {
            // O próximo controle pode estar no detalhe que ainda vai ser desenhado.
            viewModel.ShowDetail();
        }

        e.Handled = (e.Key, Keyboard.Modifiers) switch
        {
            (Key.Escape, ModifierKeys.None) => OnEscape(),

            // Ignora a repetição: segurar as teclas não pode atravessar a revisão de uma escrita.
            (Key.Return, ModifierKeys.None) when e.IsRepeat => true,
            (Key.Return, ModifierKeys.Control) => e.IsRepeat || Run(() => _ = viewModel.RunPrimaryAsync()),
            (Key.K, ModifierKeys.Control) => Run(viewModel.FocusSearch),
            (Key.D, ModifierKeys.Control) => e.IsRepeat || Run(viewModel.ToggleFavorite),
            (Key.N, ModifierKeys.Control) => Run(() => viewModel.NewRecipe.Execute(null)),
            (Key.E, ModifierKeys.Control) when viewModel.Detail is not null => Run(() => viewModel.EditRecipe.Execute(null)),
            (Key.Tab, ModifierKeys.Control) => Run(() => viewModel.CycleVariant(1)),
            (Key.Tab, ModifierKeys.Control | ModifierKeys.Shift) => Run(() => viewModel.CycleVariant(-1)),
            (Key.PageDown, ModifierKeys.None) when viewModel.IsReviewing => Run(ReviewScroller.PageDown),
            (Key.PageUp, ModifierKeys.None) when viewModel.IsReviewing => Run(ReviewScroller.PageUp),
            (Key.PageDown, _) when ScrollsPreview => Run(Preview.PageDown),
            (Key.PageUp, _) when ScrollsPreview => Run(Preview.PageUp),
            (Key.Down, ModifierKeys.None) when viewModel.IsReviewing && PrimaryAction.IsKeyboardFocused => Run(() => ScrollReview(60)),
            (Key.Up, ModifierKeys.None) when viewModel.IsReviewing && PrimaryAction.IsKeyboardFocused => Run(() => ScrollReview(-60)),
            (Key.Return, ModifierKeys.None) when !Menu.IsOpen && e.OriginalSource is TextBox { DataContext: FieldViewModel field } => OnFieldEnter(field),
            _ => false,
        };
    }

    /// <summary>Na busca, Page Down sozinho percorre a lista. Com Ctrl, ou a partir dos campos, rola o código.</summary>
    private bool ScrollsPreview =>
        !viewModel.IsReviewing && !Menu.IsOpen
        && (Keyboard.Modifiers == ModifierKeys.Control || (Keyboard.Modifiers == ModifierKeys.None && !SearchBox.IsKeyboardFocused));

    private static bool Run(Action action)
    {
        action();
        return true;
    }

    private void ScrollReview(double delta) => ReviewScroller.ScrollToVerticalOffset(ReviewScroller.VerticalOffset + delta);

    private bool OnEscape()
    {
        if (Menu.IsOpen)
        {
            Menu.Close();
        }
        else if (!viewModel.Back())
        {
            HideAndReturnFocus();
        }

        return true;
    }

    /// <summary>Enter em um campo avança para o próximo. No último, leva ao botão principal.</summary>
    private bool OnFieldEnter(FieldViewModel field)
    {
        var fields = VisibleFields().ToList();
        var next = fields.FindIndex(f => ReferenceEquals(f, field)) + 1;
        FocusField(next < fields.Count ? fields[next] : null);
        return true;
    }

    private IEnumerable<FieldViewModel> VisibleFields() =>
        viewModel.Detail is { } detail
            ? detail.ShowOptional ? detail.Fields : detail.RequiredFields
            : [];

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when Keyboard.Modifiers == ModifierKeys.None:
                viewModel.MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Up when Keyboard.Modifiers == ModifierKeys.None:
                viewModel.MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.PageDown when Keyboard.Modifiers == ModifierKeys.None:
                viewModel.MoveSelection(6);
                e.Handled = true;
                break;
            case Key.PageUp when Keyboard.Modifiers == ModifierKeys.None:
                viewModel.MoveSelection(-6);
                e.Handled = true;
                break;
            case Key.Return when Keyboard.Modifiers == ModifierKeys.None:
                if (!e.IsRepeat)
                {
                    _ = viewModel.UseSelectionAsync();
                }

                e.Handled = true;
                break;
            case Key.Back when Keyboard.Modifiers == ModifierKeys.None && SearchBox.SelectionLength == 0:
                if (viewModel.RemoveFilterBefore(SearchBox.CaretIndex) is { } caret)
                {
                    SearchBox.CaretIndex = caret;
                    e.Handled = true;
                }

                break;
            case Key.Tab when Keyboard.Modifiers == ModifierKeys.None && viewModel.Detail is { HasFields: true } detail && (!isCompact || viewModel.IsAdjusting):
                FocusField(detail.Fields.First());
                e.Handled = true;
                break;
        }
    }

    // ---------------------------------------------------------------- foco

    private void FocusSearch(bool selectAll)
    {
        Menu.Close(restoreFocus: false);
        UpdateLayoutMode();
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        if (selectAll)
        {
            SearchBox.SelectAll();
        }
    }

    /// <summary>Nulo leva ao botão principal.</summary>
    private void FocusField(FieldViewModel? field)
    {
        viewModel.ShowDetail();
        UpdateLayoutMode();
        UpdateLayout();
        if (field is null)
        {
            PrimaryAction.Focus();
            return;
        }

        var box = Descendants<TextBox>(FieldScroller).FirstOrDefault(b => ReferenceEquals(b.DataContext, field));
        if (box is null)
        {
            PrimaryAction.Focus();
            return;
        }

        box.Focus();
        box.SelectAll();
        box.BringIntoView();
    }

    private void OnSearchFocused(object sender, KeyboardFocusChangedEventArgs e) => viewModel.LeaveDetail();

    private void OnBackClick(object sender, RoutedEventArgs e) => viewModel.FocusSearch();

    private void OnFieldEntered(object sender, KeyboardFocusChangedEventArgs e)
    {
        viewModel.IsAdjusting = true;
        viewModel.ActiveField = (sender as FrameworkElement)?.DataContext as FieldViewModel;
    }

    private void OnFieldLeft(object sender, KeyboardFocusChangedEventArgs e) =>
        ((sender as FrameworkElement)?.DataContext as FieldViewModel)?.Leave();

    // ---------------------------------------------------------------- lista

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (viewModel.Selected is not { } item)
        {
            return;
        }

        // Cada busca troca a lista e escolhe a primeira linha. ScrollIntoView criaria as linhas ali mesmo,
        // refazendo o layout inteiro a cada letra digitada.
        if (ReferenceEquals(item, viewModel.Results[0]))
        {
            (ResultList.Template.FindName("Scroller", ResultList) as ScrollViewer)?.ScrollToTop();
        }
        else
        {
            ResultList.ScrollIntoView(item);
        }

        if (SearchBox.IsKeyboardFocused)
        {
            Announce(item.AccessibleName);
        }
    }

    /// <summary>
    /// As linhas não recebem foco, então o WPF não as seleciona com o clique. O foco volta para a busca, e Enter
    /// passa a usar a linha escolhida.
    /// </summary>
    private void OnResultPressed(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: ResultItem item })
        {
            viewModel.Selected = item;
            SearchBox.Focus();
        }
    }

    private void OnResultDoubleClick(object sender, MouseButtonEventArgs e) => _ = viewModel.UseSelectionAsync();

    private void OnPreviewScrolled(object sender, ScrollChangedEventArgs e) => viewModel.IsCodeCut = e.ExtentHeight > e.ViewportHeight + 1;

    /// <summary>O foco fica na busca, então a mudança de seleção precisa ser anunciada ao leitor de tela.</summary>
    private void Announce(string text)
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.Notification))
        {
            UIElementAutomationPeer.CreatePeerForElement(SearchBox)?.RaiseNotificationEvent(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, text, "CodeCookbook.Selecao");
        }
    }

    // ---------------------------------------------------------------- filtros no texto

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) =>
        Dispatcher.InvokeAsync(DrawFilterMarks, DispatcherPriority.Loaded);

    /// <summary>Marca, sob o próprio texto, as palavras que estão valendo como filtro.</summary>
    private void DrawFilterMarks()
    {
        FilterMarks.Children.Clear();
        foreach (var filter in viewModel.DetectedFilters)
        {
            if (filter.Start + filter.Length > SearchBox.Text.Length)
            {
                continue;
            }

            var start = SearchBox.GetRectFromCharacterIndex(filter.Start);
            var end = SearchBox.GetRectFromCharacterIndex(filter.Start + filter.Length - 1, trailingEdge: true);
            if (start.IsEmpty || end.IsEmpty || end.Right <= start.Left)
            {
                continue;
            }

            var mark = new Rectangle { Width = end.Right - start.Left + 8, Height = start.Height + 2, RadiusX = 6, RadiusY = 6 };
            mark.SetResourceReference(Shape.FillProperty, "AccentSoftBrush");
            Canvas.SetLeft(mark, start.Left - 4);
            Canvas.SetTop(mark, start.Top - 1);
            FilterMarks.Children.Add(mark);
        }
    }

    private void OnPreferenceMenu(object sender, RoutedEventArgs e)
    {
        viewModel.OpenPreferenceMenu();
        OpenMenu(PreferencePill, nameof(PaletteViewModel.PreferenceGroups), "Muda a ordem e a linguagem sugerida. Não esconde receitas.");
    }

    private void OnTargetMenu(object sender, RoutedEventArgs e)
    {
        viewModel.OpenTargetMenu();
        OpenMenu(TargetPill, nameof(PaletteViewModel.TargetGroups), "Mostra somente o que roda no destino escolhido.");
    }

    private void OnOutputMenu(object sender, RoutedEventArgs e)
    {
        viewModel.OpenOutputMenu();
        OpenMenu(OutputPill, nameof(PaletteViewModel.OutputGroups), "Mostra somente receitas com esta saída.");
    }

    private void OnMoreMenu(object sender, RoutedEventArgs e)
    {
        viewModel.OpenMoreMenu();
        OpenMenu(MorePill, nameof(PaletteViewModel.MoreGroups), "Combine quantos quiser.");
    }

    private void OpenMenu(FrameworkElement owner, string groups, string explanation)
    {
        Menu.SetBinding(MenuLayer.GroupsProperty, groups);
        Menu.OpenBelow(owner, explanation);
    }

    // ---------------------------------------------------------------- janela

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PaletteViewModel.IsAdjusting) or nameof(PaletteViewModel.ShownDetail):
                UpdateLayoutMode();
                break;
            case nameof(PaletteViewModel.Detail):
                UpdateLayoutMode();
                ShowDetailAfterList();
                break;
            case nameof(PaletteViewModel.IsReviewing):
                // Durante a revisão, Tab circula entre as ações dela e não cai na busca, que a encerraria.
                SearchBox.IsTabStop = !viewModel.IsReviewing;
                if (!viewModel.IsReviewing)
                {
                    ReviewScroller.ScrollToTop();
                }

                break;
            case nameof(PaletteViewModel.HotkeyLabel):
                WelcomeKeys.ItemsSource = viewModel.HotkeyLabel.Split(" + ");
                break;
            case nameof(PaletteViewModel.Status) when viewModel.Status is { } status:
                StatusText.SetResourceReference(TextBlock.ForegroundProperty, status.Kind == StatusKind.Problem ? "DangerBrush" : "MutedBrush");
                break;
        }
    }

    /// <summary>
    /// Nesta prioridade o WPF primeiro desenha a lista e atende as teclas à espera. Ao digitar depressa, só o
    /// último detalhe chega a ser montado.
    /// </summary>
    private void ShowDetailAfterList()
    {
        if (viewModel.Detail is null)
        {
            viewModel.ShowDetail();
        }
        else if (!isDetailPending)
        {
            isDetailPending = true;
            Dispatcher.InvokeAsync(
                () =>
                {
                    isDetailPending = false;
                    viewModel.ShowDetail();
                },
                DispatcherPriority.Background);
        }
    }

    /// <summary>
    /// Sem espaço para tudo, a janela mostra uma etapa por vez: escolher a receita ou preencher os campos. O
    /// código continua visível enquanto a pessoa digita, mesmo em um notebook com a escala em 150% ou 200%.
    /// </summary>
    private void UpdateLayoutMode()
    {
        // Uma faixa de aviso ocupa o mesmo espaço que faltaria em uma janela mais baixa.
        var height = ActualHeight - NoticeArea.ActualHeight;
        var fieldRows = ((viewModel.ShownDetail?.RequiredFields.Count ?? 0) + 1) / 2;
        var stackedHeight = HeightWithoutFields + (fieldRows * FieldRowHeight);
        var isShort = height > 0 && height < stackedHeight;
        isCompact = ActualWidth > 0 && ActualWidth < CompactWidth;

        // Esc volta para a busca e traz a lista e os filtros de volta.
        var isFilling = viewModel.Detail is not null && viewModel.IsAdjusting && (isCompact || isShort);
        ListPane.Visibility = isFilling ? Visibility.Collapsed : Visibility.Visible;
        BackButton.Visibility = isFilling ? Visibility.Visible : Visibility.Collapsed;
        SearchIcon.Visibility = isFilling ? Visibility.Collapsed : Visibility.Visible;
        ListColumn.Width = isFilling ? new GridLength(0)
            : isCompact ? new GridLength(1, GridUnitType.Star)
            : new GridLength(Math.Clamp(ActualWidth * 0.36, 290, 420));
        DetailColumn.Width = isFilling || !isCompact ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        FilterRow.Visibility = isFilling ? Visibility.Collapsed : Visibility.Visible;
        SummaryText.MaxHeight = isFilling ? 0 : 58;

        // O selo de uma escrita fica sempre à vista. Os demais cedem a linha ao código.
        BadgeRow.Visibility = isFilling && height < TinyHeight && viewModel.ShownDetail is not { IsWrite: true } ? Visibility.Collapsed : Visibility.Visible;

        var isSideBySide = isFilling && isShort && viewModel.ShownDetail is { HasFields: true }
            && (ActualWidth >= SideBySideWidth || height < stackedHeight - HeightFreedByFocus);
        Grid.SetRow(FieldScroller, isSideBySide ? 3 : 2);
        Grid.SetColumnSpan(FieldScroller, isSideBySide ? 1 : 2);
        Grid.SetColumn(PreviewPane, isSideBySide ? 1 : 0);
        Grid.SetColumnSpan(PreviewPane, isSideBySide ? 1 : 2);

        // Na lista de uma janela baixa, o código ocupa o lugar dos campos até a pessoa começar a preencher.
        FieldScroller.MaxHeight = isSideBySide ? double.PositiveInfinity
            : isShort && !isFilling ? 0
            : Math.Max(110, MainArea.ActualHeight * 0.48);
    }

    private void OnNoticeSizeChanged(object sender, SizeChangedEventArgs e) => UpdateLayoutMode();

    private void Place(OpenSource source)
    {
        isPlacing = true;
        WindowPlacement.Place(this, WindowPlacement.ActiveMonitor(source), PreferredSize);
        isPlacing = false;
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => HideAndReturnFocus();

    /// <summary>Texto nítido em telas comuns e proporcional nas de alta densidade.</summary>
    private void UpdateTextRendering(DpiScale dpi) =>
        TextOptions.SetTextFormattingMode(this, dpi.PixelsPerDip < 1.5 ? TextFormattingMode.Display : TextFormattingMode.Ideal);

    private nint OnWindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int WmEnterSizeMove = 0x0231;
        const int WmExitSizeMove = 0x0232;
        const int WmDisplayChange = 0x007E;
        switch (message)
        {
            case WmEnterSizeMove:
                sizeBeforeMove = new(ActualWidth, ActualHeight);
                break;

            // Arrastar a janela também termina aqui. Em um monitor pequeno, onde ela foi reduzida para caber,
            // só mover não pode virar o tamanho preferido.
            case WmExitSizeMove when !isPlacing && IsVisible:
                var size = new Size(ActualWidth, ActualHeight);
                if (Math.Abs(size.Width - sizeBeforeMove.Width) > 1 || Math.Abs(size.Height - sizeBeforeMove.Height) > 1)
                {
                    PreferredSize = size;
                    Resized?.Invoke(this, size);
                }

                break;

            // Um monitor foi removido ou mudou de resolução com a paleta aberta.
            case WmDisplayChange when IsVisible:
                Dispatcher.InvokeAsync(() => Place(OpenSource.Pointer), DispatcherPriority.Background);
                break;
        }

        return nint.Zero;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}
