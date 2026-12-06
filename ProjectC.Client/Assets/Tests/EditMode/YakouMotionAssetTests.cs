using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ProjectC.Client;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Tests
{
    public sealed class YakouMotionAssetTests
    {
        [Test]
        public void AuthoredSlimCutInPreservesTitleTransformAndInput()
        {
            var prefab = Resources.Load<GameObject>("UI/YakouSlimTurn");
            Assert.IsNotNull(prefab);
            var data = new SerializedObject(prefab.GetComponent<YakouSlimTurnView>());
            foreach (string name in new[] { "_ownBand", "_enemyBand" })
            {
                var sprite = (Sprite)data.FindProperty(name).objectReferenceValue;
                Assert.IsNotNull(sprite);
                Assert.AreEqual(1920f / 140, sprite.rect.width / sprite.rect.height, .001f);
            }
            var label = prefab.GetComponentInChildren<TMP_Text>(true);
            Assert.AreEqual("SlimBand", label.transform.parent.name);
            Assert.AreEqual(Vector3.one, label.transform.localScale);
            Assert.AreEqual(Quaternion.identity, label.transform.localRotation);
            Assert.IsFalse(prefab.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.IsFalse(prefab.GetComponentsInChildren<Graphic>(true).Any(graphic => graphic.raycastTarget));
        }

        [Test]
        public void FieldNegationMeshesShareTheCardsCoordinateOriginWithoutBlockingInput()
        {
            var prefab = Resources.Load<GameObject>("UI/YakouFieldNegation");
            Assert.IsNotNull(prefab);
            var graphics = prefab.GetComponentsInChildren<YakouFieldFxGraphic>();
            Assert.AreEqual(2, graphics.Length);
            foreach (var graphic in graphics)
            {
                var rect = graphic.rectTransform;
                Assert.AreEqual(Vector2.up, rect.pivot);
                Assert.AreEqual(Vector2.zero, rect.anchoredPosition);
                Assert.IsNotNull(graphic.GetComponent<CanvasRenderer>());
            }
            Assert.IsFalse(prefab.GetComponentsInChildren<Graphic>().Any(graphic => graphic.raycastTarget));
            Assert.IsEmpty(prefab.GetComponentsInChildren<CardWidget>());
        }

        [Test]
        public void ActionFlipbooksUseOneAtlasAndBoardDissolve()
        {
            var atlas = Resources.Load<Texture2D>("UI/YakouActionFlipbooks");
            Assert.IsNotNull(atlas);
            Assert.AreEqual(8 * 192, atlas.width);
            Assert.AreEqual(5 * 192, atlas.height);
            Assert.AreEqual(1, atlas.mipmapCount);
            var shader = Resources.Load<Shader>("UI/YakouFragmentDissolve");
            Assert.IsNotNull(shader);
            Assert.AreEqual("ProjectC/UI/Fragment Dissolve", shader.name);
        }

        [Test]
        public void MotionProfileIncludesApprovedClipsAndFieldNegation()
        {
            var asset = Resources.Load<TextAsset>("UI/YakouMotionV2");
            Assert.IsNotNull(asset);
            var profile = JObject.Parse(asset.text);
            CollectionAssert.AreEquivalent(new[]
            {
                "turn", "draw", "summon", "special", "discard", "necromancy", "devour", "manifest",
                "effect", "mill", "salvage", "spell", "priority", "response", "pass", "chainIntro",
                "chainLink", "raidIntro", "defense", "impact", "direct", "damage", "heal", "destroy",
                "resource", "gallery", "fieldNegation",
            }, profile.Properties().Select(clip => clip.Name));
            foreach (var clip in profile.Properties())
            {
                Assert.That((float)clip.Value["stateCommitMs"], Is.InRange(0, (float)clip.Value["durationMs"]));
            }
        }
    }
}
