using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ShowMeHow;

/// <summary>
/// The pill-shaped prompt box that appears on a double-tap of Shift: type or speak a question,
/// pick the Claude model, Enter to send, Esc to dismiss. Focus goes back to the app you were in.
/// </summary>
public partial class PillWindow : Window
{
    public event Action<string>? Submitted;
    public event Action? MicClicked;
    public event Action<string>? ModelChosen;
    /// <summary>The user started typing (so any listening should stop).</summary>
    public event Action? Typing;

    private IntPtr _previous;
    private bool _settingText;
    private string _model = "sonnet";

    public PillWindow()
    {
        InitializeComponent();
        Input.TextChanged += (_, _) =>
        {
            Placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!_settingText) Typing?.Invoke();
        };
        Input.PreviewKeyDown += OnKey;
        SendButton.Click += (_, _) => Submit();
        MicButton.Click += (_, _) => MicClicked?.Invoke();
        ModelButton.Click += (_, _) => OpenModelMenu();
        Deactivated += (_, _) => { if (IsVisible && ModelButton.ContextMenu is not { IsOpen: true }) Dismiss(restoreFocus: false); };
    }

    public bool IsOpen => IsVisible;

    public void Open(string model, string? status)
    {
        _previous = Native.GetForegroundWindow();
        SetModel(model);
        SetText("");
        SetStatus(status);
        SetListening(false);

        var wa = SystemParameters.WorkArea;
        Left = wa.Left + (wa.Width - Width) / 2;
        Show();
        UpdateLayout();
        Top = wa.Bottom - ActualHeight - 60;

        Native.ForceForeground(new WindowInteropHelper(this).Handle);
        Activate();
        Input.Focus();
        Keyboard.Focus(Input);

        Root.Opacity = 0;
        Root.RenderTransform = new TranslateTransform(0, 14);
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        ((TranslateTransform)Root.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Hides the pill and hands focus back to the app the user was working in.</summary>
    public void Dismiss(bool restoreFocus = true)
    {
        if (!IsVisible) return;
        Hide();
        if (restoreFocus && _previous != IntPtr.Zero) Native.SetForegroundWindow(_previous);
    }

    public void SetText(string text)
    {
        _settingText = true;
        Input.Text = text;
        Input.CaretIndex = text.Length;
        _settingText = false;
    }

    public void SetStatus(string? text)
    {
        Status.Text = text ?? "";
        Status.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetListening(bool on)
    {
        MicGlow.BeginAnimation(OpacityProperty, on
            ? new DoubleAnimation(0.45, 0.95, TimeSpan.FromMilliseconds(650)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever }
            : new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)));
        Placeholder.Text = on ? "Listening… or type instead" : "Ask me how to do anything…";
    }

    public void SetModel(string model)
    {
        _model = model;
        ModelText.Text = Settings.DisplayName(model);
    }

    private void OpenModelMenu()
    {
        var menu = new ContextMenu();
        foreach (var (alias, name) in Settings.Models)
        {
            var item = new MenuItem
            {
                Header = name,
                IsCheckable = true,
                IsChecked = alias.Equals(_model, StringComparison.OrdinalIgnoreCase),
            };
            item.Click += (_, _) =>
            {
                SetModel(alias);
                ModelChosen?.Invoke(alias);
                Input.Focus();
            };
            menu.Items.Add(item);
        }
        ModelButton.ContextMenu = menu;
        menu.PlacementTarget = ModelButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.IsOpen = true;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; Submit(); }
        else if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); }
    }

    public void Submit()
    {
        var text = Input.Text.Trim();
        if (text.Length == 0) return;
        Dismiss();
        Submitted?.Invoke(text);
    }
}
