namespace VRPhoneScreenOverlay.App.Views;

// WinForms pages contain independent child windows. Compose their paints together
// so switching pages cannot reveal the cleared container between child paints.
public sealed class MainPageHost : Panel
{
    protected override CreateParams CreateParams
    {
        get
        {
            const int wsExComposited = 0x02000000;
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= wsExComposited;
            return parameters;
        }
    }
}
