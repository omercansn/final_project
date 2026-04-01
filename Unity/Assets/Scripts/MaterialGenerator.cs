#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Outil éditeur pour générer les matériaux URP du prototype FPS Arena.
/// Crée deux matériaux émissifs : le virus ennemi (rouge/violet) et
/// le projectile (cyan), compatibles avec le pipeline de rendu URP
/// et l'effet Bloom du post-traitement.
/// </summary>
public class MaterialGenerator : MonoBehaviour
{
    /// <summary>
    /// Génère les matériaux et les enregistre dans Assets/Materials/.
    /// Accessible via le menu Unity : Tools > Generate FPS Arena Materials.
    /// </summary>
    [MenuItem("Tools/Generate FPS Arena Materials")]
    public static void GenerateMaterials()
    {
        string path = "Assets/Materials/";
        
        // Créer le dossier Materials s'il n'existe pas
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }

        // --- 1. Matériau du virus ennemi (émission rouge/violet foncé) ---
        Material virusMat = new Material(
            Shader.Find("Universal Render Pipeline/Lit"));
        virusMat.SetColor("_BaseColor",
            new Color(0.1f, 0.0f, 0.15f)); // Violet foncé
        virusMat.SetFloat("_Metallic", 0.0f);
        virusMat.SetFloat("_Smoothness", 0.3f);
        
        // Activer l'émission pour le ciblage Bloom HDR
        virusMat.EnableKeyword("_EMISSION");
        virusMat.globalIlluminationFlags =
            MaterialGlobalIlluminationFlags.RealtimeEmissive;
        
        // Émission rouge/rose multipliée pour l'intensité HDR
        Color emissionColor = new Color(1.0f, 0.0f, 0.2f) * 4.0f; 
        virusMat.SetColor("_EmissionColor", emissionColor);

        AssetDatabase.CreateAsset(virusMat, path + "Enemy_Virus.mat");

        // --- 2. Matériau du projectile (émission cyan) ---
        Material bulletMat = new Material(
            Shader.Find("Universal Render Pipeline/Lit"));
        bulletMat.SetColor("_BaseColor",
            new Color(0.0f, 0.2f, 0.2f)); 
        
        bulletMat.EnableKeyword("_EMISSION");
        bulletMat.globalIlluminationFlags =
            MaterialGlobalIlluminationFlags.RealtimeEmissive;
        
        // Émission cyan intense pour la visibilité
        Color cyanEmission = new Color(0.0f, 1.0f, 0.8f) * 6.0f;
        bulletMat.SetColor("_EmissionColor", cyanEmission);

        AssetDatabase.CreateAsset(bulletMat, path + "Bullet_Packet.mat");

        AssetDatabase.SaveAssets();
        Debug.Log(
            "MaterialGenerator : Enemy_Virus.mat et Bullet_Packet.mat "
            + "créés avec succès.");
    }
}
#endif
