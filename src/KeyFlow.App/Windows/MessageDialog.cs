using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace KeyFlow.App.Windows;

/// <summary>A compact dark-themed replacement for the stock MessageBox.</summary>
public sealed class MessageDialog : Window
{
    private bool _primaryClicked;

    private MessageDialog(Window? owner, string title, string message, string primaryText, string? secondaryText, bool danger)
    {
        Owner = owner;
        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;
        Width = 500;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var panel = new Border
        {
            Margin = new Thickness(20),
            Padding = new Thickness(26, 23, 26, 22),
            CornerRadius = new CornerRadius(16),
            Background = (Brush)Application.Current.FindResource("PanelBg"),
            BorderBrush = (Brush)Application.Current.FindResource("BorderDark"),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Opacity = 0.48, Color = Colors.Black }
        };
        panel.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed && e.ClickCount == 1)
            {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.FindResource("TextPrimary")
        });
        stack.Children.Add(new TextBlock
        {
            Text = message,
            FontSize = 13,
            Foreground = (Brush)Application.Current.FindResource("TextSecondary"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 23,
            Margin = new Thickness(0, 13, 0, 0)
        });

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 23, 0, 0)
        };
        if (secondaryText is not null)
        {
            var secondary = new Button
            {
                Content = secondaryText,
                Style = (Style)Application.Current.FindResource("SecondaryButton"),
                MinWidth = 86,
                Margin = new Thickness(0, 0, 10, 0),
                IsCancel = true
            };
            secondary.Click += (_, _) => { DialogResult = false; Close(); };
            buttons.Children.Add(secondary);
        }

        var primary = new Button
        {
            Content = primaryText,
            Style = (Style)Application.Current.FindResource(danger ? "DangerSolidButton" : "PrimaryButton"),
            MinWidth = 92,
            IsDefault = true
        };
        primary.Click += (_, _) => { _primaryClicked = true; DialogResult = true; Close(); };
        buttons.Children.Add(primary);
        stack.Children.Add(buttons);
        panel.Child = stack;
        Content = panel;
        Loaded += (_, _) => primary.Focus();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
    }

    public static bool Show(Window? owner, string title, string message, string primaryText = "知道了",
        string? secondaryText = null, bool danger = false)
    {
        var dialog = new MessageDialog(owner, title, message, primaryText, secondaryText, danger);
        return dialog.ShowDialog() == true && dialog._primaryClicked;
    }
}
