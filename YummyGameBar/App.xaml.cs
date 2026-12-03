using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace YummyGameBar
{
    sealed partial class App : Application
    {
        // Keep the widget connection alive for the lifetime of its CoreWindow.
        private XboxGameBarWidget widget;

        public App() { InitializeComponent(); }

        protected override void OnActivated(IActivatedEventArgs args)
        {
            if (!(args is XboxGameBarWidgetActivatedEventArgs activation)) return;
            if (!activation.IsLaunchActivation || activation.AppExtensionId != "YummyPlayer") return;

            var window = Window.Current;
            var frame = new Frame();
            window.Content = frame;
            widget = new XboxGameBarWidget(activation, window.CoreWindow, frame);
            frame.Navigate(typeof(PlayerPage), widget);
            window.Closed += (sender, e) =>
            {
                (frame.Content as PlayerPage)?.Dispose();
                widget = null;
            };
            window.Activate();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            if (args.PrelaunchActivated) return;
            // A normal launch only explains how to open the actual Game Bar widget.
            // Do not close this window while a widget is running: UWP shares the process.
            var panel = new StackPanel { Padding = new Thickness(32), Spacing = 16 };
            panel.Children.Add(new TextBlock { Text = "Yummy Game Bar", FontSize = 28 });
            panel.Children.Add(new TextBlock
            {
                Text = "Нажмите Win + G → меню виджетов → Yummy Game Bar.\n\n" +
                       "Откройте страницу с видео, запустите воспроизведение и закрепите виджет. " +
                       "Включите «Пропускать щелчки» в Game Bar и вернитесь в игру через Win + G.\n\n" +
                       "Пока открыт виджет, не закрывайте это окно: Windows может завершить общий процесс приложения.",
                TextWrapping = TextWrapping.Wrap
            });
            Window.Current.Content = new Grid { Background = new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Colors.Black), Children = { panel }, RequestedTheme = ElementTheme.Dark };
            Window.Current.Activate();
        }
    }
}
