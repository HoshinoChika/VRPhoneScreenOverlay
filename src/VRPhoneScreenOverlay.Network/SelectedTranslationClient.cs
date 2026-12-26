using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Network;

public sealed class SelectedTranslationClient(ITranslationModelClient builtIn, ITranslationModelClient personal)
{
    public ITranslationModelClient Select(TranslationApiSource source) => source switch
    {
        TranslationApiSource.BuiltIn => builtIn,
        TranslationApiSource.Personal => personal,
        _ => throw new ArgumentOutOfRangeException(nameof(source))
    };
}
