namespace VRPhoneScreenOverlay.App;

/// <summary>Commits a visible editor on clicks outside it and when its window loses activation.</summary>
internal sealed class OutsideInputCommit : IDisposable
{
    private readonly Form _form;
    private readonly Action<Control?> _commitOutside;
    private readonly HashSet<Control> _controls = [];

    internal OutsideInputCommit(Form form, params MotionValueControl[] inputs) : this(form, target =>
    {
        foreach (MotionValueControl input in inputs)
        {
            if (CanCommit(input, target)) { input.Commit(); }
        }
    })
    { }

    internal OutsideInputCommit(Form form, Control input, Action commit, Control? companion = null) : this(form, target =>
    {
        if (CanCommit(input, target) && !Inside(companion, target)) { commit(); }
    })
    { }

    private OutsideInputCommit(Form form, Action<Control?> commitOutside)
    {
        _form = form;
        _commitOutside = commitOutside;
        Attach(form);
        _form.Deactivate += OnDeactivate;
    }

    private void Attach(Control control)
    {
        if (!_controls.Add(control)) { return; }
        control.MouseDown += OnMouseDown;
        control.ControlAdded += OnControlAdded;
        control.ControlRemoved += OnControlRemoved;
        foreach (Control child in control.Controls) { Attach(child); }
    }

    private void Detach(Control control)
    {
        if (!_controls.Remove(control)) { return; }
        Unsubscribe(control);
        foreach (Control child in control.Controls) { Detach(child); }
    }

    private void Unsubscribe(Control control)
    {
        control.MouseDown -= OnMouseDown;
        control.ControlAdded -= OnControlAdded;
        control.ControlRemoved -= OnControlRemoved;
    }

    private void OnControlAdded(object? sender, ControlEventArgs e) { if (e.Control is { } control) { Attach(control); } }
    private void OnControlRemoved(object? sender, ControlEventArgs e) { if (e.Control is { } control) { Detach(control); } }
    private void OnMouseDown(object? sender, MouseEventArgs e) => _commitOutside(sender as Control);
    private void OnDeactivate(object? sender, EventArgs e) => _commitOutside(null);
    private static bool CanCommit(Control input, Control? target) =>
        !input.IsDisposed && input.Visible && input.Enabled && !Inside(input, target);
    private static bool Inside(Control? root, Control? target) =>
        root is not null && target is not null && (root == target || root.Contains(target));
    public void Dispose()
    {
        _form.Deactivate -= OnDeactivate;
        foreach (Control control in _controls) { Unsubscribe(control); }
        _controls.Clear();
    }
}
