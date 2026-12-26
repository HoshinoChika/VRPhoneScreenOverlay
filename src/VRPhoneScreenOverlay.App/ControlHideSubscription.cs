namespace VRPhoneScreenOverlay.App;

// WinForms does not raise a descendant's VisibleChanged when an ancestor is hidden.
// Observe the container chain only while the popup or page-bound operation is active.
internal sealed class ControlHideSubscription : IDisposable
{
    private readonly List<Control> _chain = [];
    private readonly Action _onHidden;

    internal ControlHideSubscription(Control control, Action onHidden)
    {
        _onHidden = onHidden;
        for (Control? ancestor = control; ancestor is not null; ancestor = ancestor.Parent)
        {
            _chain.Add(ancestor);
            ancestor.VisibleChanged += OnVisibilityChanged;
        }
    }

    private void OnVisibilityChanged(object? sender, EventArgs args)
    {
        if (sender is Control { Visible: false }) { _onHidden(); }
    }

    public void Dispose()
    {
        foreach (Control ancestor in _chain) { ancestor.VisibleChanged -= OnVisibilityChanged; }
        _chain.Clear();
    }
}
