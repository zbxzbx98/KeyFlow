using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KeyFlow.App.Controls;

public partial class NumberBox : UserControl
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(int), typeof(NumberBox),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(int), typeof(NumberBox), new PropertyMetadata(0));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(int), typeof(NumberBox), new PropertyMetadata(100_000_000));

    public static readonly DependencyProperty IncrementProperty = DependencyProperty.Register(
        nameof(Increment), typeof(int), typeof(NumberBox), new PropertyMetadata(1));

    private bool _updatingText;

    public NumberBox()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            int clamped = Math.Clamp(Value, Minimum, Maximum);
            if (clamped != Value) SetValueAndPush(clamped);
            else UpdateText();
        };
    }

    public int Value
    {
        get => (int)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public int Minimum
    {
        get => (int)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public int Maximum
    {
        get => (int)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public int Increment
    {
        get => (int)GetValue(IncrementProperty);
        set => SetValue(IncrementProperty, value);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((NumberBox)d).UpdateText();
    }

    private void UpdateText()
    {
        if (_updatingText) return;
        _updatingText = true;
        Editor.Text = Value.ToString(CultureInfo.InvariantCulture);
        _updatingText = false;
    }

    private void SetValueAndPush(int requested)
    {
        int clamped = Math.Clamp(requested, Minimum, Maximum);
        if (Value != clamped)
        {
            SetCurrentValue(ValueProperty, clamped);
            GetBindingExpression(ValueProperty)?.UpdateSource();
        }
        UpdateText();
    }

    private void CommitText()
    {
        if (_updatingText) return;
        string text = Editor.Text.Trim().Replace("，", "").Replace(",", "");
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            SetValueAndPush(parsed);
        else
            UpdateText();
    }

    private void StepBy(int direction)
    {
        int current;
        if (int.TryParse(Editor.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            current = parsed;
        else
            current = Value;
        long next = (long)current + (long)direction * Increment;
        SetValueAndPush((int)Math.Clamp(next, Minimum, Maximum));
    }

    private void Up_Click(object sender, RoutedEventArgs e) => StepBy(+1);
    private void Down_Click(object sender, RoutedEventArgs e) => StepBy(-1);

    private void Editor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitText();
    private void Editor_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() => Editor.SelectAll()));
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitText();
            Editor.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            StepBy(+1);
            Editor.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            StepBy(-1);
            Editor.SelectAll();
            e.Handled = true;
        }
    }
}
