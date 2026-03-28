#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public class MaterialGenerator : MonoBehaviour
{
    [MenuItem("Tools/Generate FPS Arena Materials")]
    public static void GenerateMaterials()
    {
        string path = "Assets/Materials/";
        
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }

        // 1. Enemy Virus Material (Dark Purple/Red Emission)
        Material virusMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        virusMat.SetColor("_BaseColor", new Color(0.1f, 0.0f, 0.15f)); // Dark Purple
        virusMat.SetFloat("_Metallic", 0.0f);
        virusMat.SetFloat("_Smoothness", 0.3f);
        
        // Enable Emission
        virusMat.EnableKeyword("_EMISSION");
        virusMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        
        // Red/Pink emission multiplied for HDR intensity (Bloom target)
        Color emissionColor = new Color(1.0f, 0.0f, 0.2f) * 4.0f; 
        virusMat.SetColor("_EmissionColor", emissionColor);

        AssetDatabase.CreateAsset(virusMat, path + "Enemy_Virus.mat");

        // 2. Bullet Packet Material (Cyan Emission)
        Material bulletMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        bulletMat.SetColor("_BaseColor", new Color(0.0f, 0.2f, 0.2f)); 
        
        bulletMat.EnableKeyword("_EMISSION");
        bulletMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        
        // Cyan emission
        Color cyanEmission = new Color(0.0f, 1.0f, 0.8f) * 6.0f;
        bulletMat.SetColor("_EmissionColor", cyanEmission);

        AssetDatabase.CreateAsset(bulletMat, path + "Bullet_Packet.mat");

        AssetDatabase.SaveAssets();
        Debug.Log("MaterialGenerator: Created Enemy_Virus.mat and Bullet_Packet.mat successfully.");
    }
}
#endif
