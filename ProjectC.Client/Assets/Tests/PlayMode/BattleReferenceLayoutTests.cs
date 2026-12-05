#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectC.Client;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectC.Tests
{
    public sealed class BattleReferenceLayoutTests
    {
        private const string PrefabPath = "Assets/Prefabs/Battle/BattleScreen.prefab";

        [Test]
        public void FiveCardFanAndFieldEndpointsUseAuthoredCoordinates()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var layouts = prefab.GetComponentsInChildren<CardTableLayout>(true);
            var hand = layouts.Single(layout => layout.name == "YourHandImage");
            Assert.That(hand.CardSize, Is.EqualTo(new Vector2(190, 234)));
            hand.GetSlot(0, 5, out Vector2 left, out Quaternion rotation);
            hand.GetSlot(2, 5, out Vector2 center, out _);
            hand.GetSlot(4, 5, out Vector2 right, out _);
            Assert.That(center, Is.EqualTo(Vector2.zero));
            Assert.That(left.x, Is.EqualTo(-1650 * Mathf.Sin(11.6f * Mathf.Deg2Rad)).Within(.01f));
            Assert.That(right.x, Is.EqualTo(-left.x).Within(.01f));
            Assert.That(left.y, Is.EqualTo(right.y).Within(.01f));
            Assert.That(rotation.eulerAngles.z, Is.EqualTo(11.6f).Within(.01f));

            foreach (var (name, y, firstCenter, lastCenter) in new[]
            {
                ("OwnFieldImage", 632.1f, 521.85f, 1361.85f),
                ("OpponentFieldImage", 331.2f, 528.85f, 1352.10f),
            })
            {
                var field = layouts.Single(layout => layout.name == name);
                Assert.That(field.CardSize, Is.EqualTo(new Vector2(168, 198)));
                field.GetSlot(0, 5, out Vector2 first, out _);
                field.GetSlot(4, 5, out Vector2 last, out _);
                Assert.That(first.x + 942, Is.EqualTo(firstCenter).Within(.05f), name);
                Assert.That(last.x + 942, Is.EqualTo(lastCenter).Within(.05f), name);
                Assert.That(((RectTransform)field.transform).anchoredPosition.y + first.y,
                    Is.EqualTo(-y).Within(.05f), name);
            }
        }

        [UnityTest]
        public IEnumerator TurnInkFitsSeparateBoxThroughThreeDigits()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var root = Object.Instantiate(prefab);
            try
            {
                var presenter = root.GetComponent<BattlePresenter>();
                presenter.enabled = false;
                var number = presenter.TurnLabel;
                var phase = presenter.PhaseLabel;
                var caption = root.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == "ReferenceTurnCaption");
                Assert.That(number, Is.Not.SameAs(caption));
                yield return null;
                Canvas.ForceUpdateCanvases();
                var numberRect = new Vector3[4];
                var phaseRect = new Vector3[4];
                number.rectTransform.GetWorldCorners(numberRect);
                phase.rectTransform.GetWorldCorners(phaseRect);
                Assert.That(numberRect[2].x, Is.LessThanOrEqualTo(phaseRect[0].x));
                foreach (int value in new[] { 1, 5, 9, 10, 99, 100 })
                {
                    number.text = value.ToString();
                    number.ForceMeshUpdate();
                    Assert.That(number.isTextOverflowing, Is.False, value.ToString());
                    Assert.That(number.textInfo.characterInfo.Take(number.text.Length).Count(c => c.isVisible),
                        Is.EqualTo(number.text.Length), value.ToString());

                    var used = number.textInfo.meshInfo.Take(number.textInfo.materialCount)
                        .SelectMany(mesh => mesh.vertices.Take(mesh.vertexCount)).ToArray();
                    Assert.That(used.Length, Is.GreaterThan(0));
                    Assert.That((used.Min(vertex => vertex.x) + used.Max(vertex => vertex.x)) / 2,
                        Is.EqualTo(number.rectTransform.rect.center.x).Within(2f));
                }
            }
            finally
            {
                Object.Destroy(root);
            }
        }
    }
}
#endif
