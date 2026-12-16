using JollyBBCEmu.Game;
using JollyBBCEmu.Core;
using JollyBBCEmu.Video;
using JollyBBCEmu.ViewModels;
using JollyBBCEmu.Services;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JollyBBCEmu
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel viewModel = new();
        private readonly byte[] rawPixels = new byte[BbcDisplay.Width * BbcDisplay.Height * 4];
        private readonly WriteableBitmap rawBitmap = new(BbcDisplay.Width, BbcDisplay.Height, 96, 96, PixelFormats.Bgra32, null);
        private readonly Dictionary<Key, BbcKeyStroke> held = new();
        private JollyBBCEmuGame? _game;
        private bool usingRaw;
        private string lastState = "";
        private bool _closing;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
            StateChanged += MainWindow_StateChanged;
            UpdateWindowButtons();
            DataContext = viewModel;
            viewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.LogicalKeyboard))
                {
                    ClearKeys();
                }
            };
            RawImage.Source = rawBitmap;
            // DirectXControl forwards native panel mouse presses separately from WPF.
            GameView.MouseButtonDown += delegate
            {
                Dispatcher.BeginInvoke(new Action(FocusEmulator));
            };
            Deactivated += WindowDeactivated;
            Services.WindowStateService.Attach(this);
            Services.StatusService.Changed += UpdateStatus;
            Closed += (_, _) => Services.StatusService.Changed -= UpdateStatus;
        }

        #region Window Commands

        private void CommandBinding_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = true;
            e.Handled = true;
        }

        private void CommandBinding_Executed_Close(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.CloseWindow(this);
        }

        private void CommandBinding_Executed_Minimize(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.MinimizeWindow(this);
        }

        private void CommandBinding_Executed_Maximize(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.MaximizeWindow(this);
        }

        private void CommandBinding_Executed_Restore(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.RestoreWindow(this);
        }
        #endregion

        #region Window State

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= MainWindow_Loaded;
            CompositionTarget.Rendering += Render;
            viewModel.AutoLoad();
            PreviewInput.Focus();
            try
            {
                await GameView.WaitForReadyAsync();
                if (_closing)
                {
                    return;
                }

                _game = new JollyBBCEmuGame(GameView, viewModel.CopyFrame, () => !viewModel.RawDisplay);
                _game.Start();
                Logger.Info("Jolly2DEngine rendering loop started.");
            }
            catch (Exception ex)
            {
                if (_closing)
                {
                    return;
                }

                Logger.Error("Graphics initialisation failed; using WPF framebuffer.", ex);
                viewModel.Renderer = "DirectX unavailable: " + ex.Message;
                viewModel.RawDisplay = true;
            }
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (!viewModel.ConfirmClose())
            {
                e.Cancel = true;
                return;
            }

            _closing = true;
            CompositionTarget.Rendering -= Render;
            ClearKeys();
            try
            {
                if (_game != null)
                {
                    _game.Stop();
                    if ((object)_game is IDisposable disposable)
                    {
                        disposable.Dispose();
                    }

                    _game = null;
                }
            }
            finally
            {
                viewModel.Dispose();
            }
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            UpdateWindowButtons();
        }

        private void UpdateWindowButtons()
        {
            if (WindowState == WindowState.Maximized)
            {
                MaximizeButton.Visibility = Visibility.Collapsed;
                RestoreButton.Visibility = Visibility.Visible;
            }
            else
            {
                MaximizeButton.Visibility = Visibility.Visible;
                RestoreButton.Visibility = Visibility.Collapsed;
            }
        }
        #endregion

        private void Render(object? sender, EventArgs e)
        {
            if (_closing)
            {
                return;
            }

            viewModel.RefreshStatus();
            if (lastState != viewModel.State)
            {
                lastState = viewModel.State;
                StatusService.SetStatus(lastState);
            }

            if (_game != null)
            {
                viewModel.Renderer = _game.Status;
                if (_game.Status.StartsWith("DirectX initialization failed", StringComparison.Ordinal) || _game.Status.StartsWith("DirectX update failed", StringComparison.Ordinal))
                {
                    if (!viewModel.RawDisplay)
                    {
                        Logger.Warning(_game.Status);
                        viewModel.RawDisplay = true;
                    }
                }
            }

            // Hide the HWND-based DirectX control for the independent WPF fallback.
            if (usingRaw != viewModel.RawDisplay)
            {
                usingRaw = viewModel.RawDisplay;
                RawImage.Visibility = usingRaw ? Visibility.Visible : Visibility.Collapsed;
                GameView.Visibility = usingRaw ? Visibility.Hidden : Visibility.Visible;
                if (!usingRaw)
                {
                    _game?.RequestFrame();
                }
            }

            if (usingRaw && viewModel.CopyFrame(rawPixels))
            {
                rawBitmap.WritePixels(new Int32Rect(0, 0, BbcDisplay.Width, BbcDisplay.Height), rawPixels, BbcDisplay.Width * 4, 0);
            }
        }

        private void FocusEmulator()
        {
            if (!_closing && IsActive)
            {
                PreviewInput.Focus();
                Keyboard.Focus(PreviewInput);
            }
        }

        private void FocusPreview(object sender, MouseButtonEventArgs e)
        {
            FocusEmulator();
        }

        private void RefocusAfterCommand(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(FocusEmulator), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void PreviewKeyDownHandler(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F12 || key == Key.Pause)
            {
                if (!e.IsRepeat)
                {
                    viewModel.Reset(false, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
                }

                e.Handled = true;
                return;
            }

            if (held.ContainsKey(key))
            {
                e.Handled = true;
                return;
            }

            bool shifted = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            BbcKeyStroke stroke = KeyboardMapping.Resolve(key, shifted, viewModel.LogicalKeyboard);
            if (!stroke.IsValid)
            {
                return;
            }

            held.Add(key, stroke);
            viewModel.Key((int)key + 128, stroke, true);
            e.Handled = true;
        }

        private void PreviewKeyUpHandler(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F12 || key == Key.Pause)
            {
                e.Handled = true;
                return;
            }

            if (held.Remove(key, out BbcKeyStroke stroke))
            {
                // Release the exact chord selected on keydown, regardless of
                // whether SHIFT or another modifier has since been released.
                viewModel.Key((int)key + 128, stroke, false);
                e.Handled = true;
            }
        }

        private void ClearKeys()
        {
            held.Clear();
            viewModel.ClearKeys();
        }

        private void PreviewLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            ClearKeys();
        }

        private void WindowDeactivated(object? sender, EventArgs e)
        {
            ClearKeys();
        }

        private void FocusKeyboard(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(FocusEmulator), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        #region Status Bar

        public void SetStatus(string message)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => SetStatus(message));
                return;
            }

            StatusText.Text = message;
        }
        #endregion

        private void ShowLog(object sender, RoutedEventArgs e)
        {
            Services.LogViewer.Show(this);
        }

        private void UpdateStatus(string message, double? progress)
        {
            SetStatus(message);
            StatusProgress.Visibility = progress.HasValue ? Visibility.Visible : Visibility.Collapsed;
            StatusProgress.Value = progress ?? 0;
        }

        private void About(object sender, RoutedEventArgs e)
        {
            var dialog = new AboutWindow
            {
                Owner = this
            };

            dialog.ShowDialog();
        }
    }
}
