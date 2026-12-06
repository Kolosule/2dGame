using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Fusion;
using Fusion.Addons.Physics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;
using Behaviour = UnityEngine.Behaviour;
using Object = UnityEngine.Object;

public class PlayerTeamAccentTests
{
    private const string PrefabPath = "Assets/Scripts/Player/PlayerPrefab.prefab";
    private const string BlueMaterialPath = "Assets/Art/TeamAccents/PlayerTeamAccent.mat";
    private const string RedMaterialPath = "Assets/Art/TeamAccents/PlayerTeamAccentRed.mat";

    private static readonly Color32 BlueRobe = new Color32(0x26, 0x75, 0xE8, 0xFF);
    private static readonly Color32 BlueHood = new Color32(0x68, 0x91, 0xE6, 0xFF);
    private static readonly Color32 RedRobe = new Color32(0xA6, 0x05, 0x05, 0xFF);
    private static readonly Color32 RedHood = new Color32(0xEA, 0x84, 0x84, 0xFF);

    [Test]
    public void TeamAndFlashTargetOnlyTheAnimatedBodyMaterial()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Material blueMat = AssetDatabase.LoadAssetAtPath<Material>(BlueMaterialPath);
        Material redMat = AssetDatabase.LoadAssetAtPath<Material>(RedMaterialPath);
        SpriteRenderer body = prefab.transform.Find("Sprite").GetComponent<SpriteRenderer>();
        SpriteRenderer weapon = prefab.transform.Find("WeaponFacing/WeaponVisual").GetComponent<SpriteRenderer>();

        foreach (string component in new[] { "PlayerTeamData", "HitFlash" })
        {
            var settings = new SerializedObject(prefab.GetComponent(component));
            Assert.AreSame(body, settings.FindProperty("spriteRenderer").objectReferenceValue, component);
        }

        var teamSettings = new SerializedObject(prefab.GetComponent("PlayerTeamData"));
        Assert.AreSame(blueMat, teamSettings.FindProperty("blueTeamMaterial").objectReferenceValue);
        Assert.AreSame(redMat, teamSettings.FindProperty("redTeamMaterial").objectReferenceValue);
        Assert.AreSame(blueMat, body.sharedMaterial);

        var stats = new SerializedObject(prefab.GetComponent("PlayerStatsHandler"));
        Assert.AreSame(body, stats.FindProperty("bodyRenderer").objectReferenceValue);

        foreach (Material mat in new[] { blueMat, redMat })
        {
            Assert.IsNotNull(mat);
            Assert.IsTrue(mat.HasProperty("_RobeColor"), mat.name);
            Assert.IsTrue(mat.HasProperty("_HoodColor"), mat.name);
            Assert.IsTrue(mat.HasProperty("_RecolorWeight"), mat.name);
            Assert.IsTrue(mat.HasProperty("_HitFlash"), mat.name);
            Assert.AreNotSame(mat, weapon.sharedMaterial, mat.name);
            Assert.IsFalse(ShaderUtil.ShaderHasError(mat.shader), mat.name);
        }

        Assert.AreEqual(0f, blueMat.GetFloat("_RecolorWeight"), 0.0001f);
        Assert.AreEqual(1f, redMat.GetFloat("_RecolorWeight"), 0.0001f);
        AssertColorClose(RedRobe, (Color32)redMat.GetColor("_RobeColor"), 1, "Red robe material color");
        AssertColorClose(RedHood, (Color32)redMat.GetColor("_HoodColor"), 1, "Red hood material color");

        // UI / HUD / flag arrow Team2Data color stays independent of the player model's robe hex.
        var team2 = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/Scripts/Teams/Team2Data.asset"));
        Color uiRed = team2.FindProperty("teamColor").colorValue;
        Assert.Greater(uiRed.r, 0.8f);
    }

    [Test]
    public void EveryAnimatedMageTextureHasAnAlignedLinearTwoChannelMask()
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

        var checkedMasks = new HashSet<string>();
        foreach (Texture2D texture in textures)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
            Texture2D mask = importer.secondarySpriteTextures.SingleOrDefault(t => t.name == "_TeamMask").texture;
            Assert.IsNotNull(mask, texture.name);
            Assert.AreEqual(texture.width, mask.width, texture.name);
            Assert.AreEqual(texture.height, mask.height, texture.name);

            string maskPath = AssetDatabase.GetAssetPath(mask);
            var maskImporter = (TextureImporter)AssetImporter.GetAtPath(maskPath);
            Assert.IsFalse(maskImporter.sRGBTexture, mask.name);

            if (!checkedMasks.Add(maskPath)) continue;
            var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                Assert.IsTrue(raw.LoadImage(File.ReadAllBytes(maskPath)), maskPath);
                int robePixels = 0, hoodPixels = 0, overlapPixels = 0;
                Color32[] pixels = raw.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    bool hasRobe = pixels[i].r > 128;
                    bool hasHood = pixels[i].g > 128;
                    if (hasRobe) robePixels++;
                    if (hasHood) hoodPixels++;
                    if (hasRobe && hasHood) overlapPixels++;
                }
                Assert.Greater(robePixels, 50000, mask.name);
                Assert.Greater(hoodPixels, 10000, mask.name);
                Assert.AreEqual(0, overlapPixels, mask.name);
            }
            finally { Object.DestroyImmediate(raw); }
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

    [Test]
    public void DashHoldsMatchingNoOrbFrameWithExistingTiming()
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(
            "Assets/MetroidvaniaController/Animation/Player/Dash.anim");
        EditorCurveBinding binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single();
        Assert.AreEqual(typeof(SpriteRenderer), binding.type);
        Assert.AreEqual("m_Sprite", binding.propertyName);
        Assert.AreEqual(string.Empty, binding.path);
        ObjectReferenceKeyframe[] frames = AnimationUtility.GetObjectReferenceCurve(clip, binding);
        Sprite expected = AssetDatabase.LoadAllAssetsAtPath(
            "Assets/Animation/Brents/No Orb Anims/Blue Mist Mage Run Left/" +
            "Run (Left) (12 Frames)_0007.png").OfType<Sprite>().Single();
        float[] times = { 0f, 5f / 60f, 10f / 60f };
        Assert.AreEqual(times.Length, frames.Length);
        for (int i = 0; i < frames.Length; i++)
        {
            Assert.AreSame(expected, frames[i].value);
            Assert.AreEqual(times[i], frames[i].time, 0.00001f);
        }
        Assert.AreEqual(60f, clip.frameRate);
        Assert.AreEqual(11f / 60f, clip.length, 0.00001f);
        Assert.IsFalse(clip.isLooping);
    }

    [TestCase("Player_Idle", 1f)]
    [TestCase("Player Walk", 1f)]
    [TestCase("Player Walk", -1f)]
    [TestCase("Player Jump", 1f)]
    [TestCase("Dash", 1f)]
    [TestCase("Dash", -1f)]
    public void TeamMaterialsKeepBlueOriginalAndRenderExactRedRobeAndHood(string pose, float facing)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            Assert.Ignore("Rendering requires a graphics device.");

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Material blueMat = AssetDatabase.LoadAssetAtPath<Material>(BlueMaterialPath);
        Material redMat = AssetDatabase.LoadAssetAtPath<Material>(RedMaterialPath);
        var source = prefab.transform.Find("Sprite").GetComponent<SpriteRenderer>();
        var preview = new PreviewRenderUtility();
        try
        {
            var body = new GameObject("Body").AddComponent<SpriteRenderer>();
            preview.AddSingleGO(body.gameObject);
            body.transform.localScale = new Vector3(facing, 1f, 1f);
            body.sprite = source.sprite;
            string clipPath = pose == "Dash"
                ? "Assets/MetroidvaniaController/Animation/Player/Dash.anim"
                : $"Assets/Animation/{pose}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);

            Color32[] Draw(Material material)
            {
                body.sharedMaterial = material;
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

            var blue = Draw(blueMat);
            var red = Draw(redMat);
            int matchedRobe = 0, matchedHood = 0, unchangedGold = 0, unchangedWhite = 0;
            for (int i = 0; i < red.Length; i++)
            {
                Color32 b = blue[i], r = red[i];
                if (IsNear(b, BlueRobe, 8) && IsNear(r, RedRobe, 8)) matchedRobe++;
                if (IsNear(b, BlueHood, 8) && IsNear(r, RedHood, 8)) matchedHood++;
                if (!r.Equals(b)) continue;
                if (b.r > b.b + 80 && b.g > b.b + 50) unchangedGold++;
                if (b.r > 240 && b.g > 240 && b.b > 240) unchangedWhite++;
            }

            Assert.Greater(matchedRobe, 200, $"{pose} facing={facing} robe pixels did not map #2675E8 -> #A60505.");
            Assert.Greater(matchedHood, 30, $"{pose} facing={facing} hood pixels did not map #6891E6 -> #EA8484.");
            Assert.Greater(unchangedGold, 5, $"{pose} facing={facing} gold jewels/tassel changed.");
            Assert.Greater(unchangedWhite, 15, $"{pose} facing={facing} white eyes changed.");
        }
        finally { preview.Cleanup(); }
    }

    [UnityTest]
    public IEnumerator GameplaySceneFusionPlayersRenderTeamColorsReassignAndFlashCleanly()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            Assert.Ignore("Rendering requires a graphics device.");

        yield return new EnterPlayMode();

        Type presentation = Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true);
        const BindingFlags staticMembers = BindingFlags.Static | BindingFlags.NonPublic;
        const BindingFlags instMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo headlessActive = presentation.GetField("active", staticMembers);
        FieldInfo roleResolved = presentation.GetField("roleResolved", staticMembers);
        FieldInfo processIsHeadless = presentation.GetField("processIsHeadless", staticMembers);
        object oldActive = headlessActive.GetValue(null);
        object oldRoleResolved = roleResolved.GetValue(null);
        object oldProcessIsHeadless = processIsHeadless.GetValue(null);

        NetworkRunner runner = null;
        GameObject runnerGo = null;
        bool oldIgnore = LogAssert.ignoreFailingMessages;
        try
        {
            LogAssert.ignoreFailingMessages = true;
            headlessActive.SetValue(null, false);
            roleResolved.SetValue(null, true);
            processIsHeadless.SetValue(null, false);

            runnerGo = new GameObject("TeamColorTestRunner");
            Object.DontDestroyOnLoad(runnerGo);
            runner = runnerGo.AddComponent<NetworkRunner>();
            runnerGo.AddComponent<RunnerSimulatePhysics2D>();
            var sceneManager = runnerGo.AddComponent<NetworkSceneManagerDefault>();
            var start = runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Single,
                Scene = SceneRef.FromIndex(1),
                SceneManager = sceneManager,
                Config = NetworkProjectConfig.Global
            });
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!start.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(start.IsCompleted && start.Result.Ok, "Fusion failed to start.");
            while (SceneManager.GetActiveScene().name != "Gameplay" && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < 8; i++)
            {
                runner.UpdateInternal(runner.DeltaTime);
                yield return null;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Material blueMat = AssetDatabase.LoadAssetAtPath<Material>(BlueMaterialPath);
            Material redMat = AssetDatabase.LoadAssetAtPath<Material>(RedMaterialPath);
            Type ptdType = Type.GetType("PlayerTeamData, Assembly-CSharp", true);
            Type teamEnum = Type.GetType("Team, Assembly-CSharp", true);
            object team1 = Enum.Parse(teamEnum, "Team1");
            object team2 = Enum.Parse(teamEnum, "Team2");

            NetworkObject p1 = runner.Spawn(prefab, new Vector3(-2f, 0f, 0f), Quaternion.identity, runner.LocalPlayer,
                (r, obj) =>
                {
                    Component ptd = obj.GetComponent(ptdType);
                    ptdType.GetMethod("SetTeam", instMembers).Invoke(ptd, new[] { team1 });
                });
            NetworkObject p2 = runner.Spawn(prefab, new Vector3(2f, 0f, 0f), Quaternion.identity, PlayerRef.None,
                (r, obj) =>
                {
                    Component ptd = obj.GetComponent(ptdType);
                    ptdType.GetMethod("SetTeam", instMembers).Invoke(ptd, new[] { team2 });
                });

            // Keep both players visible to Camera.main regardless of fog walls.
            Type fogType = Type.GetType("FogOfWarSystem, Assembly-CSharp", true);
            var fog = Object.FindFirstObjectByType(fogType) as Behaviour;
            if (fog != null) fog.enabled = false;
            Type fogTargetType = Type.GetType("FogOfWarTarget, Assembly-CSharp", true);
            fogTargetType.GetMethod("RevealAll", BindingFlags.Static | BindingFlags.Public).Invoke(null, null);

            for (int i = 0; i < 6; i++)
            {
                runner.UpdateInternal(runner.DeltaTime);
                yield return null;
            }

            Camera cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing in Gameplay.unity");
            foreach (var mb in cam.GetComponents<MonoBehaviour>())
                if (mb != null && mb.GetType().Name.Contains("PlayerCamera")) mb.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = 2.5f;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            p1.transform.position = new Vector3(-1.8f, 0f, 0f);
            p2.transform.position = new Vector3(1.8f, 0f, 0f);

            SpriteRenderer sr1 = p1.transform.Find("Sprite").GetComponent<SpriteRenderer>();
            SpriteRenderer sr2 = p2.transform.Find("Sprite").GetComponent<SpriteRenderer>();
            Assert.AreSame(blueMat, sr1.sharedMaterial);
            Assert.AreSame(redMat, sr2.sharedMaterial);
            Assert.IsFalse(sr1.HasPropertyBlock());
            Assert.IsFalse(sr2.HasPropertyBlock());

            // Render once to ensure URP initializes SRP Batcher, then render and inspect pixels.
            Texture2D Capture()
            {
                var rt = new RenderTexture(512, 256, 24, RenderTextureFormat.ARGB32);
                var prevTarget = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = prevTarget;

                var prevActive = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(512, 256, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, 512, 256), 0, 0);
                tex.Apply();
                RenderTexture.active = prevActive;
                Object.DestroyImmediate(rt);
                return tex;
            }

            Texture2D warmup = Capture();
            Object.DestroyImmediate(warmup);
            Assert.IsTrue(GraphicsSettings.useScriptableRenderPipelineBatching,
                "URP should have SRP Batcher active during Gameplay rendering.");

            Texture2D shot = Capture();
            try
            {
                string snapshotPath = Environment.GetEnvironmentVariable("TEAM_COLOR_SNAPSHOT_PATH");
                if (!string.IsNullOrEmpty(snapshotPath))
                    File.WriteAllBytes(snapshotPath, shot.EncodeToPNG());

                CountHalfColors(shot.GetPixels32(), 512, 256, out var left, out var right);
                Assert.Greater(left.blueRobe, 400, "Blue team player should keep original #2675E8 robe.");
                Assert.Greater(left.blueHood, 60, "Blue team player should keep original #6891E6 inner hood.");
                Assert.AreEqual(0, left.redRobe, "Blue team player must not render red robe pixels.");
                Assert.AreEqual(0, left.redHood, "Blue team player must not render red hood pixels.");

                Assert.Greater(right.redRobe, 400, "Red team player should render #A60505 robe.");
                Assert.Greater(right.redHood, 60, "Red team player should render #EA8484 inner hood.");
                Assert.AreEqual(0, right.blueRobe, "Red team player must not retain blue robe pixels.");
                Assert.AreEqual(0, right.blueHood, "Red team player must not retain blue hood pixels.");
            }
            finally { Object.DestroyImmediate(shot); }

            // Verify HitFlash flashes white on Red player and cleanly detaches MPB afterward.
            Component flash2 = p2.GetComponent(Type.GetType("HitFlash, Assembly-CSharp", true));
            MethodInfo setFlash = flash2.GetType().GetMethod("SetFlash", instMembers);
            setFlash.Invoke(flash2, new object[] { 1f });
            Texture2D flashed = Capture();
            try
            {
                CountHalfColors(flashed.GetPixels32(), 512, 256, out _, out var rightFlash);
                Assert.Greater(rightFlash.white, 800, "HitFlash should flash the red player white.");
                Assert.AreEqual(0, rightFlash.redRobe, "Full HitFlash should temporarily cover red robe.");
            }
            finally { Object.DestroyImmediate(flashed); }

            setFlash.Invoke(flash2, new object[] { 0f });
            Assert.IsFalse(sr2.HasPropertyBlock(), "HitFlash should detach its property block after flashing.");
            Texture2D restored = Capture();
            try
            {
                CountHalfColors(restored.GetPixels32(), 512, 256, out _, out var rightRestored);
                Assert.Greater(rightRestored.redRobe, 400, "Red robe must restore cleanly after HitFlash.");
                Assert.Greater(rightRestored.redHood, 60, "Red hood must restore cleanly after HitFlash.");
            }
            finally { Object.DestroyImmediate(restored); }

            // Verify stealth/death alpha doesn't touch team materials, and team reassignment swaps materials.
            Color faded = sr2.color;
            faded.a = 0.5f;
            sr2.color = faded;
            Assert.AreSame(redMat, sr2.sharedMaterial);

            Component ptd1 = p1.GetComponent(ptdType);
            Component ptd2 = p2.GetComponent(ptdType);
            ptdType.GetMethod("SetTeam", instMembers).Invoke(ptd1, new[] { team2 });
            ptdType.GetMethod("SetTeam", instMembers).Invoke(ptd2, new[] { team1 });
            ptdType.GetMethod("Render", instMembers).Invoke(ptd1, null);
            ptdType.GetMethod("Render", instMembers).Invoke(ptd2, null);
            Assert.AreSame(redMat, sr1.sharedMaterial, "Reassigning Team1 -> Team2 must switch to red material.");
            Assert.AreSame(blueMat, sr2.sharedMaterial, "Reassigning Team2 -> Team1 must switch back to blue material.");
        }
        finally
        {
            if (runner != null)
            {
                var sd = runner.Shutdown();
                while (!sd.IsCompleted) { }
            }
            if (runnerGo != null) Object.DestroyImmediate(runnerGo);
            headlessActive.SetValue(null, oldActive);
            roleResolved.SetValue(null, oldRoleResolved);
            processIsHeadless.SetValue(null, oldProcessIsHeadless);
            LogAssert.ignoreFailingMessages = oldIgnore;
        }
        yield return new ExitPlayMode();
    }

    private struct RegionCounts
    {
        public int blueRobe;
        public int blueHood;
        public int redRobe;
        public int redHood;
        public int white;
    }

    private static void CountHalfColors(Color32[] pixels, int width, int height,
        out RegionCounts left, out RegionCounts right)
    {
        left = default;
        right = default;
        int mid = width / 2;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color32 c = pixels[y * width + x];
                ref RegionCounts bucket = ref (x < mid ? ref left : ref right);
                if (IsNear(c, BlueRobe, 10)) bucket.blueRobe++;
                if (IsNear(c, BlueHood, 10)) bucket.blueHood++;
                if (IsNear(c, RedRobe, 10)) bucket.redRobe++;
                if (IsNear(c, RedHood, 10)) bucket.redHood++;
                if (c.r > 240 && c.g > 240 && c.b > 240) bucket.white++;
            }
        }
    }

    private static bool IsNear(Color32 actual, Color32 expected, int tolerance) =>
        Math.Abs(actual.r - expected.r) <= tolerance &&
        Math.Abs(actual.g - expected.g) <= tolerance &&
        Math.Abs(actual.b - expected.b) <= tolerance;

    private static void AssertColorClose(Color32 expected, Color32 actual, int tolerance, string label)
    {
        Assert.IsTrue(IsNear(actual, expected, tolerance),
            $"{label}: expected #{expected.r:X2}{expected.g:X2}{expected.b:X2}, got #{actual.r:X2}{actual.g:X2}{actual.b:X2}");
    }
}
