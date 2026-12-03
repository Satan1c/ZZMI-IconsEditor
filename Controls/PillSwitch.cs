using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Controls;

internal readonly record struct PillLabels(string On, string Off, string Partial);

// A tri-state switch: the owner decides what a click does and sets State again from the stored result.
internal sealed class PillSwitch : TemplatedControl
{
    internal static readonly StyledProperty<SwitchState> StateProperty =
        AvaloniaProperty.Register<PillSwitch, SwitchState>(nameof(State), SwitchState.Off);

    internal static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<PillSwitch, string>(nameof(Text), "");

    private readonly PillLabels labels;

    internal PillSwitch(PillLabels labels)
    {
        this.labels = labels;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        Apply(State);
    }

    internal event EventHandler? Click;

    internal SwitchState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    internal string Text => GetValue(TextProperty);

    // Both Off and Partial turn the switch on: a partial character is completed rather than switched off.
    internal static bool TurnsOn(SwitchState current) => current != SwitchState.On;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty)
            Apply(State);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton != MouseButton.Left)
            return;

        e.Handled = true;
        if (new Rect(Bounds.Size).Contains(e.GetPosition(this)))
            Click?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is not (Key.Space or Key.Enter))
            return;

        e.Handled = true;
        Click?.Invoke(this, EventArgs.Empty);
    }

    private void Apply(SwitchState state)
    {
        PseudoClasses.Set(":on", state == SwitchState.On);
        PseudoClasses.Set(":off", state == SwitchState.Off);
        PseudoClasses.Set(":partial", state == SwitchState.Partial);
        SetValue(TextProperty, state switch
        {
            SwitchState.On => labels.On,
            SwitchState.Partial => labels.Partial,
            _ => labels.Off
        });
    }
}
