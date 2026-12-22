using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace TrayChrome
{
    internal sealed class OpacitySliderGesture
    {
        private double? dragStart;
        private Thumb activeThumb;

        internal OpacitySliderGesture(Slider slider)
        {
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, e) =>
            {
                dragStart = slider.Value;
                activeThumb = e.OriginalSource as Thumb;
            }), true);
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
            {
                dragStart = null;
                activeThumb = null;
            }), true);
        }

        internal double EndAtZero(double oldPercent)
        {
            double factor = AppSettings.NormalizeOpacity((dragStart ?? oldPercent) / 100);
            activeThumb?.CancelDrag();
            return factor;
        }
    }

    public partial class MainWindow
    {
        private bool quickOpacityEdited;
        private OpacitySliderGesture quickOpacityGesture;
        internal double WindowOpacity => appSettings.WindowOpacity;
        internal event EventHandler WindowOpacityChanged;

        internal void PreviewWindowOpacity(double value) => HostOpacity = AppSettings.NormalizeOpacity(value);

        internal void ApplySavedWindowOpacity(double value, bool keepPreview = false)
        {
            double previous = WindowOpacity;
            appSettings.WindowOpacity = value;
            if (!keepPreview || HostOpacity == previous)
                PreviewWindowOpacity(WindowOpacity);
            if (WindowOpacity != previous)
                WindowOpacityChanged?.Invoke(this, EventArgs.Empty);
        }

        internal void HideAtWindowOpacity(double restoreFactor)
        {
            PreviewWindowOpacity(restoreFactor);
            if (IsVisible) HideWithAnimation();
        }

        private void SaveWindowOpacity(double value)
        {
            try
            {
                appSettings.SaveToFile(settingsFilePath, value, opacityOnly: true);
                ApplySavedWindowOpacity(value);
            }
            catch (Exception ex)
            {
                PreviewWindowOpacity(WindowOpacity);
                (Application.Current as App)?.WriteDiagnostic("Save window opacity failed", ex);
                MessageBox.Show($"保存窗口透明度失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OpacityButton_Click(object sender, RoutedEventArgs e)
        {
            if (OpacityPopup.IsOpen)
            {
                OpacityPopup.IsOpen = false;
                return;
            }

            MoreContextMenu.IsOpen = false;
            OpacityQuickSlider.Value = Math.Round(HostOpacity * 100);
            quickOpacityEdited = false;
            OpacityPopup.PlacementTarget = OpacityButton.Visibility == Visibility.Visible
                ? OpacityButton : VisibleMoreButton;
            OpacityPopup.Placement = OpacityPopup.PlacementTarget == TopMoreButton
                ? PlacementMode.Bottom : PlacementMode.Top;
            OpacityPopup.IsOpen = true;
            OpacityQuickSlider.Focus();
        }

        private void OpacityQuickSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (OpacityPopup?.IsOpen != true) return;
            if (e.NewValue == 0)
            {
                quickOpacityEdited = false;
                double restoreFactor = quickOpacityGesture.EndAtZero(e.OldValue);
                OpacityPopup.IsOpen = false;
                if (restoreFactor != WindowOpacity) SaveWindowOpacity(restoreFactor);
                HideAtWindowOpacity(restoreFactor);
                return;
            }
            quickOpacityEdited = true;
            PreviewWindowOpacity(e.NewValue / 100);
        }

        private void OpacityQuickSlider_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter && e.Key != Key.Escape) return;
            e.Handled = true;
            OpacityPopup.IsOpen = false;
        }

        private void OpacityPopup_Closed(object sender, EventArgs e)
        {
            if (!quickOpacityEdited) return;
            quickOpacityEdited = false;
            SaveWindowOpacity(OpacityQuickSlider.Value / 100);
        }
    }
}
