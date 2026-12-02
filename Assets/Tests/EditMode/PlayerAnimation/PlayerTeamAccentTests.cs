using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public class PlayerTeamAccentTests
{
    private const string PrefabPath = "Assets/Scripts/Player/PlayerPrefab.prefab";

    [Test]
    public void TeamAndFlashTargetOnlyTheAnimatedBodyMaterial()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        SpriteRenderer body = prefab.transform.Find("Sprite").GetComponent<SpriteRenderer>();
        SpriteRenderer weapon = prefab.transform.Find("WeaponFacing/WeaponVisual").GetComponent<SpriteRenderer>();
        foreach (string component in new[] { "PlayerTeamData", "HitFlash" })
        {
            var settings = new SerializedObject(prefab.GetComponent(component));
            Assert.AreSame(body, settings.FindProperty("spriteRenderer").objectReferenceValue, component);
        }
        var stats = new SerializedObject(prefab.GetComponent("PlayerStatsHandler"));
        Assert.AreSame(body, stats.FindProperty("bodyRenderer").objectReferenceValue);
        Assert.IsTrue(body.sharedMaterial.HasProperty("_TeamColor"));
        Assert.IsTrue(body.sharedMaterial.HasProperty("_HitFlash"));
        Assert.AreNotSame(body.sharedMaterial, weapon.sharedMaterial);
        Assert.IsFalse(ShaderUtil.ShaderHasError(body.sharedMaterial.shader));
    }

    [Test]
    public void EveryAnimatedMageTextureHasAnAlignedLinearClothingMask()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Transform body = prefab.transform.Find("Sprite");
        var textures = new HashSet<Texture2D> { body.GetComponent<SpriteRenderer>().sprite.texture };
        foreach (var clip in body.GetComponent<Animator>().runtimeAnimatorController.animationClips.Distinct())
        {
            if (clip.name == "Dead") continue; // Black line art, without clothing pixels.
            foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
            {
                if (binding.type != typeof(SpriteRenderer) || binding.propertyName != "m_Sprite") continue;
                foreach (var key in AnimationUtility.GetObjectReferenceCurve(clip, binding))
                    if (key.value is Sprite sprite) textures.Add(sprite.texture);
            }
        }

        foreach (Texture2D texture in textures)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
            Texture2D mask = importer.secondarySpriteTextures.SingleOrDefault(t => t.name == "_TeamMask").texture;
            Assert.IsNotNull(mask, texture.name);
            Assert.AreEqual(texture.width, mask.width, texture.name);
            Assert.AreEqual(texture.height, mask.height, texture.name);
            var maskImporter = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mask));
            Assert.IsFalse(maskImporter.sRGBTexture, mask.name);
        }
    }

    [Test]
    public void WalkUsesOrderedNoOrbRunFramesWithExistingTiming()
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animation/Player Walk.anim");
        EditorCurveBinding binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single();
        Assert.AreEqual(typeof(SpriteRenderer), binding.type);
        Assert.AreEqual("m_Sprite", binding.propertyName);
        Assert.AreEqual(string.Empty, binding.path);
        ObjectReferenceKeyframe[] frames = AnimationUtility.GetObjectReferenceCurve(clip, binding);
        float[] times = { 0f, 0.1f, 13f / 60f, 19f / 60f, 25f / 60f, 0.5f,
            35f / 60f, 40f / 60f, 0.75f, 50f / 60f, 55f / 60f, 1f };
        Assert.AreEqual(times.Length, frames.Length);
        for (int i = 0; i < frames.Length; i++)
        {
            string path = "Assets/Animation/Brents/No Orb Anims/Blue Mist Mage Run Left/" +
                $"Run (Left) (12 Frames)_{i:D4}.png";
            Sprite expected = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Single();
            Assert.AreSame(expected, frames[i].value, path);
            Assert.AreEqual(times[i], frames[i].time, 0.00001f, path);
        }
        Assert.AreEqual(60f, clip.frameRate);
        Assert.AreEqual(61f / 60f, clip.length, 0.00001f);
        Assert.IsTrue(clip.isLooping);
    }

    [TestCase("Player_Idle", 1f)]
    [TestCase("Player Walk", 1f)]
    [TestCase("Player Walk", -1f)]
    public void SameBodyMaterialRendersDifferentRobesAndIdenticalFaceAndJewels(string pose, float facing)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            Assert.Ignore("Rendering requires a graphics device.");

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var source = prefab.transform.Find("Sprite").GetComponent<SpriteRenderer>();
        var preview = new PreviewRenderUtility();
        try
        {
            var body = new GameObject("Body").AddComponent<SpriteRenderer>();
            preview.AddSingleGO(body.gameObject);
            body.transform.localScale = new Vector3(facing, 1f, 1f);
            body.sharedMaterial = source.sharedMaterial;
            body.sprite = source.sprite;
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Animation/{pose}.anim");
            var block = new MaterialPropertyBlock();
            Color32[] Draw(string teamAsset)
            {
                var team = new SerializedObject(AssetDatabase.LoadMainAssetAtPath($"Assets/Scripts/Teams/{teamAsset}.asset"));
                body.GetPropertyBlock(block);
                block.SetColor("_TeamColor", team.FindProperty("teamColor").colorValue);
                body.SetPropertyBlock(block);
                clip.SampleAnimation(body.gameObject, clip.length * 0.5f);
                preview.BeginStaticPreview(new Rect(0, 0, 128, 128));
                Camera camera = preview.camera;
                camera.orthographic = true;
                camera.orthographicSize = body.bounds.extents.y * 1.05f;
                camera.transform.position = body.bounds.center + Vector3.back * 10f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                preview.Render(true);
                Texture2D image = preview.EndStaticPreview();
                try { return image.GetPixels32(); }
                finally { Object.DestroyImmediate(image); }
            }

            var blue = Draw("Team1Data");
            var red = Draw("Team2Data");
            int changedCloth = 0, unchangedFace = 0, unchangedGold = 0;
            for (int i = 0; i < red.Length; i++)
            {
                Color32 b = blue[i], r = red[i];
                if (b.b > b.r + 80 && r.r > r.b + 80) changedCloth++;
                if (!r.Equals(b)) continue;
                if (b.b > b.g + 30 && b.g > b.r + 15) unchangedFace++;
                if (b.r > b.b + 80 && b.g > b.b + 50) unchangedGold++;
            }
            Assert.Greater(changedCloth, 200);
            Assert.Greater(unchangedFace, 30);
            Assert.Greater(unchangedGold, 5);
        }
        finally { preview.Cleanup(); }
    }
}
