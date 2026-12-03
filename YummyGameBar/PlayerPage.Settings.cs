using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Windows.Data.Json;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Microsoft.Web.WebView2.Core;

namespace YummyGameBar
{
    public sealed partial class PlayerPage
    {
        private readonly AdBlocker adBlocker = new AdBlocker();
        private readonly string bridgeToken = Guid.NewGuid().ToString("N");
        private readonly HashSet<string> configuredFrames = new HashSet<string>();
        private string activePlayerFrame = "";
        private bool updatingPlayerControls;
        private bool settingsReady;
        private bool blockPopups = true;
        private bool hideControls = true;
        private bool restoreAddress = true;
        private double pinnedOpacity = 1.0;
        private int blockedRequests;

        private void InitializeSettings()
        {
            var values = ApplicationData.Current.LocalSettings.Values;
            AdBlockToggle.IsOn = !(values["AdBlock"] is bool ad) || ad;
            PopupToggle.IsOn = !(values["BlockPopups"] is bool popups) || popups;
            HideControlsToggle.IsOn = !(values["HideControls"] is bool hide) || hide;
            RestoreAddressToggle.IsOn = !(values["RestoreAddress"] is bool restore) || restore;
            CustomDomains.Text = values["BlockedDomains"] as string ?? "";
            AllowedDomains.Text = values["AllowedDomains"] as string ?? "";
            if (values["Opacity"] is double savedOpacity) OpacitySlider.Value = savedOpacity;
            if (values["Volume"] is double savedVolume) VolumeSlider.Value = savedVolume;
            if (values["SpeedIndex"] is int speed && speed >= 0 && speed < SpeedSelect.Items.Count) SpeedSelect.SelectedIndex = speed;
            ApplySettings();
            settingsReady = true;
        }

        private void ApplySettings()
        {
            adBlocker.Enabled = AdBlockToggle.IsOn;
            adBlocker.Configure(CustomDomains.Text, AllowedDomains.Text);
            blockPopups = PopupToggle.IsOn;
            hideControls = HideControlsToggle.IsOn;
            restoreAddress = RestoreAddressToggle.IsOn;
            pinnedOpacity = OpacitySlider.Value / 100.0;
        }

        private void SaveSettings_Click(object sender, RoutedEventArgs e)
        {
            ApplySettings();
            var values = ApplicationData.Current.LocalSettings.Values;
            values["AdBlock"] = adBlocker.Enabled;
            values["BlockPopups"] = blockPopups;
            values["HideControls"] = hideControls;
            values["RestoreAddress"] = restoreAddress;
            values["BlockedDomains"] = CustomDomains.Text;
            values["AllowedDomains"] = AllowedDomains.Text;
            values["Opacity"] = OpacitySlider.Value;
            values["Volume"] = VolumeSlider.Value;
            values["SpeedIndex"] = SpeedSelect.SelectedIndex;
            if (!restoreAddress) values.Remove("LastAddress");
            UpdatePresentation();
            Status.Text = "Настройки сохранены. Для повторной загрузки заблокированных ресурсов нажмите «Обновить».";
        }

        private async Task SetupBrowserSettingsAsync(CoreWebView2 core)
        {
            var file = await StorageFile.GetFileFromApplicationUriAsync(new Uri("ms-appx:///Scripts/player-bridge.js"));
            var source = await FileIO.ReadTextAsync(file);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(source.Replace("__HOST_TOKEN__", JsonValue.CreateStringValue(bridgeToken).Stringify()));
            if (disposed) return;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += WebResourceRequested;
            core.WebMessageReceived += PlayerMessageReceived;
        }

        private void WebResourceRequested(CoreWebView2 sender, CoreWebView2WebResourceRequestedEventArgs args)
        {
            if (!adBlocker.ShouldBlock(args.Request.Uri, sender.Source)) return;
            args.Response = sender.Environment.CreateWebResourceResponse(null, 403, "Blocked by Yummy AdBlock", "Content-Type: text/plain\r\nCache-Control: no-store");
            blockedRequests++;
            BlockedCount.Text = "Заблокировано: " + blockedRequests;
        }

        private async void PlayerMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (disposed) return;
            try
            {
                // Only accept bounded data from the currently displayed HTTPS document.
                if (!Uri.TryCreate(args.Source, UriKind.Absolute, out var source)
                    || !Uri.TryCreate(sender.Source, UriKind.Absolute, out var current)
                    || source.Scheme != "https" || source.Host != current.Host) return;
                var json = args.WebMessageAsJson;
                if (json.Length > 65536 || !JsonObject.TryParse(json, out var message)) return;
                if (message.GetNamedString("marker", "") != "yummy-overlay-player-v1"
                    || message.GetNamedString("token", "") != bridgeToken) return;
                var state = message.GetNamedObject("state", new JsonObject());
                var frame = state.GetNamedString("id", "");
                if (frame.Length == 0 || frame.Length > 100) return;
                activePlayerFrame = frame;
                updatingPlayerControls = true;
                try
                {
                    SetPlayerOptions(VoiceSelect, state.GetNamedArray("voices", new JsonArray()));
                    SetPlayerOptions(SeasonSelect, state.GetNamedArray("seasons", new JsonArray()));
                    SetPlayerOptions(EpisodeSelect, state.GetNamedArray("episodes", new JsonArray()));
                    PlayerState.Text = state.GetNamedString("player", "Плеер") + ": озвучка и серии доступны ниже. Качество открывается в меню самого плеера.";
                }
                finally { updatingPlayerControls = false; }
                if (configuredFrames.Count < 512 && configuredFrames.Add(frame))
                {
                    await SendPlayerCommandAsync("volume", (VolumeSlider.Value / 100).ToString(CultureInfo.InvariantCulture));
                    await SendPlayerCommandAsync("rate", Convert.ToString((SpeedSelect.SelectedItem as ComboBoxItem)?.Tag, CultureInfo.InvariantCulture));
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        private sealed class PlayerOption
        {
            public string Value { get; set; }
            public string Label { get; set; }
            public override string ToString() { return Label; }
        }

        private static void SetPlayerOptions(ComboBox control, JsonArray entries)
        {
            var signature = entries.Stringify();
            if (Equals(control.Tag, signature)) return;
            control.Tag = signature;
            var items = new List<PlayerOption>();
            var selected = -1;
            foreach (var entry in entries)
            {
                if (items.Count >= 200 || entry.ValueType != JsonValueType.Object) break;
                var option = entry.GetObject();
                var label = option.GetNamedString("label", "");
                var value = option.GetNamedString("value", "");
                if (label.Length > 120 || value.Length > 300) continue;
                if (option.GetNamedBoolean("selected", false)) selected = items.Count;
                items.Add(new PlayerOption { Label = label, Value = value });
            }
            control.ItemsSource = items;
            control.SelectedIndex = selected;
            control.IsEnabled = items.Count > 0;
        }

        private async Task SendPlayerCommandAsync(string action, string value = "")
        {
            if (disposed || Browser.CoreWebView2 == null || activePlayerFrame.Length == 0) return;
            var command = new JsonObject {
                ["token"] = JsonValue.CreateStringValue(bridgeToken),
                ["target"] = JsonValue.CreateStringValue(activePlayerFrame),
                ["action"] = JsonValue.CreateStringValue(action),
                ["value"] = JsonValue.CreateStringValue(value ?? "")
            };
            try
            {
                await Browser.CoreWebView2.ExecuteScriptAsync("window.__yummyPlayerBridge?.command(" + command.Stringify() + ")");
            }
            catch (Exception ex) { if (!disposed) Status.Text = "Плеер обновляется. Повторите действие после загрузки. " + ex.Message; }
        }

        private async void Voice_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!updatingPlayerControls && VoiceSelect.SelectedItem is PlayerOption option) await SendPlayerCommandAsync("voice", option.Value);
        }
        private async void Season_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!updatingPlayerControls && SeasonSelect.SelectedItem is PlayerOption option) await SendPlayerCommandAsync("season", option.Value);
        }
        private async void Episode_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!updatingPlayerControls && EpisodeSelect.SelectedItem is PlayerOption option) await SendPlayerCommandAsync("episode", option.Value);
        }
        private async void Speed_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (settingsReady && SpeedSelect.SelectedItem is ComboBoxItem option) await SendPlayerCommandAsync("rate", option.Tag as string);
        }
        private async void Volume_Changed(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (settingsReady) await SendPlayerCommandAsync("volume", (e.NewValue / 100).ToString(CultureInfo.InvariantCulture));
        }
        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }
        private async void Quality_Click(object sender, RoutedEventArgs e)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            await SendPlayerCommandAsync("quality");
            Status.Text = "Выберите качество в меню плеера. Если меню не появилось, запустите видео и откройте шестерёнку внутри него.";
        }
        private async void PlayerSettings_Click(object sender, RoutedEventArgs e)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            if (focused && Browser.CoreWebView2 != null)
            {
                await Browser.CoreWebView2.ExecuteScriptAsync(focusScript);
                focused = false;
                FocusButton.Content = "Только плеер";
            }
            await SendPlayerCommandAsync("settings");
            Status.Text = "Доступны все штатные настройки сайта и плеера: качество, озвучка, субтитры и серии.";
        }
    }
}
