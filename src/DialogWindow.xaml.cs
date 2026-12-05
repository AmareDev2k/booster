using System;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Amare
{
    [Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]
    public partial class DialogWindow : Window
    {
        private readonly bool confirmMode;

        private DialogWindow(string title, string message, bool confirmYesNo, bool warningAccent)
        {
            InitializeComponent();
            confirmMode = confirmYesNo;
            Title = title;
            TitleText.Text = title;
            MessageText.Text = message;

            DesktopAppearance.ConfigureWindowFrame(this);

            if (warningAccent)
            {
                AccentDot.Fill = (Brush)FindResource("AttentionBrush");
            }

            if (confirmYesNo)
            {
                PrimaryButton.Content = "Yes";
                PrimaryButton.Style = (Style)FindResource("GlassButtonStyle");
                SecondaryButton.Content = "No";
                SecondaryButton.Style = (Style)FindResource("PrimaryCtaStyle");
                SecondaryButton.Height = 34;
                SecondaryButton.MinWidth = 92;
                SecondaryButton.Padding = new Thickness(18, 0, 18, 0);
                SecondaryButton.FontSize = 12.5;
                SecondaryButton.IsDefault = true;
                SecondaryButton.IsCancel = true;
            }
            else
            {
                SecondaryButton.Visibility = Visibility.Collapsed;
                PrimaryButton.Content = "OK";
                PrimaryButton.IsDefault = true;
                PrimaryButton.IsCancel = true;
            }

            PreviewKeyDown += OnDialogKeyDown;
            Loaded += delegate
            {
                if (confirmMode) SecondaryButton.Focus();
                else PrimaryButton.Focus();
            };
        }

        internal static bool ShowMessage(Window owner, string title, string message, bool confirmYesNo, bool warningAccent)
        {
            var dialog = new DialogWindow(title, message, confirmYesNo, warningAccent);
            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                dialog.ShowInTaskbar = false;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.ShowInTaskbar = true;
            }
            if (owner != null)
            {
                DesktopAppearance.SetMotionEnabled(dialog, DesktopAppearance.GetMotionEnabled(owner));
            }
            else
            {
                DesktopAppearance.SetMotionEnabled(dialog, DesktopAppearance.WindowsAnimationsEnabled());
            }
            bool? result = dialog.ShowDialog();
            return result.HasValue && result.Value;
        }

        private void OnDialogKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                e.Handled = true;
            }
        }

        private void OnAcceptClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
