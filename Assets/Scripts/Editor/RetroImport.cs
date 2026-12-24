using UnityEditor;
using UnityEngine;

// Keeps the menu pictures and fonts sharp. Unity runs this by itself whenever one of
// them is added or changed, so you can edit them freely.
public class RetroImport : AssetPostprocessor
{
    bool IsOurs => assetPath.StartsWith("Assets/Resources/UI/") || assetPath.StartsWith("Assets/Resources/Faces/");
    bool IsVan => assetPath.StartsWith("Assets/Resources/Van/");        // for the ride at the start

    void OnPreprocessTexture()
    {
        TextureImporter picture = (TextureImporter)assetImporter;
        if (IsVan)
        {
            picture.filterMode = FilterMode.Point;
            picture.wrapMode = TextureWrapMode.Clamp;
            picture.textureCompression = TextureImporterCompression.Uncompressed;
        }
        if (!IsOurs) return;
        picture.textureType = TextureImporterType.Default;
        picture.filterMode = FilterMode.Point;
        picture.wrapMode = TextureWrapMode.Clamp;
        picture.npotScale = TextureImporterNPOTScale.None;      // its real size, not the nearest power of two
        picture.mipmapEnabled = false;
        picture.alphaIsTransparency = true;
        picture.textureCompression = TextureImporterCompression.Uncompressed;
    }

    void OnPreprocessModel()
    {
        if (!IsVan) return;
        ModelImporter model = (ModelImporter)assetImporter;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.animationType = ModelImporterAnimationType.None;
        model.importNormals = ModelImporterNormals.Import;
        model.addCollider = false;
    }

    void OnPreprocessAsset()
    {
        if (!IsOurs || !(assetImporter is TrueTypeFontImporter font)) return;
        font.fontRenderingMode = FontRenderingMode.HintedRaster;        // hard edges
    }

    // Dress Characters calls this, in case something was imported before this script existed.
    public static void Check()
    {
        foreach (string id in AssetDatabase.FindAssets("", new[] { "Assets/Resources/UI", "Assets/Resources/Faces" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(id);
            AssetImporter importer = AssetImporter.GetAtPath(path);
            if (importer is TextureImporter picture && picture.npotScale != TextureImporterNPOTScale.None
                || importer is TrueTypeFontImporter font && font.fontRenderingMode != FontRenderingMode.HintedRaster)
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }
}
