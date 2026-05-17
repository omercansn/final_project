using UnityEngine;

/// <summary>
/// Fournit une police unifiée pour toute l'interface du jeu.
/// Charge depuis Resources/Fonts/GameFont si disponible,
/// sinon bascule sur la police intégrée Unity (compatible WebGL).
/// Placer le fichier .ttf souhaité dans Assets/Resources/Fonts/GameFont.ttf.
/// </summary>
public static class UIFont
{
    private static Font _cached;

    public static Font Get()
    {
        if (_cached != null) return _cached;
        _cached = Resources.Load<Font>("Fonts/GameFont");
        if (_cached == null)
            _cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return _cached;
    }
}
