using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace TrayChrome
{
    public partial class SettingsWindow : Window
    {
        private AppSettings originalSettings;
        private AppSettings currentSettings;
        private MainWindow? mainWindow;
        private App? app;
        private bool updatingZoomInput;
        private bool opacityPreviewed;
        private bool updatingOpacitySlider;
        private bool applyingSettings;
        private readonly OpacitySliderGesture opacityGesture;

        private void MainWindow_BrowserZoomChanged(object sender, EventArgs e)
        {
            ZoomFactor = mainWindow.BrowserZoomFactor;
            ZoomSlider.Value = ZoomFactor;
            ZoomPercentTextBox.Text = ZoomPercentage.Format(ZoomFactor);
        }

        // 当前版本号
        private const string CurrentVersion = "3.3.1";

        // 标记设置是否已保存（用于非模态窗口）
        public bool SettingsSaved { get; private set; } = false;
        
        // 用于数据绑定的属性
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public bool IsTopMost { get; set; }
        public bool IsSuperMinimalMode { get; set; }
        public bool IsAnimationEnabled { get; set; }
        public bool IsDarkMode { get; set; }
        public double ZoomFactor { get; set; }
        public bool IsMobileUA { get; set; }
        public bool IsAdBlockEnabled { get; set; }
        public string AdBlockRulesText { get; set; } = string.Empty;
        public string AdAllowRulesText { get; set; } = string.Empty;
        public bool EnableGlobalHotKey { get; set; }
        public string Hotkey { get; set; } = string.Empty;
        public string SelectedIconType { get; set; } = "default";
        private string customIconPath = string.Empty;
        public bool IsProxyEnabled { get; set; }
        public string ProxyServer { get; set; } = string.Empty;
        public bool EnableRoundedCorners { get; set; }
        public double CornerRadiusPx { get; set; }

        public SettingsWindow(AppSettings settings, MainWindow? mainWindow = null, App? app = null)
        {
            AppTheme.EnsureInitialized();
            InitializeComponent();
            opacityGesture = new OpacitySliderGesture(OpacitySettingsSlider);

            // 显示当前版本
            VersionText.Text = CurrentVersion;

            this.mainWindow = mainWindow;
            this.app = app;
            this.originalSettings = settings;
            settings.NormalizeWindowSize();
            
            // 设置窗口所有者
            if (mainWindow != null)
            {
                mainWindow.OwnDialog(this);
            }
            
            // 创建当前设置的副本
            currentSettings = new AppSettings
            {
                ZoomFactor = mainWindow?.BrowserZoomFactor ?? settings.ZoomFactor,
                BottomToolbarItems = new List<string>(settings.BottomToolbarItems ?? ToolbarLayout.DefaultItems),
                HomePage = settings.HomePage,
                IsMobileUA = mainWindow?.IsMobileMode ?? settings.IsMobileUA,
                IsTouchModeEnabled = mainWindow?.IsTouchMode ?? settings.IsTouchModeEnabled,
                WindowWidth = settings.WindowWidth,
                WindowHeight = settings.WindowHeight,
                WindowLeft = settings.WindowLeft,
                WindowTop = settings.WindowTop,
                IsDarkMode = settings.IsDarkMode,
                IsTopMost = settings.IsTopMost,
                IsSuperMinimalMode = settings.IsSuperMinimalMode,
                IsAnimationEnabled = settings.IsAnimationEnabled,
                IsAdBlockEnabled = settings.IsAdBlockEnabled,
                AdBlockRules = new List<string>(settings.AdBlockRules ?? new List<string>()),
                AdAllowRules = new List<string>(settings.AdAllowRules ?? new List<string>()),
                Hotkey = settings.Hotkey,
                WindowLockHotkey = settings.WindowLockHotkey,
                EnableGlobalHotKey = settings.EnableGlobalHotKey,
                MuteMediaOnHotkeyHide = settings.MuteMediaOnHotkeyHide,
                PauseMediaOnHotkeyHide = settings.PauseMediaOnHotkeyHide,
                IsProxyEnabled = settings.IsProxyEnabled,
                ProxyServer = settings.ProxyServer,
                EnableRoundedCorners = settings.EnableRoundedCorners,
                CornerRadiusPx = settings.CornerRadiusPx
            };
            if (app?.InstanceHotkey is string instanceHotkey)
            {
                currentSettings.EnableGlobalHotKey = instanceHotkey.Length > 0;
                if (instanceHotkey.Length > 0) currentSettings.Hotkey = instanceHotkey;
            }
            
            // 加载当前设置到UI
            LoadSettingsToUI();
            UpdateOpacitySlider();
            OpacitySettingsSlider.ValueChanged += OpacitySettingsSlider_ValueChanged;
            
            // 设置数据绑定
            SetupDataBinding();
            foreach (var item in ToolbarLayout.Items)
                ToolbarLayoutOptions.Children.Add(new CheckBox
                {
                    Content = item.Label, Tag = item.Id, Width = 170,
                    IsChecked = currentSettings.BottomToolbarItems.Contains(item.Id)
                });
            if (mainWindow != null)
            {
                mainWindow.BrowserZoomChanged += MainWindow_BrowserZoomChanged;
                Closed += (_, _) => mainWindow.BrowserZoomChanged -= MainWindow_BrowserZoomChanged;
                mainWindow.WindowOpacityChanged += MainWindow_WindowOpacityChanged;
                Closed += (_, _) =>
                {
                    mainWindow.WindowOpacityChanged -= MainWindow_WindowOpacityChanged;
                    if (opacityPreviewed && mainWindow.HostOpacity == OpacitySettingsSlider.Value / 100)
                        mainWindow.PreviewWindowOpacity(mainWindow.WindowOpacity);
                };
            }
            
            // 加载当前图标设置
            LoadIconSetting();
        }

        private void ResetToolbarLayout_Click(object sender, RoutedEventArgs e)
        {
            foreach (var option in ToolbarLayoutOptions.Children.OfType<CheckBox>())
                option.IsChecked = ToolbarLayout.DefaultItems.Contains((string)option.Tag);
        }

        private void UpdateOpacitySlider(double? factor = null)
        {
            updatingOpacitySlider = true;
            OpacitySettingsSlider.Value = Math.Round((factor ?? mainWindow?.WindowOpacity ?? originalSettings.WindowOpacity) * 100);
            updatingOpacitySlider = false;
        }

        private void MainWindow_WindowOpacityChanged(object sender, EventArgs e)
        {
            if (!opacityPreviewed) UpdateOpacitySlider();
        }

        private void OpacitySettingsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (updatingOpacitySlider) return;
            if (e.NewValue == 0)
            {
                double restoreFactor = opacityGesture.EndAtZero(e.OldValue);
                UpdateOpacitySlider(restoreFactor);
                opacityPreviewed = restoreFactor != (mainWindow?.WindowOpacity ?? originalSettings.WindowOpacity);
                mainWindow?.HideAtWindowOpacity(restoreFactor);
                return;
            }
            opacityPreviewed = true;
            mainWindow?.PreviewWindowOpacity(e.NewValue / 100);
        }

        private void HideBottomToolbar_Click(object sender, RoutedEventArgs e)
        {
            foreach (var option in ToolbarLayoutOptions.Children.OfType<CheckBox>())
                option.IsChecked = false;
        }

        private void SelectAllToolbar_Click(object sender, RoutedEventArgs e)
        {
            foreach (var option in ToolbarLayoutOptions.Children.OfType<CheckBox>())
                option.IsChecked = true;
        }

        private void LoadSettingsToUI()
        {
            WindowWidth = currentSettings.WindowWidth;
            WindowHeight = currentSettings.WindowHeight;
            IsTopMost = currentSettings.IsTopMost;
            IsSuperMinimalMode = currentSettings.IsSuperMinimalMode;
            IsAnimationEnabled = currentSettings.IsAnimationEnabled;
            IsDarkMode = currentSettings.IsDarkMode;
            ZoomFactor = currentSettings.ZoomFactor;
            HomePageChoice.SelectedIndex = currentSettings.HomePage == StartPage.Url ? 0
                : currentSettings.HomePage == "about:blank" ? 1 : 2;
            HomePageUrl.Text = HomePageChoice.SelectedIndex == 2 ? currentSettings.HomePage : string.Empty;
            HomePageUrl.IsEnabled = HomePageChoice.SelectedIndex == 2;
            HomePageChoice.SelectionChanged += (_, _) => HomePageUrl.IsEnabled = HomePageChoice.SelectedIndex == 2;
            IsMobileUA = currentSettings.IsMobileUA;
            IsAdBlockEnabled = currentSettings.IsAdBlockEnabled;
            AdBlockRulesText = string.Join("\r\n", currentSettings.AdBlockRules ?? new List<string>());
            AdAllowRulesText = string.Join("\r\n", currentSettings.AdAllowRules ?? new List<string>());
            EnableGlobalHotKey = currentSettings.EnableGlobalHotKey;
            MuteMediaOnHotkeyHideCheckBox.IsChecked = currentSettings.MuteMediaOnHotkeyHide;
            PauseMediaOnHotkeyHideCheckBox.IsChecked = currentSettings.PauseMediaOnHotkeyHide;
            Hotkey = currentSettings.Hotkey;
            WindowLockHotkeyTextBox.Text = currentSettings.WindowLockHotkey;
            IsProxyEnabled = currentSettings.IsProxyEnabled;
            ProxyServer = currentSettings.ProxyServer;
            EnableRoundedCorners = currentSettings.EnableRoundedCorners;
            CornerRadiusPx = currentSettings.CornerRadiusPx;
        }

        private void SetupDataBinding()
        {
            // 窗口大小 - 使用事件处理
            WidthTextBox.Text = WindowWidth.ToString();
            HeightTextBox.Text = WindowHeight.ToString();
            WidthTextBox.TextChanged += (s, e) => { if (double.TryParse(WidthTextBox.Text, out double w)) WindowWidth = w; };
            HeightTextBox.TextChanged += (s, e) => { if (double.TryParse(HeightTextBox.Text, out double h)) WindowHeight = h; };
            
            // 窗口行为
            TopMostCheckBox.IsChecked = IsTopMost;
            TopMostCheckBox.Checked += (s, e) => IsTopMost = true;
            TopMostCheckBox.Unchecked += (s, e) => IsTopMost = false;
            
            SuperMinimalModeCheckBox.IsChecked = IsSuperMinimalMode;
            SuperMinimalModeCheckBox.Checked += (s, e) => IsSuperMinimalMode = true;
            SuperMinimalModeCheckBox.Unchecked += (s, e) => IsSuperMinimalMode = false;
            
            AnimationCheckBox.IsChecked = IsAnimationEnabled;
            AnimationCheckBox.Checked += (s, e) => IsAnimationEnabled = true;
            AnimationCheckBox.Unchecked += (s, e) => IsAnimationEnabled = false;
            
            // 外观
            DarkModeCheckBox.IsChecked = IsDarkMode;
            DarkModeCheckBox.Checked += (s, e) => IsDarkMode = true;
            DarkModeCheckBox.Unchecked += (s, e) => IsDarkMode = false;
            
            // 缩放
            ZoomSlider.Value = ZoomFactor;
            ZoomPercentTextBox.Text = ZoomPercentage.Format(ZoomFactor);
            ZoomSlider.ValueChanged += (s, e) => 
            { 
                ZoomFactor = ZoomSlider.Value; 
                if (!updatingZoomInput) ZoomPercentTextBox.Text = ZoomPercentage.Format(ZoomFactor);
            };
            ZoomPercentTextBox.TextChanged += (_, _) =>
            {
                if (ZoomPercentage.TryParse(ZoomPercentTextBox.Text, out double factor))
                {
                    ZoomFactor = factor;
                    updatingZoomInput = true;
                    try { ZoomSlider.Value = factor; }
                    finally { updatingZoomInput = false; }
                }
            };
            
            // UA - 使用事件处理
            if (IsMobileUA)
            {
                MobileUARadio.IsChecked = true;
                DesktopUARadio.IsChecked = false;
            }
            else
            {
                MobileUARadio.IsChecked = false;
                DesktopUARadio.IsChecked = true;
            }
            MobileUARadio.Checked += (s, e) => IsMobileUA = true;
            DesktopUARadio.Checked += (s, e) => IsMobileUA = false;
            
            // 广告拦截
            AdBlockEnabledCheckBox.IsChecked = IsAdBlockEnabled;
            AdBlockEnabledCheckBox.Checked += (s, e) => IsAdBlockEnabled = true;
            AdBlockEnabledCheckBox.Unchecked += (s, e) => IsAdBlockEnabled = false;
            
            AdBlockRulesTextBox.Text = AdBlockRulesText;
            AdBlockRulesTextBox.TextChanged += (s, e) => AdBlockRulesText = AdBlockRulesTextBox.Text;
            
            AdAllowRulesTextBox.Text = AdAllowRulesText;
            AdAllowRulesTextBox.TextChanged += (s, e) => AdAllowRulesText = AdAllowRulesTextBox.Text;
            
            // 快捷键
            EnableHotKeyCheckBox.IsChecked = EnableGlobalHotKey;
            EnableHotKeyCheckBox.Checked += (s, e) => EnableGlobalHotKey = true;
            EnableHotKeyCheckBox.Unchecked += (s, e) => EnableGlobalHotKey = false;
            
            HotKeyTextBox.Text = Hotkey;
            HotKeyTextBox.TextChanged += (s, e) => Hotkey = HotKeyTextBox.Text;

            // 代理
            ProxyEnabledCheckBox.IsChecked = IsProxyEnabled;
            ProxyEnabledCheckBox.Checked += (s, e) => IsProxyEnabled = true;
            ProxyEnabledCheckBox.Unchecked += (s, e) => IsProxyEnabled = false;

            ProxyServerTextBox.Text = ProxyServer;
            ProxyServerTextBox.TextChanged += (s, e) => ProxyServer = ProxyServerTextBox.Text;

            // 圆角设置
            RoundedCornersCheckBox.IsChecked = EnableRoundedCorners;
            RoundedCornersCheckBox.Checked += (s, e) => EnableRoundedCorners = true;
            RoundedCornersCheckBox.Unchecked += (s, e) => EnableRoundedCorners = false;

            CornerRadiusTextBox.Text = CornerRadiusPx.ToString();
            CornerRadiusTextBox.TextChanged += (s, e) => { if (double.TryParse(CornerRadiusTextBox.Text, out double r)) CornerRadiusPx = r; };
        }

        private void LoadIconSetting()
        {
            try
            {
                var settings = IconSettings.Load();
                var activeApp = app ?? Application.Current as App;
                if (activeApp != null && !string.Equals(activeApp.CurrentIconPath, settings.IconPath, StringComparison.OrdinalIgnoreCase))
                {
                    settings.IconType = "custom";
                    settings.IconPath = activeApp.CurrentIconPath;
                }
                SelectedIconType = settings.IconType;
                if (SelectedIconType == "custom") customIconPath = settings.IconPath;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载图标设置失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            
            // 设置单选按钮状态
            switch (SelectedIconType)
            {
                case "default":
                    DefaultIconRadio.IsChecked = true;
                    break;
                case "dingding":
                    DingDingIconRadio.IsChecked = true;
                    break;
                case "feishu":
                    FeishuIconRadio.IsChecked = true;
                    break;
                case "wecom":
                    WecomIconRadio.IsChecked = true;
                    break;
                case "weixin":
                    WeixinIconRadio.IsChecked = true;
                    break;
                case "custom":
                    CustomIconRadio.IsChecked = true;
                    CustomIconButton.ToolTip = customIconPath;
                    break;
                default:
                    DefaultIconRadio.IsChecked = true;
                    break;
            }
        }

        public void ShowIconSection()
        {
            AppearanceTab.IsSelected = true;
            Dispatcher.BeginInvoke(new Action(() => IconSettingsGroup.BringIntoView()),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void CustomIconButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string targetPath = IconSettings.SelectAndImport(this);
                if (targetPath != null)
                {
                    SelectedIconType = "custom";
                    customIconPath = targetPath;
                    CustomIconRadio.IsChecked = true;
                    CustomIconButton.ToolTip = targetPath;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"选择自定义图标失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadDefaultRulesButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var adBlocker = new AdBlocker();
                adBlocker.LoadDefaultRules();
                AdBlockRulesText = string.Join("\r\n", adBlocker.BlockRules);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载默认规则失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void OkButton_Click(object sender, RoutedEventArgs e)
        {
            if (await SaveAndApplyChangesAsync())
            {
                Close();
            }
        }

        private async void ApplyButton_Click(object sender, RoutedEventArgs e)
        {
            await SaveAndApplyChangesAsync();
        }

        private async Task<bool> SaveAndApplyChangesAsync()
        {
            if (applyingSettings) return false;
            applyingSettings = true;
            var application = app ?? Application.Current as App;
            string previousWindowLockHotkey = null;
            string previousInstanceHotkey = null;
            try
            {
                if (!ZoomPercentage.TryParse(ZoomPercentTextBox.Text, out double zoom))
                {
                    MessageBox.Show("缩放请输入 30–300 的百分比，例如 120 表示 120%。", "错误",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    ZoomPercentTextBox.Focus();
                    return false;
                }
                ZoomFactor = zoom;
                if (CustomIconRadio.IsChecked == true) IconSettings.ValidatePath(customIconPath);
                var defaults = new AppSettings();
                if (!double.TryParse(WidthTextBox.Text, out double width)
                    || !double.IsFinite(width) || width < 200 || width > 3840)
                {
                    width = defaults.WindowWidth;
                    (Application.Current as App)?.WriteDiagnostic("Invalid settings width reset to default.");
                }

                if (!double.TryParse(HeightTextBox.Text, out double height)
                    || !double.IsFinite(height) || height < 150 || height > 2160)
                {
                    height = defaults.WindowHeight;
                    (Application.Current as App)?.WriteDiagnostic("Invalid settings height reset to default.");
                }
                WidthTextBox.Text = width.ToString();
                HeightTextBox.Text = height.ToString();

                // 更新设置对象
                currentSettings.WindowWidth = width;
                currentSettings.WindowHeight = height;
                currentSettings.IsTopMost = IsTopMost;
                currentSettings.IsSuperMinimalMode = IsSuperMinimalMode;
                currentSettings.IsAnimationEnabled = IsAnimationEnabled;
                currentSettings.IsDarkMode = IsDarkMode;
                currentSettings.ZoomFactor = ZoomFactor;
                currentSettings.BottomToolbarItems = ToolbarLayoutOptions.Children.OfType<CheckBox>()
                    .Where(option => option.IsChecked == true).Select(option => (string)option.Tag).ToList();
                string homePage = HomePageChoice.SelectedIndex == 0 ? StartPage.Url
                    : HomePageChoice.SelectedIndex == 1 ? "about:blank" : HomePageUrl.Text.Trim();
                if (HomePageChoice.SelectedIndex == 2)
                {
                    if (!homePage.Contains("://")) homePage = "https://" + homePage;
                    if (!Uri.TryCreate(homePage, UriKind.Absolute, out var homeUri)
                        || (homeUri.Scheme != "http" && homeUri.Scheme != "https") || string.IsNullOrEmpty(homeUri.Host))
                    {
                        MessageBox.Show("首页请输入有效的 HTTP / HTTPS 网址。", "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                        HomePageUrl.Focus();
                        return false;
                    }
                }
                currentSettings.HomePage = homePage;
                currentSettings.IsMobileUA = IsMobileUA;
                currentSettings.IsTouchModeEnabled = mainWindow?.IsTouchMode ?? currentSettings.IsTouchModeEnabled;
                currentSettings.IsAdBlockEnabled = IsAdBlockEnabled;
                currentSettings.AdBlockRules = AdBlockRulesText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Trim())
                    .Where(r => !string.IsNullOrEmpty(r))
                    .ToList();
                currentSettings.AdAllowRules = AdAllowRulesText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Trim())
                    .Where(r => !string.IsNullOrEmpty(r))
                    .ToList();
                currentSettings.EnableGlobalHotKey = EnableGlobalHotKey;
                currentSettings.MuteMediaOnHotkeyHide = MuteMediaOnHotkeyHideCheckBox.IsChecked == true;
                currentSettings.PauseMediaOnHotkeyHide = PauseMediaOnHotkeyHideCheckBox.IsChecked == true;
                currentSettings.Hotkey = Hotkey;
                currentSettings.IsProxyEnabled = IsProxyEnabled;
                currentSettings.ProxyServer = ProxyServer;
                currentSettings.EnableRoundedCorners = EnableRoundedCorners;

                // 验证圆角大小
                if (!double.TryParse(CornerRadiusTextBox.Text, out double cornerRadius) || cornerRadius < 0 || cornerRadius > 200)
                {
                    MessageBox.Show("圆角大小必须在 0-200 之间！", "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                    CornerRadiusTextBox.Focus();
                    return false;
                }
                currentSettings.CornerRadiusPx = cornerRadius;

                string lockHotkey = string.Empty;
                if (!string.IsNullOrWhiteSpace(WindowLockHotkeyTextBox.Text))
                {
                    try { lockHotkey = GlobalHotKeyManager.ParseHotkey(WindowLockHotkeyTextBox.Text, out _, out _); }
                    catch (ArgumentException ex)
                    {
                        MessageBox.Show(this, ex.Message, "锁定快捷键无效", MessageBoxButton.OK, MessageBoxImage.Warning);
                        WindowLockHotkeyTextBox.Focus();
                        return false;
                    }
                }
                bool lockHotkeyChanged = lockHotkey != (currentSettings.WindowLockHotkey ?? string.Empty);
                string instanceHotkey = application?.InstanceHotkey;
                bool showHideHotkeyChanged = instanceHotkey != null
                    ? EnableGlobalHotKey != (instanceHotkey.Length > 0) || (EnableGlobalHotKey && Hotkey != instanceHotkey)
                    : EnableGlobalHotKey != originalSettings.EnableGlobalHotKey || Hotkey != originalSettings.Hotkey;
                if ((lockHotkeyChanged || showHideHotkeyChanged) && application?.MatchesShowHideHotkey(currentSettings, lockHotkey) == true)
                {
                    MessageBox.Show(this, "显示 / 隐藏和锁定 / 解锁需要使用不同的快捷键。", "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
                    WindowLockHotkeyTextBox.Focus();
                    return false;
                }
                if (lockHotkeyChanged && application != null)
                {
                    if (!application.TryApplyWindowLockHotkey(lockHotkey))
                    {
                        MessageBox.Show(this, $"快捷键 {lockHotkey} 已被占用，请换一个组合键。", "快捷键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
                        WindowLockHotkeyTextBox.Focus();
                        return false;
                    }
                    previousWindowLockHotkey = currentSettings.WindowLockHotkey ?? string.Empty;
                }
                currentSettings.WindowLockHotkey = lockHotkey;

                if (instanceHotkey != null && showHideHotkeyChanged)
                {
                    application.ApplyInstanceHotkey(EnableGlobalHotKey ? Hotkey : string.Empty);
                    previousInstanceHotkey = instanceHotkey;
                }

                // 应用设置到主窗口
                if (mainWindow != null)
                {
                    await mainWindow.ApplySettingsAsync(currentSettings);
                }

                // 应用图标设置
                string iconType = "default";
                string iconPath = "pack://application:,,,/Resources/Ampeross-Ampola-Chrome.ico";

                if (DingDingIconRadio.IsChecked == true)
                {
                    iconType = "dingding";
                    iconPath = "pack://application:,,,/Resources/alternative-icons/dingding.ico";
                }
                else if (FeishuIconRadio.IsChecked == true)
                {
                    iconType = "feishu";
                    iconPath = "pack://application:,,,/Resources/alternative-icons/feishu.ico";
                }
                else if (WecomIconRadio.IsChecked == true)
                {
                    iconType = "wecom";
                    iconPath = "pack://application:,,,/Resources/alternative-icons/wecom.ico";
                }
                else if (WeixinIconRadio.IsChecked == true)
                {
                    iconType = "weixin";
                    iconPath = "pack://application:,,,/Resources/alternative-icons/weixin.ico";
                }
                else if (CustomIconRadio.IsChecked == true)
                {
                    iconType = "custom";
                    iconPath = customIconPath;
                }

                if (app != null)
                {
                    app.SetApplicationIcon(iconPath);
                    app.SaveIconSetting(iconType, iconPath);
                }
                else
                {
                    ((App)Application.Current).SetApplicationIcon(iconPath);
                    new IconSettings { IconType = iconType, IconPath = iconPath }.Save();
                }

                // 保存设置到文件
                double? opacity = opacityPreviewed ? OpacitySettingsSlider.Value / 100 : null;
                SaveSettingsToFile(opacity);
                previousWindowLockHotkey = null;
                previousInstanceHotkey = null;
                mainWindow?.ApplySavedWindowLockHotkey(lockHotkey);
                WindowLockHotkeyTextBox.Text = lockHotkey;
                if (opacity.HasValue) mainWindow?.ApplySavedWindowOpacity(opacity.Value);
                opacityPreviewed = false;

                // 更新原始设置对象（用于同步）
                CopySettings(originalSettings, currentSettings);

                // 标记设置已保存（非模态窗口不能设置DialogResult）
                SettingsSaved = true;
                return true;
            }
            catch (Exception ex)
            {
                if (previousInstanceHotkey != null)
                {
                    try { application?.ApplyInstanceHotkey(previousInstanceHotkey); }
                    catch (Exception rollbackError) { application?.WriteDiagnostic("Restore instance hotkey failed", rollbackError); }
                }
                if (previousWindowLockHotkey != null)
                {
                    currentSettings.WindowLockHotkey = previousWindowLockHotkey;
                    application?.ReloadWindowLockHotkey(previousWindowLockHotkey);
                }
                MessageBox.Show($"保存设置失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
            finally
            {
                applyingSettings = false;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            // 非模态窗口不需要设置DialogResult
            Close();
        }

        private void SaveSettingsToFile(double? opacity)
        {
            string settingsFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
            currentSettings.WindowOpacity = opacity ?? mainWindow?.WindowOpacity ?? originalSettings.WindowOpacity;
            currentSettings.SaveToFile(settingsFilePath, opacity);
        }

        private void CopySettings(AppSettings target, AppSettings source)
        {
            target.ZoomFactor = source.ZoomFactor;
            target.BottomToolbarItems = new List<string>(source.BottomToolbarItems ?? ToolbarLayout.DefaultItems);
            target.HomePage = source.HomePage;
            target.IsMobileUA = source.IsMobileUA;
            target.IsTouchModeEnabled = source.IsTouchModeEnabled;
            target.WindowWidth = source.WindowWidth;
            target.WindowHeight = source.WindowHeight;
            target.WindowLeft = source.WindowLeft;
            target.WindowTop = source.WindowTop;
            target.IsDarkMode = source.IsDarkMode;
            target.IsTopMost = source.IsTopMost;
            target.IsSuperMinimalMode = source.IsSuperMinimalMode;
            target.IsAnimationEnabled = source.IsAnimationEnabled;
            target.IsAdBlockEnabled = source.IsAdBlockEnabled;
            target.AdBlockRules = new List<string>(source.AdBlockRules ?? new List<string>());
            target.AdAllowRules = new List<string>(source.AdAllowRules ?? new List<string>());
            target.Hotkey = source.Hotkey;
            target.WindowLockHotkey = source.WindowLockHotkey;
            target.EnableGlobalHotKey = source.EnableGlobalHotKey;
            target.MuteMediaOnHotkeyHide = source.MuteMediaOnHotkeyHide;
            target.PauseMediaOnHotkeyHide = source.PauseMediaOnHotkeyHide;
            target.IsProxyEnabled = source.IsProxyEnabled;
            target.ProxyServer = source.ProxyServer;
            target.EnableRoundedCorners = source.EnableRoundedCorners;
            target.CornerRadiusPx = source.CornerRadiusPx;
            target.WindowOpacity = source.WindowOpacity;
        }

        private void OpenBookmarkManager_Click(object sender, RoutedEventArgs e)
        {
            (app ?? Application.Current as App)?.OpenBookmarkManager();
        }

        private void OpenAppGroupManager_Click(object sender, RoutedEventArgs e)
        {
            try { (app ?? Application.Current as App)?.OpenAppGroupManager(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"打开 App 组管理失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void GitHubButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://github.com/cornradio/tray-chrome",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开 GitHub 链接失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void EmailButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "mailto:kasusaland@gmail.com",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开邮件客户端失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AltSnapButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://github.com/RamonUnch/AltSnap",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开 AltSnap 链接失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            CheckUpdateButton.IsEnabled = false;
            UpdateStatusText.Text = "正在检查更新...";

            try
            {
                using var client = new HttpClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd("TrayChrome");
                client.Timeout = TimeSpan.FromSeconds(15);

                string json = await client.GetStringAsync("https://api.github.com/repos/cornradio/tray-chrome/releases/latest");
                using var doc = JsonDocument.Parse(json);

                string tagName = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
                string latestVersion = tagName.TrimStart('v', 'V');

                if (IsNewerVersion(latestVersion, CurrentVersion))
                {
                    UpdateStatusText.Text = $"发现新版本 {latestVersion}（当前 {CurrentVersion}）";
                    var result = MessageBox.Show(
                        $"发现新版本 {latestVersion}\n当前版本：{CurrentVersion}\n\n是否前往下载页面？",
                        "检查更新", MessageBoxButton.YesNo, MessageBoxImage.Information);

                    if (result == MessageBoxResult.Yes)
                    {
                        OpenUrl("https://github.com/cornradio/tray-chrome/releases/latest");
                    }
                }
                else
                {
                    UpdateStatusText.Text = $"当前已是最新版本（{CurrentVersion}）";
                }
            }
            catch (Exception)
            {
                UpdateStatusText.Text = "检查更新失败，请稍后重试。";
            }
            finally
            {
                CheckUpdateButton.IsEnabled = true;
            }
        }

        private static bool IsNewerVersion(string latest, string current)
        {
            if (System.Version.TryParse(latest, out var l) && System.Version.TryParse(current, out var c))
            {
                return l > c;
            }
            return false;
        }

        private void OpenUrl(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开链接失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
