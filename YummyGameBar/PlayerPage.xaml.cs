using System;
using System.Threading.Tasks;
using Microsoft.Gaming.XboxGameBar;
using Microsoft.Web.WebView2.Core;
using Windows.Storage;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace YummyGameBar
{
    public sealed partial class PlayerPage : Page, IDisposable
    {
        private XboxGameBarWidget widget;
        private Task initialization;
        private string focusScript;
        private bool focused;
        private bool busy;
        private bool disposed;
        private bool fullscreen;

        public PlayerPage()
        {
            InitializeComponent();
            InitializeSettings();
            Loaded += Page_Loaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            widget = e.Parameter as XboxGameBarWidget;
            if (widget == null) return;
            widget.GameBarDisplayModeChanged += Widget_Changed;
            widget.ClickThroughEnabledChanged += Widget_Changed;
            widget.RequestedOpacityChanged += Widget_Changed;
            widget.VisibleChanged += Widget_Changed;
            UpdatePresentation();
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= Page_Loaded;
            Address.Text = restoreAddress ? ApplicationData.Current.LocalSettings.Values["LastAddress"] as string ?? "https://yammyanime.club/catalog/item/zvezdnoe-ditja-w2" : "";
            // Do not auto-load an old video or restore time-limited player URLs.
            try { await EnsureBrowserAsync(); }
            catch (Exception ex) { ShowError("Не удалось запустить WebView2", ex); }
        }

        private async Task EnsureBrowserAsync()
        {
            var attempt = initialization ?? (initialization = InitializeBrowserAsync());
            try { await attempt; }
            catch
            {
                if (initialization == attempt) initialization = null;
                throw;
            }
        }

        private async Task InitializeBrowserAsync()
        {
            var file = await StorageFile.GetFileFromApplicationUriAsync(new Uri("ms-appx:///Scripts/focus-player.js"));
            focusScript = await FileIO.ReadTextAsync(file);
            if (disposed) return;
            await Browser.EnsureCoreWebView2Async();
            if (disposed) return;
            var core = Browser.CoreWebView2;
            await SetupBrowserSettingsAsync(core);
            if (disposed) return;
            core.NavigationStarting += NavigationStarting;
            core.NavigationCompleted += NavigationCompleted;
            core.NewWindowRequested += NewWindowRequested;
            core.ContainsFullScreenElementChanged += FullscreenChanged;
            core.PermissionRequested += PermissionRequested;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            UpdatePresentation();
        }

        private async void Go_Click(object sender, RoutedEventArgs e) { await NavigateAsync(); }
        private async void Address_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            await NavigateAsync();
        }

        private async Task NavigateAsync()
        {
            if (busy || disposed) return;
            if (!TryGetWebAddress(Address.Text, out var uri))
            {
                Status.Text = "Введите HTTPS-адрес сайта, например https://домен/страница. Другие схемы не поддерживаются.";
                return;
            }
            busy = true;
            GoButton.IsEnabled = false;
            try
            {
                await EnsureBrowserAsync();
                if (disposed) return;
                if (restoreAddress) ApplicationData.Current.LocalSettings.Values["LastAddress"] = uri.AbsoluteUri;
                Welcome.Visibility = Visibility.Collapsed;
                Browser.CoreWebView2.Navigate(uri.AbsoluteUri);
            }
            catch (Exception ex) { ShowError("Не удалось открыть страницу", ex); }
            finally { busy = false; if (!disposed) GoButton.IsEnabled = true; }
        }

        internal static bool TryGetWebAddress(string input, out Uri uri)
        {
            uri = null;
            var text = (input ?? "").Trim();
            if (text.Length == 0) return false;
            if (!text.Contains("://")) text = "https://" + text;
            return Uri.TryCreate(text, UriKind.Absolute, out uri)
                && uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrWhiteSpace(uri.Host)
                && string.IsNullOrEmpty(uri.UserInfo);
        }

        private void NavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
        {
            // Never hand off external protocols to a desktop app from the overlay.
            if (!TryGetWebAddress(args.Uri, out var uri))
            {
                args.Cancel = true;
                Status.Text = "Переход заблокирован: поддерживаются только HTTPS-страницы.";
                return;
            }
            focused = false;
            activePlayerFrame = "";
            configuredFrames.Clear();
            VoiceSelect.ItemsSource = null; VoiceSelect.Tag = null;
            SeasonSelect.ItemsSource = null; SeasonSelect.Tag = null;
            EpisodeSelect.ItemsSource = null; EpisodeSelect.Tag = null;
            PlayerState.Text = "Ожидание загрузки плеера…";
            fullscreen = false;
            FocusButton.Content = "Только плеер";
            Status.Text = "Загрузка страницы…";
            UpdatePresentation();
        }

        private void NavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            Address.Text = sender.Source;
            if (!args.IsSuccess)
                Status.Text = "Ошибка загрузки: " + args.WebErrorStatus + ". Проверьте адрес и подключение, затем нажмите «Обновить».";
            else
                UpdatePresentation();
            BackButton.IsEnabled = sender.CanGoBack;
        }

        private void NewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
        {
            // Keep popup ads or script-initiated windows from stealing the game's focus.
            // User can copy a required player URL and paste it into the address bar.
            args.Handled = true;
            if (!blockPopups && args.IsUserInitiated && TryGetWebAddress(args.Uri, out var popup))
            {
                sender.Navigate(popup.AbsoluteUri);
                return;
            }
            Status.Text = "Всплывающее окно заблокировано. Если это ссылка плеера, скопируйте её в адресную строку.";
        }

        private void PermissionRequested(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs args)
        {
            // Camera, microphone, location and notifications are unnecessary for playback.
            args.State = CoreWebView2PermissionState.Deny;
        }

        private void FullscreenChanged(CoreWebView2 sender, object args)
        {
            fullscreen = sender.ContainsFullScreenElement;
            // Fullscreen content stays within the widget; do not fullscreen the app window.
            UpdatePresentation();
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (Browser.CoreWebView2?.CanGoBack == true) Browser.CoreWebView2.GoBack();
        }

        private async void Reload_Click(object sender, RoutedEventArgs e)
        {
            if (Browser.CoreWebView2 == null) { await NavigateAsync(); return; }
            Browser.CoreWebView2.Reload();
        }

        private async void Focus_Click(object sender, RoutedEventArgs e)
        {
            if (Browser.CoreWebView2 == null || focusScript == null) return;
            try
            {
                var result = await Browser.CoreWebView2.ExecuteScriptAsync(focusScript);
                focused = result == "\"focused\"";
                FocusButton.Content = focused ? "Вернуть страницу" : "Только плеер";
                if (result == "\"missing\"") Status.Text = "Плеер ещё не найден. Запустите видео на странице и повторите.";
            }
            catch (Exception ex) { ShowError("Не удалось выделить плеер", ex); }
        }

        private void Help_Click(object sender, RoutedEventArgs e)
        {
            Status.Text = "1. Запустите видео. 2. Нажмите булавку в заголовке виджета. " +
                          "3. В Game Bar включите «Пропускать щелчки» (Click-through). " +
                          "4. Win + G — вернуться в игру. Для управления видео снова нажмите Win + G.";
        }

        private async void Widget_Changed(XboxGameBarWidget sender, object args)
        {
            try
            {
                await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    if (!disposed) UpdatePresentation();
                });
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        private void UpdatePresentation()
        {
            if (disposed) return;
            var playing = widget != null && widget.GameBarDisplayMode == XboxGameBarDisplayMode.PinnedOnly;
            var passThrough = playing && widget.Pinned && widget.ClickThroughEnabled;
            Toolbar.Visibility = (playing && hideControls) || fullscreen ? Visibility.Collapsed : Visibility.Visible;
            if (playing) SettingsPanel.Visibility = Visibility.Collapsed;
            // Game Bar performs native input routing. IsHitTestVisible alone cannot do that.
            Browser.IsHitTestVisible = !passThrough;
            Root.Opacity = opacity * (widget == null ? 1 : Math.Max(0, Math.Min(1, widget.RequestedOpacity / 100.0)));
            if (!playing)
                Status.Text = widget?.ClickThroughEnabled == true
                    ? "Пропуск щелчков включён. Закрепите виджет и нажмите Win + G для игры."
                    : "Включите «Пропускать щелчки» в Game Bar, чтобы видео не забирало клики в игре.";
            ReloadButton.IsEnabled = Browser.CoreWebView2 != null;
            FocusButton.IsEnabled = Browser.CoreWebView2 != null && focusScript != null;
        }

        private void ShowError(string message, Exception ex)
        {
            if (disposed) return;
            Status.Text = message + ": " + ex.Message +
                ". Проверьте WebView2 Runtime и обновления Windows. Попробуйте «Открыть» ещё раз.";
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Loaded -= Page_Loaded;
            if (widget != null)
            {
                widget.GameBarDisplayModeChanged -= Widget_Changed;
                widget.ClickThroughEnabledChanged -= Widget_Changed;
                widget.RequestedOpacityChanged -= Widget_Changed;
                widget.VisibleChanged -= Widget_Changed;
                widget = null;
            }
            var core = Browser.CoreWebView2;
            if (core != null)
            {
                core.NavigationStarting -= NavigationStarting;
                core.NavigationCompleted -= NavigationCompleted;
                core.NewWindowRequested -= NewWindowRequested;
                core.ContainsFullScreenElementChanged -= FullscreenChanged;
                core.PermissionRequested -= PermissionRequested;
                core.WebResourceRequested -= WebResourceRequested;
                core.WebMessageReceived -= PlayerMessageReceived;
            }
            Browser.Close();
        }
    }
}
