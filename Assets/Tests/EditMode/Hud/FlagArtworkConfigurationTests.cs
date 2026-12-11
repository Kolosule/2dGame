using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class FlagArtworkConfigurationTests
{
    [TestCase("Team1Flag")]
    [TestCase("Team2Flag")]
    public void PlayableFlagUsesOriginalArtworkWithoutResizingItsPickupArea(string name)
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/Gameplay.unity", OpenSceneMode.Additive);
        try
        {
            GameObject flag = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == name)
                        flag = child.gameObject;
                }
            }

            Assert.IsNotNull(flag);
            var renderer = flag.GetComponent<SpriteRenderer>();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Flag_final_001.png");
            Assert.IsNotNull(sprite, "The flag artwork must be imported as a sprite.");
            Assert.AreSame(sprite, renderer.sprite);
            Assert.AreEqual(Color.white, renderer.color, "Do not multiply the artwork by a team tint.");
            Assert.That(renderer.bounds.size.x, Is.EqualTo(1f).Within(0.001f),
                "Keep the previous placeholder's world-space width.");
            Assert.That(renderer.bounds.size.x / renderer.bounds.size.y, Is.EqualTo(2f).Within(0.001f));
            Assert.AreEqual(new Vector3(5f, 5f, 1f), flag.transform.localScale);
            Assert.AreEqual(Vector2.one, flag.GetComponent<BoxCollider2D>().size);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }
}
