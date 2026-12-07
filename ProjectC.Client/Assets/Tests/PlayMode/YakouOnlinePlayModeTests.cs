#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ProjectC.Client;
using Game.Utils;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectC.Tests
{
    public sealed class YakouOnlinePlayModeTests
    {
        private const float TimeoutSeconds = 15f;
        private Process _server;
        private GameObject _first;
        private GameObject _second;
        private GameObject _battle;
        private GameObject _opponentBattle;
        private string _fixtureDirectory;
        private string _originalLanguage;

        [SetUp]
        public void UseKoreanForGameplay()
        {
            var localization = CardPresentation.Library.Localization;
            _originalLanguage = localization.Language;
            localization.Language = "korean";
        }

        [Test]
        public void AllYakouCardSpritesAreImportedAndGameCoreSpritesRemainAvailable()
        {
            var imageObject = new GameObject("Card art resource check", typeof(Image));
            try
            {
                var artwork = imageObject.GetComponent<Image>();
                var definitions = CardLibrary.LoadYakouResources().Cards.ToArray();
                Assert.AreEqual(55, definitions.Length);
                foreach (var definition in definitions)
                {
                    var sprite = Resources.Load<Sprite>("YakouCardSprite/CardSprite_" + definition.Id);
                    Assert.IsNotNull(sprite, "Yakou sprite " + definition.Id);
                    CardArtProvider.ApplyYakou(artwork, definition.Id);
                    Assert.AreSame(sprite, artwork.sprite, "Yakou art path " + definition.Id);
                }
                var gameCore = Resources.Load<Sprite>("CardSprite/CardSprite_1001");
                Assert.IsNotNull(gameCore);
                CardArtProvider.Apply(artwork, 1001);
                Assert.AreSame(gameCore, artwork.sprite);
                var cardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleCard.prefab");
                Assert.IsNotNull(cardPrefab);
                var gameCoreObject = Object.Instantiate(cardPrefab);
                try
                {
                    var widget = gameCoreObject.GetComponent<CardWidget>();
                    Assert.IsNotNull(widget);
                    widget.Bind(new CardView { Id = 1, DefinitionId = 1001, Attack = 2, Hp = 3, MaxHp = 3 },
                        false, false, false, true);
                    Assert.AreSame(gameCore, widget.ArtworkImage.sprite);
                }
                finally
                {
                    Object.DestroyImmediate(gameCoreObject);
                }
            }
            finally
            {
                Object.DestroyImmediate(imageObject);
            }
        }

        [UnityTest]
        public IEnumerator ExistingGameCoreArtworkRendersInBattleScene()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/BattleScene.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/BattleScene.unity");
            Assert.IsTrue(scene.IsValid());
            var screen = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<BattlePresenter>(true)).FirstOrDefault();
            Assert.IsNotNull(screen);
            Assert.IsNull(screen.GetComponent<YakouBattlePresenter>());
            var client = screen.Client;
            client.ApplyMessage("{\"Type\":\"MatchCreated\",\"ProtocolVersion\":2,\"MatchId\":\"art-regression\",\"PlayerId\":1,\"GameNumber\":1}");
            var card = new CardView { Id = 1, DefinitionId = 1001, Attack = 2, Hp = 3, MaxHp = 3 };
            client.ApplyMessage(JsonUtility.ToJson(new SnapshotMessage
            {
                Type = "StateSnapshot", ProtocolVersion = 2, MatchId = "art-regression", GameNumber = 1,
                SequenceNumber = 1,
                Payload = new StateView
                {
                    Started = true, TurnStarted = true, ActivePlayerId = 1, TurnNumber = 1,
                    FieldLimit = 5, Players = new[]
                    {
                        new PlayerView { PlayerId = 1, Life = 20, HandCount = 1, Hand = new[] { card },
                            Field = new[] { new CardView { Id = 2, DefinitionId = 1001, Attack = 2, Hp = 3, MaxHp = 3 } },
                            Graveyard = Array.Empty<CardView>() },
                        new PlayerView { PlayerId = 2, Life = 20, HandCount = 1,
                            Hand = Array.Empty<CardView>(), Field = Array.Empty<CardView>(),
                            Graveyard = Array.Empty<CardView>() },
                    },
                },
            }));
            yield return null;
            yield return null;
            var gameCoreSprite = Resources.Load<Sprite>("CardSprite/CardSprite_1001");
            Assert.AreSame(gameCoreSprite, screen.Hand.Widgets[0].ArtworkImage.sprite);
            Assert.AreSame(gameCoreSprite, screen.OwnField.Widgets[0].ArtworkImage.sprite);
            Assert.IsTrue(screen.EnemyHand.Widgets[0].Hidden);
            screen.Detail.Show(card);
            Assert.IsTrue(screen.Detail.Bind("ArtworkImage", out AspectFillImage detailArt));
            Assert.AreSame(gameCoreSprite, detailArt.sprite);
            yield return Capture("07-gamecore-authored-battle-scene");
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        [Test]
        public void YakouStatusAndActionsUseTheSelectedLanguage()
        {
            var localization = CardPresentation.Library.Localization;
            string original = localization.Language;
            try
            {
                foreach (string language in new[] { "korean", "english", "japanese" })
                {
                    localization.Language = language;
                    var yakou = CardPresentation.YakouLibrary.Localization;
                    string phase = YakouUiText.Phase("RaidResponse");
                    string method = YakouUiText.Method("Normal");
                    string button = YakouUiText.Get("ui.yakou.action.summon", method);
                    string status = YakouUiText.Get("ui.yakou.hud.status", phase,
                        YakouUiText.Player(1, 1), YakouUiText.Player(2, 1), 2, 3);
                    string rejection = YakouUiText.Error("DuplicateRequestId");
                    Assert.AreEqual(yakou.GetText("ui.yakou.phase.raid_response"), phase);
                    StringAssert.Contains(method, button);
                    StringAssert.Contains(phase, status);
                    Assert.AreNotEqual("DuplicateRequestId", rejection);
                    Assert.AreNotEqual("소환: Normal", button);
                    Assert.IsFalse(status.Contains("RaidResponse"));
                    Assert.IsFalse(status.Contains("PlayerId"));
                    Assert.IsFalse(rejection.Contains("DuplicateRequestId"));
                }
            }
            finally
            {
                localization.Language = original;
            }
        }

        [TearDown]
        public void Cleanup()
        {
            CardPresentation.Library.Localization.Language = _originalLanguage;
            if (_battle != null)
            {
                Object.DestroyImmediate(_battle);
            }
            if (_opponentBattle != null)
            {
                Object.DestroyImmediate(_opponentBattle);
            }
            if (_first != null)
            {
                Object.DestroyImmediate(_first);
            }
            if (_second != null)
            {
                Object.DestroyImmediate(_second);
            }
            if (_server != null)
            {
                if (!_server.HasExited)
                {
                    _server.Kill();
                }
                _server.Dispose();
                _server = null;
            }
            if (_fixtureDirectory != null && Directory.Exists(_fixtureDirectory))
            {
                Directory.Delete(_fixtureDirectory, true);
            }
        }

        [UnityTest]
        public IEnumerator DifferentAlphaDecksRenderOnlyTheirOwnCards()
        {
            string executable = null;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; ++i)
            {
                if (args[i] == "-projectcServerPath")
                {
                    executable = args[i + 1];
                }
            }
            Assert.IsTrue(File.Exists(executable), "Pass -projectcServerPath");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            string data = Path.GetFullPath(Path.Combine(Application.dataPath, "../../ProjectC.Server/Data"));
            _server = Process.Start(new ProcessStartInfo(executable,
                "--port " + port + " --yakou-prototype on --data \"" + data + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            });
            var startup = _server.StandardOutput.ReadLineAsync();
            yield return Until(() => startup.IsCompleted);
            StringAssert.Contains("listening", startup.Result);
            _first = new GameObject("Alpha raid client", typeof(MultiplayerDebugScreen));
            var app = _first.AddComponent<ClientApp>();
            typeof(ClientApp).GetProperty("Environment").GetSetMethod(true)
                .Invoke(app, new object[] { ServerEnvironment.Local });
            app.enabled = false;
            _second = new GameObject("Alpha guard client", typeof(MultiplayerDebugScreen));
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            string address = "ws://127.0.0.1:" + port;
            a.ConnectTo(address);
            b.ConnectTo(address);
            yield return Until(() => a.ConnectionReady && b.ConnectionReady);
            a.Yakou.Create("YakouAlphaRaid");
            yield return Until(() => a.Yakou.State != null);
            b.Yakou.Join(a.Yakou.MatchId, "YakouAlphaGuard");
            yield return Until(() => b.Yakou.State != null);
            Assert.AreEqual("YakouAlphaRaid", a.Yakou.SelectedDeckId);
            Assert.AreEqual("YakouAlphaGuard", b.Yakou.SelectedDeckId);
            Assert.AreEqual(5, ((JArray)a.Yakou.State["Players"][0]["Hand"]).Count);
            Assert.AreEqual(0, ((JArray)a.Yakou.State["Players"][1]["Hand"]).Count);
            Assert.AreEqual(0, ((JArray)b.Yakou.State["Players"][0]["Hand"]).Count);
            Assert.AreEqual(5, ((JArray)b.Yakou.State["Players"][1]["Hand"]).Count);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleScreen.prefab");
            Assert.IsNotNull(prefab);
            _battle = Object.Instantiate(prefab);
            yield return null;
            Assert.IsTrue(_battle.GetComponent<YakouBattlePresenter>().Bind("YourHandImage", out CardZoneView raidHand));
            Assert.IsTrue(_battle.GetComponent<YakouBattlePresenter>().Bind("OpponentHandImage", out CardZoneView raidHidden));
            Assert.IsTrue(raidHand.Widgets.All(widget => widget.ArtworkImage.sprite ==
                Resources.Load<Sprite>("YakouCardSprite/CardSprite_" + widget.Card.DefinitionId)));
            Assert.IsTrue(raidHidden.Widgets.All(widget => widget.Hidden && widget.Card == null));
            raidHand.Widgets[0].OnPointerClick(null);
            yield return Capture("08-alpha-raid-hand-inspector");
            typeof(ClientApp).GetProperty("Network").GetSetMethod(true).Invoke(app, new object[] { b });
            _battle.SetActive(false);
            _opponentBattle = Object.Instantiate(prefab);
            yield return null;
            Assert.IsTrue(_opponentBattle.GetComponent<YakouBattlePresenter>().Bind("YourHandImage", out CardZoneView guardHand));
            Assert.IsTrue(_opponentBattle.GetComponent<YakouBattlePresenter>().Bind("OpponentHandImage", out CardZoneView guardHidden));
            Assert.IsTrue(guardHand.Widgets.All(widget => widget.ArtworkImage.sprite ==
                Resources.Load<Sprite>("YakouCardSprite/CardSprite_" + widget.Card.DefinitionId)));
            Assert.IsTrue(guardHidden.Widgets.All(widget => widget.Hidden && widget.Card == null));
            guardHand.Widgets[0].OnPointerClick(null);
            yield return Capture("09-alpha-guard-hand-inspector");
        }

        [UnityTest]
        public IEnumerator Alpha02LocalServerShowsTwoPrivateBattleScreens()
        {
            string executable = null;
            var args = Environment.GetCommandLineArgs();
            for (int index = 0; index + 1 < args.Length; ++index)
            {
                if (args[index] == "-projectcServerPath")
                {
                    executable = args[index + 1];
                }
            }
            Assert.IsTrue(File.Exists(executable), "Pass -projectcServerPath");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            string data = Path.GetFullPath(Path.Combine(Application.dataPath, "../../ProjectC.Server/Data"));
            _server = Process.Start(new ProcessStartInfo(executable,
                "--port " + port + " --yakou-prototype on --alpha02 on --data \"" + data + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            });
            var startup = _server.StandardOutput.ReadLineAsync();
            yield return Until(() => startup.IsCompleted);
            StringAssert.Contains("listening", startup.Result);
            _first = new GameObject("Alpha 02 first client", typeof(MultiplayerDebugScreen));
            var app = _first.AddComponent<ClientApp>();
            typeof(ClientApp).GetProperty("Environment").GetSetMethod(true)
                .Invoke(app, new object[] { ServerEnvironment.Local });
            app.enabled = false;
            _second = new GameObject("Alpha 02 second client", typeof(MultiplayerDebugScreen));
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            string address = "ws://127.0.0.1:" + port;
            a.ConnectTo(address);
            b.ConnectTo(address);
            yield return Until(() => a.ConnectionReady && b.ConnectionReady);
            Assert.AreEqual("projectc-alpha02-v1", a.YakouCatalogVersion);
            Assert.AreEqual(a.YakouCatalogVersion, b.YakouCatalogVersion);
            // Keep the shuffled opening hand guaranteed to have a normal summon.
            int[] repeatableDeck = { 5101, 5102, 5103, 5104, 5109, 5201, 5202, 5203, 5207, 5113 };
            a.Yakou.CreatePersonal(repeatableDeck.SelectMany(id => Enumerable.Repeat(id, 3)).ToArray());
            yield return Until(() => a.Yakou.State != null);
            b.Yakou.Join(a.Yakou.MatchId, "Alpha02BloodOni");
            yield return Until(() => b.Yakou.State != null);
            Assert.AreEqual("projectc-alpha02-v1", (string)a.Yakou.State["CatalogVersion"]);
            Assert.AreEqual("projectc-alpha02-v1", (string)b.Yakou.State["CatalogVersion"]);
            Assert.IsNotNull(a.Yakou.State["Players"][0]["Resources"]["Spirit"]);
            Assert.IsNotNull(b.Yakou.State["Players"][1]["Resources"]["Blood"]);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleScreen.prefab");
            _battle = Object.Instantiate(prefab);
            yield return null;
            Assert.IsTrue(_battle.GetComponent<YakouBattlePresenter>().Bind("OpponentHandImage", out CardZoneView enemyHand));
            Assert.IsTrue(enemyHand.Widgets.All(widget => widget.Hidden && widget.Card == null));
            AssertLegacyResourcesHidden(_battle);
            yield return Capture("alpha02-local-first-screen");
            typeof(ClientApp).GetProperty("Network").GetSetMethod(true).Invoke(app, new object[] { b });
            _battle.SetActive(false);
            _opponentBattle = Object.Instantiate(prefab);
            yield return null;
            Assert.IsTrue(_opponentBattle.GetComponent<YakouBattlePresenter>().Bind("OpponentHandImage", out enemyHand));
            Assert.IsTrue(enemyHand.Widgets.All(widget => widget.Hidden && widget.Card == null));
            yield return Capture("alpha02-local-second-screen");
            typeof(ClientApp).GetProperty("Network").GetSetMethod(true).Invoke(app, new object[] { a });
            _opponentBattle.SetActive(false);
            _battle.SetActive(true);
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            var normal = ((JArray)a.Yakou.State["Players"][0]["SummonChoices"])
                .FirstOrDefault(choice => (string)choice["Method"] == "Normal" &&
                    (int)choice["RequiredCount"] == 0);
            Assert.IsNotNull(normal, "Alpha 02 opening hand needs a server-authorized normal summon");
            int summonedId = (int)normal["CardId"];
            Assert.IsTrue(_battle.GetComponent<YakouBattlePresenter>().Bind("YourHandImage", out CardZoneView ownHand));
            ownHand.Widgets.First(widget => widget.Card?.Id == summonedId).OnPointerClick(null);
            ActionButton(YakouUiText.Get("ui.yakou.action.summon", YakouUiText.Method("Normal"))).onClick.Invoke();
            int summonSlot = (int)normal["AvailableSlots"][0];
            Assert.IsTrue(_battle.GetComponent<YakouBattlePresenter>().Bind(
                "YakouFieldSlot" + (summonSlot + 1), out Button slotButton));
            Assert.IsTrue(slotButton.gameObject.activeInHierarchy);
            var alphaPresenter = _battle.GetComponent<YakouBattlePresenter>();
            Assert.IsTrue(alphaPresenter.Bind("CardInspectorImage", out CardDetailView dock));
            if (!Application.isBatchMode && !string.IsNullOrEmpty(
                Environment.GetEnvironmentVariable("PROJECTC_YAKOU_CAPTURE_DIR")))
            {
                foreach (var size in new[] { new Vector2Int(1280, 768), new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
                {
                    BattlefieldScenePlayModeTests.SetResolution(size.x, size.y);
                    yield return null;
                    yield return null;
                    Assert.AreEqual(size.x, Screen.width);
                    Assert.AreEqual(size.y, Screen.height);
                    AssertSlotClearance(alphaPresenter, dock);
                    yield return Capture($"alpha02-field-slot-choice-{size.x}x{size.y}");
                }
            }
            AssertSlotClearance(alphaPresenter, dock);
            slotButton.onClick.Invoke();
            yield return Until(() => !a.Yakou.Busy &&
                (int?)a.Yakou.State["Players"][0]["FieldSlots"][summonSlot]?["Id"] == summonedId);
            Assert.IsTrue(_battle.GetComponent<YakouBattlePresenter>().Bind("OwnFieldImage", out CardZoneView alphaField));
            var summoned = alphaField.Widgets.Single(widget => widget.Card?.Id == summonedId);
            var effects = _battle.GetComponent<BattlePresenter>().Effects;
            yield return Until(() => effects.ActiveSummons == 1);
            Assert.IsTrue(effects.Bind("DragVisualRootImage", out RectTransform motionLayer));
            var flight = motionLayer.GetComponentsInChildren<CardWidget>().First(widget => widget.Card?.Id == summonedId);
            Assert.Greater(Vector3.Distance(flight.WorldCenter, summoned.WorldCenter), 0.01f);
            Assert.AreEqual(0, summoned.GetComponent<CanvasGroup>().alpha);
            Assert.IsFalse(flight.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.IsNull(motionLayer.GetComponentInChildren<YakouSummonBurst>());
            float previousDistance = float.PositiveInfinity;
            alphaField.Layout.GetSlot(summonSlot, 5, out Vector2 slotPoint, out _);
            Vector3 landing = alphaField.Content.TransformPoint(alphaField.Content.rect.center + slotPoint);
            bool sawImpact = false;
            var ownership = CheckMotionCardOwnership(_battle, motionLayer, visible =>
            {
                var burst = motionLayer.GetComponentInChildren<YakouSummonBurst>();
                var traveling = visible.SingleOrDefault(card => card.transform.parent == motionLayer && card.Card.Id == summonedId);
                if (traveling != null)
                {
                    Assert.IsNull(burst, "The energy starts only after the incoming card is released.");
                    Assert.AreEqual(1, traveling.GetComponent<CanvasGroup>().alpha);
                    float distance = Vector2.Distance(motionLayer.InverseTransformPoint(traveling.transform.position),
                        motionLayer.InverseTransformPoint(landing));
                    Assert.LessOrEqual(distance, previousDistance + .5f);
                    previousDistance = distance;
                }
                if (burst != null)
                {
                    sawImpact = true;
                    Assert.AreEqual(1, summoned.GetComponent<CanvasGroup>().alpha);
                    Assert.IsTrue(burst.Bind("Front", out RawImage front));
                    Assert.Less(Vector2.Distance(motionLayer.InverseTransformPoint(front.transform.position),
                        motionLayer.InverseTransformPoint(summoned.transform.position)), 12f);
                    Assert.IsFalse(front.raycastTarget);
                }
            });
            yield return RecordMotionFrames("normal-summon-hdr", 1.13f, ownership);
            Assert.IsTrue(sawImpact);
            yield return Until(() => effects.ActiveSummons == 0);
            Assert.AreEqual(1, summoned.GetComponent<CanvasGroup>().alpha);
            Assert.IsEmpty(motionLayer.GetComponentsInChildren<CardWidget>());
            AssertLegacyResourcesHidden(_battle);
            yield return Capture("alpha02-local-summoned-field");
            if (!Application.isBatchMode && !string.IsNullOrEmpty(
                Environment.GetEnvironmentVariable("PROJECTC_YAKOU_CAPTURE_DIR")))
            {
                var methods = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var cutIn = typeof(BattleEffectsView).GetMethod("CutIn", methods);
                foreach (var (language, locale) in new[] { ("korean", "KO"), ("japanese", "JA"), ("english", "EN") })
                {
                    CardPresentation.Library.Localization.Language = language;
                    foreach (bool own in new[] { true, false })
                    {
                        effects.StartCoroutine((IEnumerator)cutIn.Invoke(effects,
                            new object[] { own ? "your_turn" : "enemy_turn", own, "turn" }));
                        yield return Until(() => effects.GetComponentInChildren<YakouSlimTurnView>() != null);
                        var slim = effects.GetComponentInChildren<YakouSlimTurnView>();
                        Assert.IsTrue(slim.Bind("SlimTitle", out TMP_Text title));
                        Assert.AreEqual(language == "english" ? own ? "YOUR TURN" : "ENEMY TURN"
                            : BattleText.Get(own ? "ui_battle_your_turn" : "ui_battle_opponent_turn"), title.text);
                        yield return RecordMotionFrames($"slim-{locale}-{(own ? "own" : "enemy")}", 1.06f);
                        yield return Until(() => !slim.gameObject.activeSelf);
                    }
                }
                yield return CaptureBattleBTypography();
            }

        }

        private IEnumerator CaptureBattleBTypography()
        {
            var screen = _battle.GetComponent<BattlePresenter>();
            var presenter = _battle.GetComponent<YakouBattlePresenter>();
            var locales = new[]
            {
                (Language: "korean", Id: "KO", Title: "음양료의 명령을 따르는 아주 긴 이름의 감찰관"),
                (Language: "japanese", Id: "JA", Title: "陰陽寮の命を受けた長いカード名の監察官"),
                (Language: "english", Id: "EN", Title: "Chief Inspector of the Court of Onmyou"),
            };
            int[] definitions = { 5103, 5101, 3010, 5102, 3003 };
            CardView FixtureCard(int index, int offset) => new CardView
            {
                Id = offset + index,
                Yakou = true,
                DefinitionId = definitions[index % definitions.Length],
                CardType = 0,
                Attack = index == 0 ? 100 : index,
                Hp = index == 1 ? 99 : index + 2,
                YakouCountdown = index == 2 ? 10 : index + 1,
            };
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var arrange = typeof(YakouBattlePresenter).GetMethod("ArrangeField", flags);
            var occupied = new JArray(0, 1, 2, 3, 4);
            foreach (var (language, locale, title) in locales)
            {
                CardPresentation.Library.Localization.Language = language;
                screen.OwnField.Render(Enumerable.Range(0, 5).Select(i => FixtureCard(i, 2100)).ToArray(),
                    0, false, 0, false, null, null, null);
                screen.EnemyField.Render(Enumerable.Range(0, 5).Select(i => FixtureCard(i, 2200)).ToArray(),
                    0, false, 0, false, null, null, null);
                arrange.Invoke(presenter, new object[] { screen.OwnField, occupied, "own" });
                arrange.Invoke(presenter, new object[] { screen.EnemyField, occupied, "enemy" });
                screen.Hand.Render(Enumerable.Range(0, 5).Select(i => FixtureCard(i, 2300)).ToArray(),
                    0, false, 0, false, null, null, null);
                screen.EnemyHand.Render(null, 5, true, 0, false, null, null, null);
                foreach (var zone in new[] { screen.OwnField, screen.EnemyField, screen.Hand, screen.EnemyHand })
                {
                    zone.Layout.Snap();
                }
                screen.OwnPlayer.Render(new PlayerView { Life = 100 }, true, true);
                screen.EnemyPlayer.Render(new PlayerView { Life = 99 }, false, false);
                screen.OwnPlayer.RenderResources(JObject.Parse("{\"Ki\":{\"Current\":100},\"Spirit\":{\"Current\":99}}"));
                screen.EnemyPlayer.RenderResources(JObject.Parse("{\"Ki\":{\"Current\":99},\"Blood\":{\"Current\":100}}"));
                screen.TurnLabel.text = "100";
                if (presenter.Bind("ReferencePriorityOwner", out TMP_Text priority))
                {
                    priority.GetComponentInParent<BattleReferenceHud>()?.Render(1, 1, 1, 5, 5);
                }
                if (presenter.Bind("OwnDeckCountText", out TMP_Text deck))
                {
                    deck.text = "100";
                }
                screen.Detail.Show(FixtureCard(0, 2400));
                screen.Detail.Title.text = title;
                yield return null;
                if (locale == "JA")
                {
                    Assert.AreEqual("メイン", YakouUiText.Phase("Main"));
                    yield return Until(() => screen.PhaseLabel.text == "メイン");
                }
                Assert.AreEqual(5, screen.OwnField.Widgets.Count);
                Assert.AreEqual(5, screen.EnemyField.Widgets.Count);
                Assert.AreEqual("Bowlby One SC", screen.OwnPlayer.Life.font.faceInfo.familyName);
                Assert.AreEqual(locale == "KO" ? "Black Han Sans" : locale == "JA" ? "M PLUS 1p" : "Bowlby One SC",
                    screen.Detail.Title.font.faceInfo.familyName);
                var lifeLabel = screen.OwnPlayer.Life;
                string originalLife = lifeLabel.text;
                lifeLabel.text = "8";
                lifeLabel.ForceMeshUpdate();
                float oneDigitHeight = lifeLabel.mesh.bounds.size.y;
                lifeLabel.text = "88";
                lifeLabel.ForceMeshUpdate();
                Assert.AreEqual(oneDigitHeight, lifeLabel.mesh.bounds.size.y, .05f);
                lifeLabel.text = "888";
                lifeLabel.ForceMeshUpdate();
                Assert.LessOrEqual(lifeLabel.mesh.bounds.size.y, oneDigitHeight);
                Assert.LessOrEqual(lifeLabel.mesh.bounds.size.x, lifeLabel.rectTransform.rect.width);
                lifeLabel.text = originalLife;
                foreach (var label in new[] { screen.TurnLabel, screen.OwnPlayer.Life, screen.Detail.Title })
                {
                    label.ForceMeshUpdate();
                    Assert.IsFalse(label.isTextTruncated, label.name + " must show its full value in " + locale);
                    float width = label.TryGetComponent<BattleGlyphCenter>(out _)
                        ? label.mesh.bounds.size.x : label.textBounds.size.x;
                    Assert.LessOrEqual(width, label.rectTransform.rect.width + 1,
                        label.name + " must fit its authored box in " + locale);
                }
                yield return RecordMotionFrames("battle-b-" + locale, .67f);
            }
        }

        private IEnumerator StartMotionFixture(int[] opening, int turnDuration = 180, int bellMillCount = 2)
        {
            var args = Environment.GetCommandLineArgs();
            int serverIndex = Array.IndexOf(args, "-projectcServerPath");
            Assert.That(serverIndex, Is.InRange(0, args.Length - 2), "Pass -projectcServerPath");
            Assert.IsTrue(File.Exists(args[serverIndex + 1]));
            string sourceData = Path.GetFullPath(Path.Combine(Application.dataPath, "../../ProjectC.Server/Data"));
            _fixtureDirectory = Path.Combine(Application.temporaryCachePath, "YakouMotion-" + Guid.NewGuid().ToString("N"));
            foreach (string source in Directory.GetFiles(sourceData, "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(_fixtureDirectory, Path.GetRelativePath(sourceData, source));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination);
            }

            string deckPath = Path.Combine(_fixtureDirectory, "YakouPrototype", "Decks.json");
            var decks = JObject.Parse(File.ReadAllText(deckPath));
            var cards = (JArray)decks["Decks"][0]["Cards"];
            for (int i = 0; i < opening.Length; ++i)
            {
                cards[i] = opening[i];
            }
            File.WriteAllText(deckPath, decks.ToString());
            if (bellMillCount != 2)
            {
                string catalogPath = Path.Combine(_fixtureDirectory, "YakouPrototype", "Cards.json");
                var catalog = JObject.Parse(File.ReadAllText(catalogPath));
                var bell = catalog["Cards"].Single(card => (int)card["Id"] == 2009);
                bell["Effects"][0]["Actions"][0]["Count"] = bellMillCount;
                File.WriteAllText(catalogPath, catalog.ToString());
            }
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            _server = Process.Start(new ProcessStartInfo(args[serverIndex + 1],
                "--port " + port + " --yakou-prototype on --turn-duration " + turnDuration + " --data \"" + _fixtureDirectory + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            });
            var startup = _server.StandardOutput.ReadLineAsync();
            yield return Until(() => startup.IsCompleted);
            StringAssert.Contains("listening", startup.Result);
            _first = new GameObject("Motion first client", typeof(MultiplayerDebugScreen));
            var app = _first.AddComponent<ClientApp>();
            typeof(ClientApp).GetProperty("Environment").GetSetMethod(true)
                .Invoke(app, new object[] { ServerEnvironment.Local });
            app.enabled = false;
            _second = new GameObject("Motion second client", typeof(MultiplayerDebugScreen));
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            a.ConnectTo("ws://127.0.0.1:" + port);
            b.ConnectTo("ws://127.0.0.1:" + port);
            yield return Until(() => a.ConnectionReady && b.ConnectionReady);
            a.Yakou.Create();
            yield return Until(() => a.Yakou.State != null);
            b.Yakou.Join(a.Yakou.MatchId);
            yield return Until(() => b.Yakou.State != null && b.Yakou.Sequence == a.Yakou.Sequence);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleScreen.prefab");
            _battle = Object.Instantiate(prefab);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ThreeLiveSpellLinksResolveInOrderAndResyncCancelsMotion()
        {
            yield return StartMotionFixture(new[] { 2009, 3020, 2001, 2002, 3001 });
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            var batches = ObserveMotionBatches(a);
            var presenter = _battle.GetComponent<YakouBattlePresenter>();
            var screen = _battle.GetComponent<BattlePresenter>();
            var chain = _battle.GetComponentInChildren<YakouChainResolutionView>(true);
            int Find(MultiplayerDebugScreen client, int card) => (int)client.Yakou.State["Players"][client.Yakou.Seat - 1]
                ["Hand"].First(item => (int)item["DefinitionId"] == card)["Id"];
            IEnumerator Command(MultiplayerDebugScreen client, JObject command)
            {
                yield return Send(client, command);
                yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            }

            yield return Command(a, new JObject { ["Type"] = "StartTurn" });
            int spell = Find(a, 2009);
            int first = Find(b, 3020);
            int last = Find(a, 3020);
            yield return Command(a, new JObject { ["Type"] = "BeginSpellResponse", ["CardId"] = spell });
            yield return Command(b, new JObject { ["Type"] = "RespondWithNegation", ["CardId"] = first,
                ["Costs"] = new JArray(Find(b, 2001), Find(b, 2002)) });
            yield return Command(a, new JObject { ["Type"] = "RespondWithNegation", ["CardId"] = last,
                ["Costs"] = new JArray(Find(a, 2001), Find(a, 2002)) });
            Assert.AreEqual(3, ((JArray)a.Yakou.State["ResponseStack"]).Count);
            yield return Command(b, new JObject { ["Type"] = "PassSpellResponse" });
            Assert.IsTrue(screen.EndTurn.interactable, "Queued animation must leave the priority holder's pass available.");
            yield return RecordMotionFrames("live-priority-response", 2f);
            yield return Command(a, new JObject { ["Type"] = "PassSpellResponse" });
            var resolved = (JArray)a.Yakou.State["ChainResolution"];
            CollectionAssert.AreEqual(new[] { last, first, spell }, resolved.Select(link => (int)link["Card"]["Id"]));
            CollectionAssert.AreEqual(new[] { "Resolved", "Negated", "Resolved" },
                resolved.Select(link => (string)link["Result"]));
            var orderedEvents = batches[a.Yakou.Sequence].Where(entry => (string)entry["Type"] == "ChainStep").ToArray();
            CollectionAssert.AreEqual(new[] { last, first, spell }, orderedEvents.Select(entry => (int)entry["SourceInstance"]));
            Assert.AreEqual(first, (int)orderedEvents[0]["NegatedTarget"]);
            Assert.IsNull(orderedEvents[1]["NegatedTarget"]);
            Assert.IsTrue(screen.Effects.Bind("DragVisualRootImage", out RectTransform flights));
            yield return Until(() => chain.gameObject.activeInHierarchy);
            Assert.IsFalse(chain.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.AreEqual(3, chain.GetComponentsInChildren<YakouChainMotionRow>().Length);
            yield return Until(() => flights.Find("YakouFieldNegation(Clone)") != null);
            var fieldNegation = flights.Find("YakouFieldNegation(Clone)");
            Assert.AreEqual(0, fieldNegation.GetComponentsInChildren<CardWidget>().Length,
                "Public spell tiles are presentation only and never own field cards.");
            Assert.That(fieldNegation.GetComponentsInChildren<AspectFillImage>().All(image => image.sprite != null));
            Assert.That(fieldNegation.GetComponentsInChildren<CanvasGroup>().All(group => !group.blocksRaycasts));
            Assert.IsTrue(_battle.Bind("CardInspectorImage", out CardDetailView detail) && detail.isActiveAndEnabled);
            Assert.IsNotEmpty(detail.Rules.text);
            Assert.IsFalse(detail.Bind("InspectorEffectContext", out TMP_Text _));
            Assert.IsTrue(_battle.Bind("OwnDeckCountText", out TMP_Text deckCounter));
            Assert.IsTrue(_battle.Bind("OwnGraveCountText", out TMP_Text graveCounter));
            var mill = batches[a.Yakou.Sequence].Where(item => (string)item["Type"] == "Mill").ToArray();
            Assert.AreEqual(2, mill.Length);
            var lastCounts = new List<(int Deck, int Grave)>();
            yield return RecordMotionFrames("live-three-link-chain", 3.6f, () =>
            {
                var pair = (int.Parse(deckCounter.text), int.Parse(graveCounter.text));
                if (graveCounter.transform.localScale.x > 1.005f &&
                    (lastCounts.Count == 0 || lastCounts[^1] != pair))
                {
                    lastCounts.Add(pair);
                }
                if (graveCounter.transform.localScale.x > 1.005f)
                {
                    var resolving = chain.GetComponentsInChildren<YakouChainMotionRow>()
                        .Single(row => row.Bind("ChainNumber", out TMP_Text number) && number.text == "1");
                    Assert.IsTrue(resolving.Bind("StatusText", out TMP_Text status));
                    Assert.AreEqual("해결 중", status.text);
                    Assert.AreEqual(CardPresentation.Name(new CardView { DefinitionId = 2009, Yakou = true }), detail.Title.text);
                    Assert.IsEmpty(flights.GetComponentsInChildren<CardWidget>());
                }
            });
            CollectionAssert.AreEqual(mill.Select(item => ((int)item["DeckCount"], (int)item["GraveCount"])), lastCounts);
            yield return Until(() => fieldNegation == null);
            Assert.AreEqual(0, flights.GetComponentsInChildren<YakouFieldFxGraphic>()
                .Count(graphic => graphic.transform.IsChildOf(flights) && graphic.name == "Trace"));

            yield return Command(a, new JObject { ["Type"] = "BeginRaid" });
            var overlay = screen.Effects.GetComponentInChildren<YakouSlimTurnView>(true);
            Assert.IsNotNull(overlay);
            yield return Until(() => overlay.gameObject.activeSelf);
            presenter.SendMessage("Resync");
            Assert.IsFalse(overlay.gameObject.activeSelf);
            Assert.IsFalse(chain.gameObject.activeSelf);
            a.DisconnectNetwork();
            a.ReconnectNetwork();
            yield return Until(() => a.Yakou.Bound && a.Yakou.State != null && a.Yakou.Sequence == b.Yakou.Sequence);
            Assert.That(((JArray)a.Yakou.State["Players"][1]["Hand"]).Count, Is.Zero);
            Assert.IsFalse(overlay.gameObject.activeSelf);
            Assert.IsFalse(chain.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator ServerDevourAndManifestPresentTheConfirmedCards()
        {
            yield return StartMotionFixture(new[] { 2001, 2008, 2004, 2005, 2009 });
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var effects = _battle.GetComponent<BattlePresenter>().Effects;
            var batches = ObserveMotionBatches(a);
            Assert.IsTrue(effects.Bind("DragVisualRootImage", out RectTransform flightRoot));
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            int Find(int definition) => (int)a.Yakou.State["Players"][0]["Hand"]
                .First(card => (int)card["DefinitionId"] == definition)["Id"];
            int material = Find(2001);
            int devourer = Find(2008);
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = material,
                ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = 0 });
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = devourer,
                ["Method"] = "Devour", ["Materials"] = new JArray(material), ["Slot"] = 0 });
            var devour = batches[a.Yakou.Sequence].First(entry => (string)entry["Type"] == "Devour");
            Assert.AreEqual(material, (int)devour["Card"]["Id"]);
            Assert.AreEqual(devourer, (int)a.Yakou.State["Players"][0]["FieldSlots"][0]["Id"]);
            yield return Until(() => flightRoot.GetComponentsInChildren<CardWidget>()
                .Any(card => card.Card?.Id == material && !card.GetComponent<CanvasGroup>().blocksRaycasts
                    && card.Card?.DefinitionId == 2001) && effects.ActiveSummons == 0);
            yield return RecordMotionFrames("live-devour", .95f, CheckMotionCardOwnership(_battle, flightRoot));
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = Find(2004),
                ["Method"] = "Discard", ["Materials"] = new JArray(Find(2005)), ["Slot"] = 1 });
            yield return Send(a, new JObject { ["Type"] = "Manifest", ["CardId"] = devourer, ["DefinitionId"] = 2102 });
            var manifest = batches[a.Yakou.Sequence].First(entry => (string)entry["Type"] == "Manifest");
            Assert.AreEqual(2008, (int)manifest["PreviousCard"]["DefinitionId"]);
            Assert.AreEqual(2102, (int)manifest["Card"]["DefinitionId"]);
            Assert.AreEqual(devourer, (int)a.Yakou.State["Players"][0]["FieldSlots"][0]["Id"]);
            var forms = new List<int>();
            var ownership = CheckMotionCardOwnership(_battle, flightRoot, visible =>
            {
                var card = visible.Single(candidate => candidate.Card.Id == devourer);
                int definition = card.Card.DefinitionId;
                if (forms.Count == 0 || forms[^1] != definition)
                {
                    forms.Add(definition);
                }
            });
            ownership();
            yield return Until(() => effects.GetComponentInChildren<YakouSlimTurnView>() is var banner &&
                banner != null && banner.Bind("SlimTitle", out TMP_Text title) && title.text == "현현");
            yield return RecordMotionFrames("live-manifest", 1.05f, ownership);
            CollectionAssert.AreEqual(new[] { 2008, 2102 }, forms);
            yield return Until(() => !effects.GetComponentInChildren<YakouSlimTurnView>(true).gameObject.activeSelf);
            Assert.IsTrue(_battle.GetComponent<YakouBattlePresenter>().Bind("OwnFieldImage", out CardZoneView field));
            Assert.AreEqual(2102, field.Widgets.Single(widget => widget.Card?.Id == devourer).Card.DefinitionId);
        }

        [UnityTest]
        public IEnumerator ResyncReconnectAndSceneCancellationReleaseLiveCardOwnership()
        {
            yield return StartMotionFixture(new[] { 2006, 3001, 3014, 2009, 2002 });
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            var presenter = _battle.GetComponent<YakouBattlePresenter>();
            var effects = _battle.GetComponent<BattlePresenter>().Effects;
            Assert.IsTrue(effects.Bind("DragVisualRootImage", out RectTransform flights));
            Assert.IsTrue(presenter.Bind("OwnFieldImage", out CardZoneView ownField));
            Assert.IsTrue(presenter.Bind("OpponentFieldImage", out CardZoneView enemyField));

            int InHand(MultiplayerDebugScreen client, int definition) => (int)client.Yakou.State["Players"][client.Yakou.Seat - 1]
                ["Hand"].First(card => (int)card["DefinitionId"] == definition)["Id"];
            IEnumerator Summon(MultiplayerDebugScreen client, int card, int slot) => Send(client, new JObject
            {
                ["Type"] = "Summon", ["CardId"] = card, ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = slot,
            });
            IEnumerator Covered(CardZoneView zone, int card)
            {
                yield return Until(() => flights.GetComponentsInChildren<CardWidget>().Any(widget => widget.Card?.Id == card));
                Assert.AreEqual(0, zone.Widgets.Single(widget => widget.Card?.Id == card).GetComponent<CanvasGroup>().alpha);
            }
            void Restored(CardZoneView zone, int card)
            {
                Assert.IsEmpty(flights.GetComponentsInChildren<CardWidget>());
                Assert.AreEqual(1, zone.Widgets.Single(widget => widget.Card?.Id == card).GetComponent<CanvasGroup>().alpha);
            }

            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            int own = InHand(a, 2006);
            yield return Summon(a, own, 0);
            yield return Covered(ownField, own);
            yield return Until(() => flights.GetComponentInChildren<YakouSummonBurst>() != null);
            var arrivalVfx = flights.GetComponentInChildren<YakouSummonBurst>();
            presenter.SendMessage("Resync");
            Assert.IsFalse(arrivalVfx.isActiveAndEnabled);
            Restored(ownField, own);

            yield return Send(a, new JObject { ["Type"] = "BeginRaid" });
            yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
            yield return Send(b, new JObject { ["Type"] = "StartTurn" });
            int enemy = InHand(b, 2006);
            yield return Summon(b, enemy, 0);
            yield return Covered(enemyField, enemy);
            a.DisconnectNetwork();
            Assert.IsEmpty(flights.GetComponentsInChildren<CardWidget>());
            a.ReconnectNetwork();
            yield return Until(() => a.Yakou.Bound && a.Yakou.State != null && a.Yakou.Sequence == b.Yakou.Sequence);
            Restored(enemyField, enemy);
            Restored(ownField, own);

            yield return Send(b, new JObject { ["Type"] = "BeginRaid" });
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            int next = InHand(a, 3001);
            yield return Summon(a, next, 1);
            yield return Covered(ownField, next);
            _battle.SetActive(false);
            _battle.SetActive(true);
            yield return null;
            Restored(ownField, next);
            Restored(enemyField, enemy);
        }

        [UnityTest]
        public IEnumerator ServerMillingAndSalvageAnimateWithoutDisclosingHiddenCards()
        {
            int[] deckPrefix = { 2002, 2009, 3001, 3014, 2006, 2001, 2003, 2005 };
            yield return StartMotionFixture(deckPrefix);
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            var ownBatches = ObserveMotionBatches(a);
            var opponentBatches = ObserveMotionBatches(b);
            var effects = _battle.GetComponent<BattlePresenter>().Effects;
            Assert.IsTrue(effects.Bind("DragVisualRootImage", out RectTransform flights));
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            var hand = (JArray)a.Yakou.State["Players"][0]["Hand"];
            int firstMilled = 30 - (int)a.Yakou.State["Players"][0]["DeckCount"];
            int bell = (int)hand.First(card => (int)card["DefinitionId"] == 2009)["Id"];
            int collector = (int)hand.First(card => (int)card["DefinitionId"] == 2002)["Id"];
            yield return Send(a, new JObject { ["Type"] = "BeginSpellResponse", ["CardId"] = bell });
            yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
            yield return Send(b, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
            yield return Send(a, new JObject { ["Type"] = "PassSpellResponse" });
            long millSequence = a.Yakou.Sequence;
            yield return Until(() => opponentBatches.ContainsKey(millSequence));
            var mill = ownBatches[millSequence].Where(entry => (string)entry["Type"] == "Mill").ToArray();
            Assert.That(mill.Length, Is.EqualTo(2));
            foreach (var entry in mill)
            {
                Assert.IsNotNull(entry["Card"]);
                Assert.AreEqual("Deck", (string)entry["From"]);
                Assert.AreEqual("Graveyard", (string)entry["To"]);
            }
            Assert.IsTrue(JToken.DeepEquals(ownBatches[millSequence], opponentBatches[millSequence]));
            Assert.IsTrue(_battle.Bind("OwnGraveCountText", out TMP_Text graveLabel));
            yield return Until(() => graveLabel.transform.localScale.x > 1.005f);
            yield return RecordMotionFrames("final-mill", .65f, () =>
                Assert.IsEmpty(flights.GetComponentsInChildren<CardWidget>()));

            var grave = (JArray)a.Yakou.State["Players"][0]["Graveyard"];
            CollectionAssert.AreEqual(deckPrefix.Skip(firstMilled).Take(2), grave.Skip(1).Select(card => (int)card["DefinitionId"]));
            CollectionAssert.AreEqual(grave.Skip(1).Select(card => (int)card["Id"]),
                mill.Select(entry => (int)entry["Card"]["Id"]));
            int recovered = (int)grave[2]["Id"];
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = collector,
                ["Method"] = "Necromancy", ["Materials"] = new JArray((int)grave[1]["Id"]), ["Slot"] = 0 });
            yield return Send(a, new JObject { ["Type"] = "ChooseEffect", ["TargetId"] = recovered });
            long salvageSequence = a.Yakou.Sequence;
            yield return Until(() => opponentBatches.ContainsKey(salvageSequence));
            var ownEvent = ownBatches[salvageSequence].Single(entry => (string)entry["Type"] == "Salvage");
            var enemyEvent = opponentBatches[salvageSequence].Single(entry => (string)entry["Type"] == "Salvage");
            Assert.AreEqual(recovered, (int)ownEvent["Card"]["Id"]);
            Assert.AreEqual("Graveyard", (string)enemyEvent["From"]);
            Assert.AreEqual("Hand", (string)enemyEvent["To"]);
            Assert.IsNull(enemyEvent["Card"]);
            Assert.IsEmpty((JArray)b.Yakou.State["Players"][0]["Hand"]);
            yield return Until(() => flights.GetComponentsInChildren<CardWidget>().Any(card => card.Card?.Id == recovered));
            yield return RecordMotionFrames("final-salvage", .65f);
        }

        [UnityTest]
        public IEnumerator FiveConfirmedMillEventsAndTurnClockUseServerValues()
        {
            yield return StartMotionFixture(new[] { 2009, 2002, 3001, 3014, 2006 }, turnDuration: 4, bellMillCount: 5);
            var first = _first.GetComponent<MultiplayerDebugScreen>();
            var second = _second.GetComponent<MultiplayerDebugScreen>();
            var batches = ObserveMotionBatches(first);
            Assert.IsTrue(_battle.Bind("TimerText", out TMP_Text timer));
            Assert.IsTrue(_battle.Bind("OwnGraveCountText", out TMP_Text grave));
            Assert.IsTrue(_battle.Bind("OwnDeckCountText", out TMP_Text deck));
            float baseline = grave.transform.localScale.x;
            yield return Send(first, new JObject { ["Type"] = "StartTurn" });
            Assert.AreEqual(4000, (int)first.Yakou.State["TurnClock"]["DurationMs"]);
            Assert.AreEqual(1, (int)first.Yakou.State["TurnClock"]["Owner"]);
            yield return Until(() => timer.text == "00:04");
            int bell = (int)first.Yakou.State["Players"][0]["Hand"].First(card => (int)card["DefinitionId"] == 2009)["Id"];
            yield return Send(first, new JObject { ["Type"] = "BeginSpellResponse", ["CardId"] = bell });
            yield return Until(() => second.Yakou.Sequence == first.Yakou.Sequence);
            Assert.AreEqual(2, (int)first.Yakou.State["PriorityPlayerId"]);
            Assert.AreEqual(1, (int)first.Yakou.State["TurnClock"]["Owner"]);
            yield return Send(second, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Until(() => second.Yakou.Sequence == first.Yakou.Sequence);
            yield return Send(first, new JObject { ["Type"] = "PassSpellResponse" });
            var expected = batches[first.Yakou.Sequence].Where(entry => (string)entry["Type"] == "Mill")
                .Select(entry => ((int)entry["DeckCount"], (int)entry["GraveCount"])).ToArray();
            Assert.AreEqual(5, expected.Length);
            var seen = new List<(int, int)>();
            yield return Until(() => grave.transform.localScale.x > baseline + .005f);
            yield return RecordMotionFrames("five-server-mills", 1.08f, () =>
            {
                var step = (int.Parse(deck.text), int.Parse(grave.text));
                if (grave.transform.localScale.x > baseline + .005f && (seen.Count == 0 || seen[^1] != step))
                {
                    seen.Add(step);
                }
            });
            CollectionAssert.AreEqual(expected, seen);
            yield return Until(() => timer.text == "00:00");
            yield return RecordMotionFrames("server-clock-own", .35f);
            yield return Send(first, new JObject { ["Type"] = "BeginRaid" });
            yield return Until(() => second.Yakou.Sequence == first.Yakou.Sequence);
            yield return Send(second, new JObject { ["Type"] = "StartTurn" });
            yield return Until(() => second.Yakou.Sequence == first.Yakou.Sequence);
            Assert.AreEqual(2, (int)first.Yakou.State["TurnClock"]["Owner"]);
            yield return Until(() => timer.text == "00:04");
            yield return RecordMotionFrames("server-clock-enemy", 1.7f);
            first.DisconnectNetwork();
            first.ReconnectNetwork();
            yield return Until(() => first.Yakou.Bound && first.Yakou.State?["TurnClock"] != null);
            Assert.AreEqual(2, (int)first.Yakou.State["TurnClock"]["Owner"]);
            Assert.Less((int)first.Yakou.State["TurnClock"]["RemainingMs"], 4000);
        }

        [UnityTest]
        public IEnumerator ServerFieldTriggerUsesConfirmedSourceTargetAndActualCounterDelta()
        {
            yield return StartMotionFixture(new[] { 2006, 3007, 3001, 2002, 2004 });
            var client = _first.GetComponent<MultiplayerDebugScreen>();
            var batches = ObserveMotionBatches(client);
            yield return Send(client, new JObject { ["Type"] = "StartTurn" });
            var hand = (JArray)client.Yakou.State["Players"][0]["Hand"];
            int Find(int definition) => (int)hand.First(card => (int)card["DefinitionId"] == definition)["Id"];
            int target = Find(2006);
            int source = Find(3007);
            yield return Send(client, new JObject { ["Type"] = "Summon", ["CardId"] = target,
                ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = 0 });
            yield return Send(client, new JObject { ["Type"] = "Summon", ["CardId"] = source,
                ["Method"] = "Discard", ["Materials"] = new JArray(Find(3001)), ["Slot"] = 2 });
            yield return Send(client, new JObject { ["Type"] = "ChooseEffect", ["TargetId"] = target });
            var events = batches[client.Yakou.Sequence];
            var effect = events.Single(item => (string)item["Type"] == "Effect");
            Assert.AreEqual(source, (int)effect["Card"]["Id"]);
            Assert.AreEqual(2, (int)effect["SourceSlot"]);
            Assert.AreEqual(target, (int)effect["Targets"][0]["Card"]["Id"]);
            Assert.AreEqual(0, (int)effect["Targets"][0]["Slot"]);
            var stat = events.Single(item => (string)item["Type"] == "Stat");
            Assert.AreEqual("AttackCounter", (string)stat["Stat"]);
            Assert.AreEqual(-1, (int)stat["Delta"]);
            Assert.AreEqual(2, (int)client.Yakou.State["Players"][0]["FieldSlots"][0]["AttackCounter"]);
            yield return RecordMotionFrames("live-field-trigger", 3.2f);
        }

        [UnityTest]
        public IEnumerator ServerSpecialSummonUsesThePublicGraveAndConfirmedSlot()
        {
            yield return StartMotionFixture(new[] { 2001, 2009, 2010, 3014, 2006, 2003, 2005, 2001, 2002, 2004 });
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            var batches = ObserveMotionBatches(a);
            var effects = _battle.GetComponent<BattlePresenter>().Effects;
            Assert.IsTrue(effects.Bind("DragVisualRootImage", out RectTransform flights));
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            var hand = (JArray)a.Yakou.State["Players"][0]["Hand"];
            int Find(int id) => (int)hand.First(card => (int)card["DefinitionId"] == id)["Id"];
            IEnumerator Cast(int source, JArray costs)
            {
                yield return Send(a, new JObject { ["Type"] = "BeginSpellResponse", ["CardId"] = source, ["Costs"] = costs });
                yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
                yield return Send(b, new JObject { ["Type"] = "PassSpellResponse" });
                yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
                yield return Send(a, new JObject { ["Type"] = "PassSpellResponse" });
            }
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = Find(2001),
                ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = 0 });
            yield return Cast(Find(2009), new JArray());
            var grave = (JArray)a.Yakou.State["Players"][0]["Graveyard"];
            int revived = (int)grave.First(card => (int)card["DefinitionId"] == 2001)["Id"];
            yield return Cast(Find(2010), new JArray((int)grave[0]["Id"], (int)grave[1]["Id"]));
            Assert.IsTrue(a.Yakou.State["PendingSelection"]["Candidates"].Any(candidate => (int)candidate == revived));
            var presenter = _battle.GetComponent<YakouBattlePresenter>();
            Assert.IsTrue(presenter.Bind("CardSelectionBar", out CardSelectionBar bar));
            Assert.IsTrue(presenter.Bind("OwnGraveBrowseButton", out Button graveButton));
            Assert.IsTrue(presenter.Bind("CardGalleryImage", out CardGalleryView gallery));
            long browsingSequence = a.Yakou.Sequence;
            bar.ToggleVisibility();
            graveButton.onClick.Invoke();
            Assert.IsFalse(gallery.Choosing);
            Assert.IsTrue(gallery.gameObject.activeInHierarchy);
            yield return RecordMotionFrames("final-gallery", .8f);
            gallery.Close();
            bar.ToggleVisibility();
            Assert.AreEqual(browsingSequence, a.Yakou.Sequence);
            yield return Send(a, new JObject { ["Type"] = "ChooseEffect", ["TargetId"] = revived, ["Slot"] = 1 });
            var move = batches[a.Yakou.Sequence].Single(entry => (string)entry["Type"] == "SpecialSummon");
            Assert.AreEqual(revived, (int)move["Card"]["Id"]);
            Assert.AreEqual(1, (int)move["Slot"]);
            Assert.AreEqual(revived, (int)a.Yakou.State["Players"][0]["FieldSlots"][1]["Id"]);
            yield return Until(() => flights.Bind("SummonFieldVfx", out YakouFieldFxGraphic summonVfx) &&
                summonVfx.isActiveAndEnabled &&
                flights.GetComponentsInChildren<CardWidget>().Any(card => card.Card?.Id == revived));
            yield return RecordMotionFrames("final-special", .84f, CheckMotionCardOwnership(_battle, flights));
        }

        [UnityTest]
        public IEnumerator ServerDirectRaidDestructionAndRecoveryReachGameView()
        {
            yield return StartMotionFixture(new[] { 2006, 3001, 3014, 2009, 2002 });
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            var batches = ObserveMotionBatches(a);
            var screen = _battle.GetComponent<BattlePresenter>();
            Assert.IsTrue(screen.Effects.Bind("DragVisualRootImage", out RectTransform flights));
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            int Find(MultiplayerDebugScreen client, int definition) => (int)client.Yakou.State["Players"][client.Yakou.Seat - 1]
                ["Hand"].First(card => (int)card["DefinitionId"] == definition)["Id"];
            int attacker = Find(a, 2006);
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = attacker,
                ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = 0 });
            yield return Send(a, new JObject { ["Type"] = "BeginRaid" });
            yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
            yield return Send(b, new JObject { ["Type"] = "StartTurn" });
            int blocker = Find(b, 3001);
            yield return Send(b, new JObject { ["Type"] = "Summon", ["CardId"] = blocker,
                ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = 0 });

            bool directSeen = false;
            bool destroySeen = false;
            for (int turn = 0; turn < 10 && !destroySeen; ++turn)
            {
                yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
                var active = (int)a.Yakou.State["ActivePlayerId"] == 1 ? a : b;
                var defending = active == a ? b : a;
                if ((string)a.Yakou.State["Phase"] == "TurnStart")
                {
                    yield return Send(active, new JObject { ["Type"] = "StartTurn" });
                }
                yield return Send(active, new JObject { ["Type"] = "BeginRaid" });
                yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
                if ((string)a.Yakou.State["Phase"] != "AssignBlockers")
                {
                    continue;
                }
                var assignments = active == a ? new JArray(new JObject
                    { ["Attacker"] = attacker, ["Blocker"] = blocker }) : new JArray();
                yield return Send(defending, new JObject { ["Type"] = "AssignBlockers", ["Blockers"] = assignments });
                for (int pass = 0; pass < 2; ++pass)
                {
                    yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
                    var priority = (int)a.Yakou.State["PriorityPlayerId"] == 1 ? a : b;
                    yield return Send(priority, new JObject { ["Type"] = "PassRaidResponse" });
                }
                yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
                var presenter = _battle.GetComponent<YakouBattlePresenter>();
                Assert.IsTrue(presenter.Bind("OpponentFieldImage", out CardZoneView opposingField));
                var defendingCard = opposingField.Widgets.Single(widget => widget.Card?.Id == blocker);
                var projection = typeof(BattleFieldSurface).GetMethod("Project",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Vector2 ProjectCorner(CardWidget widget, Vector2 point) => (Vector2)projection.Invoke(
                    widget.GetComponent<BattleFieldSurface>(), new object[] { point });
                var cardRect = ((RectTransform)defendingCard.transform).rect;
                var corner = new Vector2(cardRect.xMin, cardRect.yMax);
                var projectedCorner = ProjectCorner(defendingCard, corner);
                var fieldRotation = defendingCard.transform.rotation;
                Assert.Greater(Vector2.Distance(corner, projectedCorner), 1f, "Fixture must use a tilted slot.");

                yield return Send(defending, new JObject { ["Type"] = "ResolveRaid" });
                yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence && batches.ContainsKey(a.Yakou.Sequence));
                var events = batches[a.Yakou.Sequence];
                var raid = events.First(entry => (string)entry["Type"] == "Raid");
                if ((bool)raid["Direct"])
                {
                    Assert.AreEqual(19, (int)a.Yakou.State["Players"][0]["Life"]);
                    Assert.IsTrue(events.Any(entry => (string)entry["Type"] == "Health" &&
                        (int)entry["CardId"] == 0 && (int)entry["Delta"] == -1));
                    yield return Until(() => flights.GetComponentsInChildren<CardWidget>().Any(card => card.Card?.Id == blocker));
                    var check = CheckMotionCardOwnership(_battle, flights);
                    long raidSequence = a.Yakou.Sequence;
                    a.Yakou.Command(new JObject { ["Type"] = "StartTurn" });
                    bool continuedDuringFlight = false;
                    yield return RecordMotionFrames("final-direct", 1.15f, () =>
                    {
                        check();
                        continuedDuringFlight |= a.Yakou.Sequence > raidSequence &&
                            flights.GetComponentsInChildren<CardWidget>().Any(card => card.Card?.Id == blocker);
                    });
                    Assert.AreEqual(raidSequence + 1, a.Yakou.Sequence, a.Yakou.Error);
                    Assert.IsTrue(continuedDuringFlight, "The next accepted server snapshot must arrive during the raid animation.");
                    directSeen = true;
                }
                else
                {
                    var destruction = events.First(entry => (string)entry["Type"] == "Destroy");
                    Assert.AreEqual(blocker, (int)destruction["Card"]["Id"]);
                    Assert.AreEqual(JTokenType.Null, a.Yakou.State["Players"][1]["FieldSlots"][0].Type);
                    Assert.IsTrue(a.Yakou.State["Players"][1]["Graveyard"].Any(card => (int)card["Id"] == blocker));
                    yield return Until(() => flights.GetComponentsInChildren<CardWidget>()
                        .Any(card => card.Card?.Id == attacker));
                    var check = CheckMotionCardOwnership(_battle, flights);
                    bool sawProjectedDefender = false;
                    yield return RecordMotionFrames("final-destroy", 1.36f, () =>
                    {
                        check();
                        var movingDefender = flights.GetComponentsInChildren<CardWidget>()
                            .FirstOrDefault(widget => widget.Card?.Id == blocker);
                        bool collisionPlaying = flights.GetComponentsInChildren<CardWidget>().Any(widget => widget.Card?.Id == attacker);
                        if (movingDefender != null)
                        {
                            sawProjectedDefender |= collisionPlaying;
                            Assert.Less(Vector2.Distance(projectedCorner, ProjectCorner(movingDefender, corner)), .01f);
                            if (collisionPlaying)
                            {
                                Assert.Less(Quaternion.Angle(fieldRotation, movingDefender.transform.rotation), .01f);
                            }
                        }
                    });
                    Assert.IsTrue(sawProjectedDefender);
                    destroySeen = true;
                }
            }
            Assert.IsTrue(directSeen && destroySeen);

            yield return Send(b, new JObject { ["Type"] = "StartTurn" });
            yield return Send(b, new JObject { ["Type"] = "BeginRaid" });
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            int beforeHp = (int)a.Yakou.State["Players"][0]["FieldSlots"][0]["Hp"];
            yield return Send(a, new JObject { ["Type"] = "BeginSpellResponse", ["CardId"] = Find(a, 3014) });
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            yield return Send(b, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            yield return Send(a, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Send(a, new JObject { ["Type"] = "ChooseEffect", ["TargetId"] = attacker });
            var heal = batches[a.Yakou.Sequence].Single(entry => (string)entry["Type"] == "Health");
            Assert.AreEqual(attacker, (int)heal["CardId"]);
            Assert.Greater((int)heal["Delta"], 0);
            Assert.AreEqual(beforeHp + (int)heal["Delta"], (int)a.Yakou.State["Players"][0]["FieldSlots"][0]["Hp"]);
            yield return Until(() => flights.GetComponentsInChildren<TMP_Text>()
                .Any(label => label.text == "+" + (int)heal["Delta"]));
            yield return RecordMotionFrames("final-heal", .75f);
        }

        private static Dictionary<long, JArray> ObserveMotionBatches(MultiplayerDebugScreen client)
        {
            var batches = new Dictionary<long, JArray>();
            client.Yakou.Changed += () =>
            {
                if (client.Yakou.State?["BattleEvents"] is JArray events)
                {
                    batches[client.Yakou.Sequence] = events;
                }
            };
            return batches;
        }

        [UnityTest]
        public IEnumerator ChainRowsPageInResolutionOrder()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleScreen.prefab");
            _battle = Object.Instantiate(prefab);
            Assert.IsTrue(_battle.Bind("YakouChainResolution", out YakouChainResolutionView chain));
            var resolved = new JArray(Enumerable.Range(0, 5).Select(i => new JObject
            {
                ["Controller"] = i % 2 + 1,
                ["Result"] = i == 0 ? "Negated" : "Resolved",
                ["Card"] = new JObject { ["Id"] = i + 1, ["DefinitionId"] = 3020,
                    ["CardType"] = 1, ["Attack"] = 0, ["Hp"] = 0, ["MaxHp"] = 0 },
            }));
            var begin = typeof(YakouChainResolutionView).GetMethod("BeginSteps",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            begin.Invoke(chain, new object[] { resolved, 0, 1 });
            Assert.IsTrue(chain.Bind("ChainPage", out TMP_Text page));
            Assert.IsTrue(chain.Bind("ChainNext", out Button next));
            Assert.IsTrue(chain.Bind("ChainPrevious", out Button previous));
            Assert.AreEqual("1–3 / 5", page.text);
            Assert.AreEqual(3, chain.GetComponentsInChildren<YakouChainMotionRow>().Length);
            next.onClick.Invoke();
            next.onClick.Invoke();
            Assert.AreEqual("3–5 / 5", page.text);
            Assert.IsFalse(next.interactable);
            previous.onClick.Invoke();
            Assert.AreEqual("2–4 / 5", page.text);
            chain.Stop();
            Assert.IsFalse(chain.gameObject.activeSelf);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SlimCutInFitsAllLocalizedTitlesThroughEntryHoldAndExit()
        {
            var parent = new GameObject("Cut-in test canvas", typeof(Canvas));
            string previousLanguage = CardPresentation.Library.Localization.Language;
            try
            {
                var root = Object.Instantiate(Resources.Load<GameObject>("UI/YakouSlimTurn"), parent.transform);
                var view = root.GetComponent<YakouSlimTurnView>();
                Assert.IsTrue(view.Bind("SlimBand", out Image band));
                Assert.IsTrue(view.Bind("SlimTitle", out TMP_Text label));
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var show = typeof(YakouSlimTurnView).GetMethod("Show", flags);
                var sample = typeof(YakouSlimTurnView).GetMethod("Sample", flags);
                foreach (string language in new[] { "korean", "japanese", "english" })
                {
                    CardPresentation.Library.Localization.Language = language;
                    foreach (string cue in new[] { "response", "manifest", "raid", "defense", "your_turn",
                        "enemy_turn", "chain_resolution" })
                    {
                        show.Invoke(view, new object[] { cue, cue != "enemy_turn" });
                        float previousX = float.NegativeInfinity;
                        foreach (float time in new[] { .125f, .320f, .96f })
                        {
                            sample.Invoke(view, new object[] { time });
                            label.ForceMeshUpdate();
                            Assert.That(band.rectTransform.anchoredPosition.x, Is.GreaterThan(previousX));
                            previousX = band.rectTransform.anchoredPosition.x;
                            Assert.AreEqual(Vector3.one, label.rectTransform.localScale);
                            Assert.AreEqual(Quaternion.identity, label.rectTransform.localRotation);
                            Assert.That(label.mesh.bounds.size.x, Is.LessThanOrEqualTo(660));
                            Assert.IsTrue(label.textInfo.characterInfo.Take(label.textInfo.characterCount)
                                .Where(glyph => glyph.isVisible).All(glyph =>
                                    glyph.textElement != null && glyph.textElement.unicode == glyph.character));
                        }
                    }
                }
            }
            finally
            {
                CardPresentation.Library.Localization.Language = previousLanguage;
                Object.DestroyImmediate(parent);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator AlphaMultiTargetSpellUsesBattleScreenClicks()
        {
            string executable = null;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; ++i)
            {
                if (args[i] == "-projectcServerPath")
                {
                    executable = args[i + 1];
                }
            }
            Assert.IsTrue(File.Exists(executable), "Pass -projectcServerPath");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            string sourceData = Path.GetFullPath(Path.Combine(Application.dataPath, "../../ProjectC.Server/Data"));
            _fixtureDirectory = Path.Combine(Application.temporaryCachePath,
                "YakouAlphaChoices-" + Guid.NewGuid().ToString("N"));
            foreach (string source in Directory.GetFiles(sourceData, "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(_fixtureDirectory, source.Substring(sourceData.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination);
            }
            string deckPath = Path.Combine(_fixtureDirectory, "YakouPrototype", "Decks.json");
            var decks = JObject.Parse(File.ReadAllText(deckPath));
            var raid = ((JArray)decks["Decks"]).First(deck => (string)deck["Id"] == "YakouAlphaRaid");
            var ordered = ((JArray)raid["Cards"]).Values<int>().ToList();
            int[] opening = { 4008, 4012, 4009, 4013, 3007 };
            foreach (int id in opening)
            {
                Assert.IsTrue(ordered.Remove(id));
            }
            ordered.InsertRange(0, opening);
            raid["Cards"] = new JArray(ordered);
            File.WriteAllText(deckPath, decks.ToString());
            _server = Process.Start(new ProcessStartInfo(executable,
                "--port " + port + " --yakou-prototype on --data \"" + _fixtureDirectory + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            });
            var startup = _server.StandardOutput.ReadLineAsync();
            yield return Until(() => startup.IsCompleted);
            StringAssert.Contains("listening", startup.Result);
            _first = new GameObject("Alpha choice client", typeof(MultiplayerDebugScreen));
            var app = _first.AddComponent<ClientApp>();
            typeof(ClientApp).GetProperty("Environment").GetSetMethod(true)
                .Invoke(app, new object[] { ServerEnvironment.Local });
            app.enabled = false;
            _second = new GameObject("Alpha choice opponent", typeof(MultiplayerDebugScreen));
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            string address = "ws://127.0.0.1:" + port;
            a.ConnectTo(address);
            b.ConnectTo(address);
            yield return Until(() => a.ConnectionReady && b.ConnectionReady);
            a.Yakou.Create("YakouAlphaRaid");
            yield return Until(() => a.Yakou.State != null);
            b.Yakou.Join(a.Yakou.MatchId, "YakouAlphaGuard");
            yield return Until(() => b.Yakou.State != null);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleScreen.prefab");
            _battle = Object.Instantiate(prefab);
            yield return null;
            var presenter = _battle.GetComponent<YakouBattlePresenter>();
            Assert.IsTrue(presenter.Bind("YourHandImage", out CardZoneView hand));
            Assert.IsTrue(presenter.Bind("OwnFieldImage", out CardZoneView field));
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            int first = (int)a.Yakou.State["Players"][0]["Hand"][0]["Id"];
            int spell = (int)a.Yakou.State["Players"][0]["Hand"][1]["Id"];
            int second = (int)a.Yakou.State["Players"][0]["Hand"][2]["Id"];
            int cost = (int)a.Yakou.State["Players"][0]["Hand"][3]["Id"];
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = first,
                ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = 0 });
            yield return Send(a, new JObject { ["Type"] = "BeginRaid" });
            yield return Send(b, new JObject { ["Type"] = "StartTurn" });
            yield return Send(b, new JObject { ["Type"] = "BeginRaid" });
            yield return Send(a, new JObject { ["Type"] = "StartTurn" });
            yield return Send(a, new JObject { ["Type"] = "Summon", ["CardId"] = second,
                ["Method"] = "Normal", ["Materials"] = new JArray(), ["Slot"] = 1 });
            yield return null;
            hand.Widgets.Find(widget => widget.Card.Id == spell).OnPointerClick(null);
            ActionButton(YakouUiText.Get("ui.yakou.action.paid_spell_cost")).onClick.Invoke();
            Assert.IsTrue(presenter.Bind("CardSelectionBar", out CardSelectionBar spellCostBar));
            spellCostBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == cost)
                .OnPointerClick(null);
            yield return RecordMotionFrames("battle-b-cost", .67f);
            spellCostBar.ConfirmButton.onClick.Invoke();
            yield return Until(() => !a.Yakou.Busy && (string)a.Yakou.State?["Phase"] == "SpellResponse");
            Assert.IsNull(a.Yakou.State["PendingSelection"]);
            yield return Send(b, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Send(a, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Until(() => !a.Yakou.Busy && a.Yakou.State?["PendingSelection"] != null);
            Assert.AreEqual(2, (int)a.Yakou.State["PendingSelection"]["MaxCount"]);
            Assert.IsNull(b.Yakou.State["PendingSelection"]);
            a.DisconnectNetwork();
            a.ReconnectNetwork();
            yield return Until(() => a.Yakou.Bound &&
                (int?)a.Yakou.State?["PendingSelection"]?["MaxCount"] == 2);
            Assert.IsNull(b.Yakou.State["PendingSelection"],
                "The opponent must not see the restored private target choice");
            yield return Until(() => field.Widgets.Count == 2 &&
                field.Widgets.All(widget => !widget.IsInFlight));
            yield return RecordMotionFrames("battle-b-targets", .67f);
            field.Widgets.Find(widget => widget.Card.Id == first).OnPointerClick(null);
            field.Widgets.Find(widget => widget.Card.Id == second).OnPointerClick(null);
            var selectedTargets = (System.Collections.Generic.HashSet<int>)typeof(YakouBattlePresenter)
                .GetField("_pendingTargets", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).GetValue(presenter);
            Assert.AreEqual(2, selectedTargets.Count,
                "Both friendly field cards must be selected before submitting the effect");
            yield return Capture("10-alpha-two-target-selection");
            Assert.IsTrue(presenter.Bind("CardSelectionBar", out CardSelectionBar targetBar));
            targetBar.ConfirmButton.onClick.Invoke();
            yield return Until(() => !a.Yakou.Busy && a.Yakou.State?["PendingSelection"] == null);
            Assert.AreEqual(0, (int)a.Yakou.State["Players"][0]["FieldSlots"][0]["AttackCounter"]);
            Assert.AreEqual(0, (int)a.Yakou.State["Players"][0]["FieldSlots"][1]["AttackCounter"]);
            yield return RecordMotionFrames("live-multi-target", 2.8f);
        }

        [UnityTest]
        public IEnumerator TwoUnityTransportsPlayReconnectAndKeepHandsPrivate()
        {
            string executable = null;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; ++i)
            {
                if (args[i] == "-projectcServerPath")
                {
                    executable = args[i + 1];
                }
            }
            Assert.IsTrue(File.Exists(executable), "Pass -projectcServerPath");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            string sourceData = Path.GetFullPath(Path.Combine(Application.dataPath, "../../ProjectC.Server/Data"));
            _fixtureDirectory = Path.Combine(Application.temporaryCachePath, "YakouResponse-" + Guid.NewGuid().ToString("N"));
            foreach (string source in Directory.GetFiles(sourceData, "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(_fixtureDirectory, source.Substring(sourceData.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination);
            }
            string deckPath = Path.Combine(_fixtureDirectory, "YakouPrototype", "Decks.json");
            var decks = JObject.Parse(File.ReadAllText(deckPath));
            var cards = ((JArray)decks["Decks"][0]["Cards"]).Values<int>().ToList();
            foreach (int id in new[] { 2001, 2002, 2011, 2010, 2010 })
            {
                Assert.IsTrue(cards.Remove(id));
            }
            Assert.IsTrue(cards.Remove(3012));
            cards.Insert(0, 3012);
            cards.InsertRange(0, new[] { 2001, 2002, 3016, 2011, 3018 });
            decks["Decks"][0]["Cards"] = new JArray(cards);
            File.WriteAllText(deckPath, decks.ToString());
            _server = Process.Start(new ProcessStartInfo(executable,
                "--port " + port + " --yakou-prototype on --data \"" + _fixtureDirectory + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            });
            var startup = _server.StandardOutput.ReadLineAsync();
            yield return Until(() => startup.IsCompleted);
            StringAssert.Contains("listening", startup.Result);
            _first = new GameObject("Yakou client one", typeof(MultiplayerDebugScreen));
            var app = _first.AddComponent<ClientApp>();
            typeof(ClientApp).GetProperty("Environment").GetSetMethod(true)
                .Invoke(app, new object[] { ServerEnvironment.Local });
            // This test drives reconnection explicitly without front-end scene navigation.
            app.enabled = false;
            _second = new GameObject("Yakou client two", typeof(MultiplayerDebugScreen));
            var a = _first.GetComponent<MultiplayerDebugScreen>();
            var b = _second.GetComponent<MultiplayerDebugScreen>();
            string address = "ws://127.0.0.1:" + port;
            a.ConnectTo(address);
            b.ConnectTo(address);
            yield return Until(() => a.ConnectionReady && b.ConnectionReady);
            a.Yakou.Create();
            yield return Until(() => a.Yakou.State != null);
            b.Yakou.Join(a.Yakou.MatchId);
            yield return Until(() => b.Yakou.State != null);
            Assert.AreEqual(5, ((JArray)a.Yakou.State["Players"][0]["Hand"]).Count);
            Assert.AreEqual(0, ((JArray)a.Yakou.State["Players"][1]["Hand"]).Count);
            Assert.AreEqual(0, ((JArray)b.Yakou.State["Players"][0]["Hand"]).Count);
            Assert.AreEqual(5, ((JArray)b.Yakou.State["Players"][1]["Hand"]).Count);
            b.Yakou.Command(new JObject { ["Type"] = "StartTurn" });
            yield return Until(() => !b.Yakou.Busy);
            Assert.AreEqual("Rejected", b.Yakou.Error);
            Assert.AreEqual(0, b.Yakou.Sequence);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleScreen.prefab");
            Assert.IsNotNull(prefab);
            _battle = Object.Instantiate(prefab);
            yield return null;
            var yakou = _battle.GetComponent<YakouBattlePresenter>();
            var screen = _battle.GetComponent<BattlePresenter>();
            Assert.IsNotNull(yakou);
            Assert.IsFalse(screen.enabled);
            Assert.IsTrue(yakou.Bind("YourHandImage", out CardZoneView hand));
            Assert.AreEqual(5, hand.Widgets.Count);
            Assert.IsTrue(hand.Widgets.All(widget => widget.ArtworkImage.sprite ==
                Resources.Load<Sprite>("YakouCardSprite/CardSprite_" + widget.Card.DefinitionId)));
            Assert.IsTrue(yakou.Bind("OpponentHandImage", out CardZoneView hidden));
            Assert.AreEqual(5, hidden.Widgets.Count);
            Assert.IsTrue(hidden.Widgets.TrueForAll(widget => widget.Hidden && widget.Card == null));
            Assert.IsTrue(hidden.Widgets.TrueForAll(widget => !widget.ArtworkImage.gameObject.activeSelf));
            Assert.IsNull(GameObject.FindObjectOfType<DeveloperAccountPanel>());
            Assert.IsTrue(yakou.Bind("YakouActionGuide", out TMP_Text initialGuide));
            StringAssert.DoesNotContain(" · ", initialGuide.text);
            yield return Capture("01-private-hands");
            yield return RecordMotionFrames("polish-start", 4f);
            yakou.PreviewIdleFieldSlots(true);
            yield return Capture("11-idle-outlines");
            yakou.PreviewIdleFieldSlots(false);
            var networkProperty = typeof(ClientApp).GetProperty("Network").GetSetMethod(true);
            networkProperty.Invoke(app, new object[] { b });
            _opponentBattle = Object.Instantiate(prefab);
            networkProperty.Invoke(app, new object[] { a });
            yield return null;
            var opponentUi = _opponentBattle.GetComponent<YakouBattlePresenter>();
            var opponentScreen = _opponentBattle.GetComponent<BattlePresenter>();
            Assert.IsNotNull(opponentUi);
            Assert.IsTrue(opponentUi.Bind("YourHandImage", out CardZoneView secondHand));
            Assert.IsTrue(opponentUi.Bind("OpponentHandImage", out CardZoneView secondHidden));
            Assert.AreEqual(5, secondHand.Widgets.Count);
            Assert.IsTrue(secondHidden.Widgets.TrueForAll(widget => widget.Hidden && widget.Card == null));
            screen.EndTurn.onClick.Invoke();
            ActionButton(YakouUiText.Get("ui.yakou.action.start_turn")).onClick.Invoke();
            yield return Until(() => a.Yakou.Sequence == 1 && !a.Yakou.Busy);
            var choices = (JArray)a.Yakou.State["Players"][0]["SummonChoices"];
            JToken normal = null;
            foreach (var choice in choices)
            {
                if ((string)choice["Method"] == "Normal")
                {
                    normal = choice;
                    break;
                }
            }
            Assert.IsNotNull(normal);
            int card = (int)normal["CardId"];
            var selectedCard = hand.Widgets.Find(widget => widget.Card.Id == card);
            _opponentBattle.SetActive(false);
            Assert.IsTrue(yakou.Bind("CardInspectorImage", out CardDetailView detail));
            var spellCard = hand.Widgets.First(widget => widget.Card.CardType == 1);
            Assert.IsTrue(detail.Bind("InspectorStats", out RectTransform stats));
            spellCard.OnPointerEnter(null);
            Assert.IsFalse(stats.gameObject.activeSelf);
            Assert.IsTrue(spellCard.Bind("AttackBadgeText", out TMP_Text spellAttack));
            Assert.IsFalse(spellAttack.transform.parent.gameObject.activeSelf);
            Assert.IsTrue(spellCard.Bind("CardFrameImage", out Image spellFrame));
            Assert.AreEqual("card_frame", spellFrame.sprite.name);
            Assert.IsTrue(selectedCard.Bind("CardFrameImage", out Image monsterFrame));
            Assert.AreSame(spellFrame.sprite, monsterFrame.sprite);
            yield return Capture("14-spell-inspector");
            yield return RecordMotionFrames("polish-spell", 4f);
            spellCard.OnPointerExit(null);
            Assert.IsFalse(detail.gameObject.activeSelf);
            selectedCard.OnPointerEnter(null);
            Assert.IsTrue(stats.gameObject.activeSelf);
            Assert.IsTrue(stats.Bind("AttackBadgeText", out TMP_Text attack));
            Assert.IsTrue(stats.Bind("HealthBadgeText", out TMP_Text health));
            Assert.AreEqual(selectedCard.Card.Attack.ToString(), attack.text);
            Assert.AreEqual(selectedCard.Card.Hp.ToString(), health.text);
            yield return Capture("15-monster-inspector");
            yield return RecordMotionFrames("polish-monster", 5f);
            selectedCard.OnPointerExit(null);
            selectedCard.OnPointerClick(null);
            Assert.IsTrue(detail.Bind("ArtworkImage", out AspectFillImage detailArtwork));
            Assert.AreSame(Resources.Load<Sprite>("YakouCardSprite/CardSprite_" + selectedCard.Card.DefinitionId),
                detailArtwork.sprite);
            ActionButton(YakouUiText.Get("ui.yakou.action.summon", YakouUiText.Method("Normal"))).onClick.Invoke();
            Assert.AreEqual(1, a.Yakou.Sequence, "Choosing a summon slot must not commit game state");
            Assert.IsTrue(yakou.Bind("YakouFieldSlot1", out Button firstSlot));
            var slotPointer = new PointerEventData(EventSystem.current);
            var slotHover = firstSlot.GetComponent<BattleSlotHover>();
            Assert.IsTrue(yakou.Bind("YakouActionGuide", out TMP_Text summonGuide));
            Assert.AreEqual(BattleText.Get("ui.battle.guide.slot"), summonGuide.text);
            Assert.IsTrue(selectedCard.IsSelected);
            _opponentBattle.SetActive(false);
            var slotRect = (RectTransform)firstSlot.transform;
            var slotBottom = slotRect.TransformPoint(new Vector3(0, slotRect.rect.yMin)).y;
            var handCorners = new Vector3[4];
            float slotCanvasScale = selectedCard.GetComponentInParent<Canvas>().scaleFactor;
            yield return Until(() =>
            {
                selectedCard.Face.GetWorldCorners(handCorners);
                float handTop = Mathf.Max(handCorners[1].y, handCorners[2].y);
                return (slotBottom - handTop) / slotCanvasScale >= 12f;
            });
            yield return Capture("12-summon-slots");
            yield return RecordMotionFrames("polish-slots", 4f);
            slotHover.OnPointerEnter(slotPointer);
            Assert.IsTrue(yakou.Bind("YakouSummonGhost", out CardWidget ghost));
            Assert.IsTrue(ghost.gameObject.activeInHierarchy);
            Assert.IsFalse(ghost.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.AreEqual(selectedCard.Card.Id, ghost.Card.Id);
            yield return Capture("13-slot-ghost");
            yield return RecordMotionFrames("polish-ghost", 4f);
            slotHover.OnPointerExit(slotPointer);
            Assert.IsFalse(ghost.gameObject.activeSelf);
            Assert.IsTrue(yakou.Bind("YakouFieldSlot2", out Button secondSlot));
            var secondHover = secondSlot.GetComponent<BattleSlotHover>();
            secondHover.OnPointerEnter(slotPointer);
            Assert.AreEqual(secondSlot.transform.position.x, ghost.transform.position.x, 0.01f);
            yield return Capture("16-second-slot-ghost");
            yield return RecordMotionFrames("polish-second-ghost", 4f);
            screen.EndTurn.onClick.Invoke();
            Assert.IsFalse(ghost.gameObject.activeSelf);
            Assert.IsFalse(firstSlot.gameObject.activeSelf);
            Assert.IsFalse(detail.gameObject.activeSelf);
            Assert.IsFalse(selectedCard.IsSelected);
            Assert.AreEqual(1, a.Yakou.Sequence);
            yield return RecordMotionFrames("polish-cancel", 4f);
            selectedCard.OnPointerClick(null);
            ActionButton(YakouUiText.Get("ui.yakou.action.summon", YakouUiText.Method("Normal"))).onClick.Invoke();
            firstSlot.onClick.Invoke();
            yield return Until(() => a.Yakou.Sequence == 2 && !a.Yakou.Busy);
            yield return RecordMotionFrames("polish-summon", 5f);
            yield return Until(() => screen.Effects.ActiveSummons == 0);
            yield return Until(() => !detail.gameObject.activeSelf);
            Assert.IsFalse(detail.gameObject.activeSelf);
            Assert.IsFalse(firstSlot.gameObject.activeSelf);
            Assert.AreEqual(card, (int)a.Yakou.State["Players"][0]["FieldSlots"][0]["Id"]);
            Assert.IsTrue(yakou.Bind("OwnFieldImage", out CardZoneView field));
            Assert.AreEqual(card, field.Widgets[0].Card.Id);
            Assert.IsTrue(field.Widgets[0].Card.Yakou);
            Assert.AreEqual((int)a.Yakou.State["Players"][0]["FieldSlots"][0]["AttackCounter"],
                field.Widgets[0].Card.YakouCountdown);
            Assert.AreEqual(CardLibrary.LoadYakouResources().Find(field.Widgets[0].Card.DefinitionId).Name,
                CardPresentation.Name(field.Widgets[0].Card));
            Assert.AreSame(Resources.Load<Sprite>("YakouCardSprite/CardSprite_" + field.Widgets[0].Card.DefinitionId),
                field.Widgets[0].ArtworkImage.sprite);
            Assert.IsFalse(field.Widgets[0].Title.gameObject.activeInHierarchy,
                "Battle B keeps the name in the inspector instead of covering the field artwork.");
            Assert.IsTrue(yakou.Bind("YakouActionGuide", out TMP_Text battleStatus));
            Assert.AreEqual(YakouUiText.Phase("Main"), screen.PhaseLabel.text);
            Assert.AreEqual(((int)a.Yakou.State["TurnNumber"]).ToString(), screen.TurnLabel.text);
            Assert.IsTrue(yakou.Bind("TimerText", out TMP_Text turnBadge));
            Assert.AreEqual("--:--", turnBadge.text, "The turn number has its own label in V2.3.");
            Assert.IsTrue(yakou.Bind("TurnOwnerText", out TMP_Text turnOwner));
            Assert.AreEqual(BattleText.Get("ui.turn.yours"), turnOwner.text);
            Assert.IsFalse(battleStatus.text.Contains("PlayerId"));
            Assert.IsFalse(battleStatus.text.Contains("PriorityPlayerId"));
            _opponentBattle.SetActive(false);
            yield return Capture("02-summoned-field");
            _opponentBattle.SetActive(true);
            a.DisconnectNetwork();
            Assert.IsFalse(a.Yakou.Bound);
            a.ReconnectNetwork();
            yield return Until(() => a.Yakou.Bound && a.Yakou.State != null);
            Assert.AreEqual(card, (int)a.Yakou.State["Players"][0]["FieldSlots"][0]["Id"]);
            Assert.AreEqual(0, ((JArray)a.Yakou.State["Players"][1]["Hand"]).Count);
            yield return Send(a, new JObject { ["Type"] = "BeginRaid" });
            yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
            yield return Send(b, new JObject { ["Type"] = "StartTurn" });
            var otherNormal = ((JArray)b.Yakou.State["Players"][1]["SummonChoices"])
                .First(choice => (string)choice["Method"] == "Normal");
            int blocker = (int)otherNormal["CardId"];
            Assert.IsTrue(opponentUi.Bind("YourHandImage", out CardZoneView opponentHand));
            opponentHand.Widgets.Find(widget => widget.Card.Id == blocker).OnPointerClick(null);
            ActionButton(YakouUiText.Get("ui.yakou.action.summon", YakouUiText.Method("Normal")), _opponentBattle).onClick.Invoke();
            Assert.IsTrue(opponentUi.Bind("YakouFieldSlot1", out Button opponentSlot));
            opponentSlot.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && (int?)b.Yakou.State["Players"][1]["FieldSlots"][0]?["Id"] == blocker);
            yield return Until(() => opponentScreen.Effects.ActiveSummons == 0);
            yield return Send(b, new JObject { ["Type"] = "BeginRaid" });
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            for (int turns = 0; (string)a.Yakou.State["Phase"] != "AssignBlockers" && turns < 8; ++turns)
            {
                var active = (int)a.Yakou.State["ActivePlayerId"] == 1 ? a : b;
                var other = active == a ? b : a;
                yield return Send(active, new JObject { ["Type"] = "StartTurn" });
                yield return Send(active, new JObject { ["Type"] = "BeginRaid" });
                yield return Until(() => other.Yakou.Sequence == active.Yakou.Sequence);
            }
            Assert.AreEqual("AssignBlockers", (string)a.Yakou.State["Phase"]);
            Assert.IsTrue(opponentUi.Bind("OpponentFieldImage", out CardZoneView opponentEnemyField));
            Assert.IsTrue(opponentUi.Bind("OwnFieldImage", out CardZoneView opponentOwnField));
            Assert.IsTrue(opponentUi.Bind("DefenseAssignment", out DefenseAssignmentView defense));
            Assert.IsTrue(defense.IsOpen);
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
            };
            defense.GetComponentsInChildren<DefenseCardHandle>(true)
                .First(handle => handle.gameObject.activeInHierarchy && handle.Card?.Card?.Id == card)
                .OnPointerClick(pointer);
            defense.GetComponentsInChildren<DefenseCardHandle>(true)
                .First(handle => handle.gameObject.activeInHierarchy && handle.Card?.Card?.Id == blocker)
                .OnPointerClick(pointer);
            Assert.AreEqual(blocker, defense.Draft.Assignments[card]);
            Assert.AreEqual("AssignBlockers", (string)b.Yakou.State["Phase"],
                "A local defense draft must not advance the server");
            yield return new WaitForSecondsRealtime(.75f);
            _battle.SetActive(false);
            yield return Capture("alpha01-defense-assignment");
            yield return RecordMotionFrames("polish-defense", 1.1f);
            _battle.SetActive(true);
            yield return null;
            Assert.IsTrue(opponentUi.GetComponentsInChildren<DefenseBezierGraphic>(true)
                .Any(line => line.gameObject.activeInHierarchy && !line.raycastTarget));
            opponentScreen.EndTurn.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && (string)b.Yakou.State["Phase"] == "RaidResponse");
            Assert.AreEqual(blocker, (int)b.Yakou.State["Attacks"][0]["BlockerId"]);
            int shield = (int)b.Yakou.State["Players"][1]["Hand"].First(item => (int)item["DefinitionId"] == 3016)["Id"];
            Assert.IsTrue(opponentUi.Bind("CardSelectionBar", out CardSelectionBar responseBar));
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == shield)
                .OnPointerClick(null);
            Assert.AreEqual(1, responseBar.Draft.Selected.Count);
            var selectedResponse = responseBar.GetComponentsInChildren<CardWidget>()
                .Single(widget => widget.Card?.Id == shield);
            Assert.IsTrue(selectedResponse.IsSelected);
            Assert.IsTrue(selectedResponse.Bind("FrameGlowImage", out Image responseGlow));
            Assert.Greater(responseGlow.color.a, 0);
            Assert.IsTrue(selectedResponse.transform.parent.Bind("SelectionCheck", out RectTransform responseCheck));
            Assert.IsTrue(responseCheck.gameObject.activeSelf);
            Assert.IsFalse(opponentHand.gameObject.activeSelf);
            _battle.SetActive(false);
            yield return new WaitForSecondsRealtime(.2f);
            yield return Capture("alpha01-choose-response");
            yield return RecordMotionFrames("polish-choose-response", 1.1f);
            _battle.SetActive(true);
            long browseSequence = b.Yakou.Sequence;
            responseBar.ToggleVisibility();
            Assert.IsTrue(responseBar.Hidden);
            Assert.IsTrue(opponentUi.Bind("OwnGraveBrowseButton", out Button browseGrave));
            browseGrave.onClick.Invoke();
            Assert.IsTrue(opponentUi.Bind("CardGalleryImage", out CardGalleryView responseGallery));
            Assert.IsTrue(responseGallery.gameObject.activeSelf && !responseGallery.Choosing);
            _battle.SetActive(false);
            yield return RecordMotionFrames("battle-b-response-browse", .75f);
            _battle.SetActive(true);
            responseGallery.Close();
            Assert.IsTrue(responseBar.Hidden);
            responseBar.ToggleVisibility();
            Assert.AreEqual(1, responseBar.Draft.Selected.Count);
            Assert.AreEqual(browseSequence, b.Yakou.Sequence);
            responseBar.ConfirmButton.onClick.Invoke();
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == blocker)
                .OnPointerClick(null);
            responseBar.ConfirmButton.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && ((JArray)b.Yakou.State["ResponseStack"]).Count == 1);
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            a.DisconnectNetwork();
            a.ReconnectNetwork();
            yield return Until(() => a.Yakou.Bound && a.Yakou.State != null &&
                (int)a.Yakou.State["PriorityPlayerId"] == 1 && ((JArray)a.Yakou.State["ResponseStack"]).Count == 1);
            yakou.SendMessage("Refresh");
            Assert.AreEqual(YakouUiText.Phase("RaidResponse"), screen.PhaseLabel.text);
            Assert.AreEqual(BattleText.Get("ui.turn.yours"), turnOwner.text);
            Assert.IsEmpty(battleStatus.text);
            Assert.IsTrue(screen.EndTurn.interactable);
            _opponentBattle.SetActive(false);
            yield return Capture("04-response-korean");
            _opponentBattle.SetActive(true);
            yakou.SendMessage("Refresh");
            long beforePass = a.Yakou.Sequence;
            screen.EndTurn.onClick.Invoke();
            yield return Until(() => !a.Yakou.Busy && a.Yakou.Sequence == beforePass + 1);
            yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
            int tactic = (int)b.Yakou.State["Players"][1]["Hand"].First(item => (int)item["DefinitionId"] == 2011)["Id"];
            int cost = (int)b.Yakou.State["Players"][1]["Hand"].First(item => (int)item["DefinitionId"] == 3018)["Id"];
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == tactic)
                .OnPointerClick(null);
            responseBar.ConfirmButton.onClick.Invoke();
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == card)
                .OnPointerClick(null);
            responseBar.ConfirmButton.onClick.Invoke();
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == cost)
                .OnPointerClick(null);
            responseBar.ConfirmButton.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && ((JArray)b.Yakou.State["ResponseStack"]).Count == 2);
            Assert.IsTrue(opponentUi.Bind("YakouActionGuide", out TMP_Text responseStatus));
            Assert.IsEmpty(responseStatus.text);
            Assert.AreEqual(BattleText.Get("ui.battle.guide.wait_button"),
                opponentScreen.EndTurn.GetComponentInChildren<TMP_Text>().text);
            Assert.IsFalse(opponentScreen.EndTurn.interactable);
            CollectionAssert.Contains(((JArray)b.Yakou.State["ResponseStack"])
                .Select(link => (int)link["Card"]["DefinitionId"]).ToArray(), 2011);
            _battle.SetActive(false);
            yield return Capture("03-response-priority");
            yield return RecordMotionFrames("polish-response", 4f);
            _battle.SetActive(true);
            var battleLog = opponentUi.GetComponentInChildren<BattleLogView>(true);
            Assert.IsTrue(battleLog.Entries.Any(entry => entry.Text(2).Contains("응전 추가")));
            opponentScreen.LogToggle.onClick.Invoke();
            Assert.IsTrue(battleLog.IsOpen);
            opponentScreen.LogToggle.onClick.Invoke();
            Assert.IsFalse(battleLog.IsOpen);
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            beforePass = a.Yakou.Sequence;
            screen.EndTurn.onClick.Invoke();
            yield return Until(() => !a.Yakou.Busy && a.Yakou.Sequence == beforePass + 1);
            yield return Until(() => b.Yakou.Sequence == a.Yakou.Sequence);
            opponentScreen.EndTurn.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && (int)b.Yakou.State["PriorityPlayerId"] == 0);
            _battle.SetActive(false);
            opponentScreen.EndTurn.onClick.Invoke();
            ActionButton(YakouUiText.Get("ui.yakou.action.resolve_raid"), _opponentBattle).onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && (string)b.Yakou.State["Phase"] == "TurnStart");
            Assert.AreEqual("TurnStart", (string)b.Yakou.State["Phase"]);
            Assert.AreEqual(2, (int)b.Yakou.State["ActivePlayerId"]);
            AssertLegacyResourcesHidden(_opponentBattle);
            Assert.IsTrue(opponentScreen.Effects.Bind("DragVisualRootImage", out RectTransform motionLayer));
            yield return Until(() => motionLayer.GetComponentsInChildren<CardWidget>().Count(widget => widget.IsInFlight) == 2);
            yield return RecordMotionFrames("blocked-raid", 1.36f, CheckMotionCardOwnership(_opponentBattle, motionLayer));
            _battle.SetActive(true);
            opponentScreen.EndTurn.onClick.Invoke();
            ActionButton(YakouUiText.Get("ui.yakou.action.start_turn"), _opponentBattle).onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && (string)b.Yakou.State["Phase"] == "Main");
            yield return Until(() => screen.Effects.ActiveDraws == 1);
            Assert.IsTrue(screen.Effects.Bind("DragVisualRootImage", out RectTransform drawLayer));
            var hiddenDraw = drawLayer.GetComponentsInChildren<CardWidget>().Single();
            Assert.IsTrue(hiddenDraw.Hidden && hiddenDraw.Card == null);
            var secondCards = (JArray)b.Yakou.State["Players"][1]["Hand"];
            int map = (int)secondCards.First(item => (int)item["DefinitionId"] == 3012)["Id"];
            int discard = (int)secondCards.First(item => (int)item["DefinitionId"] != 3012 &&
                (int)item["DefinitionId"] != 2002)["Id"];
            opponentHand.Widgets.Find(widget => widget.Card.Id == map).OnPointerClick(null);
            ActionButton(YakouUiText.Get("ui.yakou.action.paid_spell_cost"), _opponentBattle).onClick.Invoke();
            Assert.IsTrue(opponentUi.Bind("CardSelectionBar", out CardSelectionBar mapCostBar));
            mapCostBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == discard)
                .OnPointerClick(null);
            mapCostBar.ConfirmButton.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && (string)b.Yakou.State?["Phase"] == "SpellResponse");
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            yield return Send(a, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            yield return Send(b, new JObject { ["Type"] = "PassSpellResponse" });
            yield return Until(() => !b.Yakou.Busy && (string)b.Yakou.State["PendingSelection"]?["Operation"] == "LookAndChoose");
            Assert.AreEqual(3, ((JArray)b.Yakou.State["PendingSelection"]["CandidateCards"]).Count);
            yield return Until(() => a.Yakou.Sequence == b.Yakou.Sequence);
            Assert.IsNull(a.Yakou.State["PendingSelection"]);
            b.DisconnectNetwork();
            b.ReconnectNetwork();
            yield return Until(() => b.Yakou.Bound && (string)b.Yakou.State?["PendingSelection"]?["Operation"] == "LookAndChoose");
            opponentUi.SendMessage("Refresh");
            Assert.AreEqual("메인", opponentScreen.PhaseLabel.text);
            Assert.IsTrue(opponentUi.Bind("TurnOwnerText", out TMP_Text chooseBanner));
            Assert.AreEqual("효과 선택", chooseBanner.text);
            Assert.IsTrue(opponentUi.Bind("YakouActionGuide", out TMP_Text selectionStatus));
            Assert.IsEmpty(selectionStatus.text);
            Assert.IsTrue(responseBar.Bind("SelectionTitle", out TMP_Text targetTitle));
            Assert.AreEqual(BattleText.Get("ui.selection.targets_exact", 1), targetTitle.text);
            Assert.IsTrue(responseBar.Bind("SelectionCount", out TMP_Text targetCount));
            Assert.AreEqual("0 / 1 선택됨", targetCount.text);
            Assert.AreEqual("대상 선택", opponentScreen.EndTurn.GetComponentInChildren<TMP_Text>().text);
            Assert.IsFalse(opponentScreen.EndTurn.interactable);
            Assert.IsFalse(opponentHand.gameObject.activeSelf);
            responseBar.ToggleVisibility();
            Assert.IsTrue(opponentHand.gameObject.activeSelf);
            responseBar.ToggleVisibility();
            Assert.IsFalse(opponentHand.gameObject.activeSelf);
            _battle.SetActive(false);
            yield return Capture("05-selection-korean");
            yield return RecordMotionFrames("polish-effect", 4f);
            _battle.SetActive(true);
            var revealed = b.Yakou.State["PendingSelection"]["CandidateCards"][0];
            string revealedName = CardLibrary.LoadYakouResources().Find((int)revealed["DefinitionId"]).Name;
            int revealedId = (int)revealed["Id"];
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == revealedId)
                .OnPointerClick(null);
            responseBar.ConfirmButton.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && b.Yakou.State["PendingSelection"] == null);
            Assert.IsTrue(((JArray)b.Yakou.State["Players"][1]["Hand"]).Any(item => (int)item["Id"] == revealedId));
            int necromancer = (int)b.Yakou.State["Players"][1]["Hand"].First(item => (int)item["DefinitionId"] == 2002)["Id"];
            opponentHand.Widgets.Find(widget => widget.Card.Id == necromancer).OnPointerClick(null);
            ActionButton(YakouUiText.Get("ui.yakou.action.summon", YakouUiText.Method("Necromancy")), _opponentBattle).onClick.Invoke();
            _battle.SetActive(false);
            Assert.IsFalse(opponentHand.gameObject.activeSelf);
            Assert.IsEmpty(selectionStatus.text);
            Assert.AreEqual("비용 선택", opponentScreen.EndTurn.GetComponentInChildren<TMP_Text>().text);
            Assert.IsFalse(opponentScreen.EndTurn.interactable);
            Assert.IsTrue(responseBar.Bind("SelectionViewport", out RectMask2D costViewport));
            Assert.IsTrue(responseBar.Scroll.horizontal);
            Assert.Greater(costViewport.softness.x, 0);
            yield return Capture("alpha01-necromancy-cost-selection");
            yield return RecordMotionFrames("polish-cost", 5f);
            _battle.SetActive(true);
            var summon = ((JArray)b.Yakou.State["Players"][1]["SummonChoices"])
                .First(item => (int)item["CardId"] == necromancer && (string)item["Method"] == "Necromancy");
            int material = (int)summon["Candidates"][0];
            Assert.IsTrue(opponentUi.Bind("YourGraveyardImage", out CardZoneView opponentGrave));
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == material)
                .OnPointerClick(null);
            long beforeCostReconnect = b.Yakou.Sequence;
            Assert.IsTrue(((JArray)b.Yakou.State["Players"][1]["Graveyard"])
                .Any(item => (int)item["Id"] == material));
            b.DisconnectNetwork();
            b.ReconnectNetwork();
            yield return Until(() => b.Yakou.Bound && b.Yakou.State != null);
            Assert.AreEqual(beforeCostReconnect, b.Yakou.Sequence,
                "Unsubmitted necromancy costs must not alter the server state");
            opponentHand.Widgets.Find(widget => widget.Card.Id == necromancer).OnPointerClick(null);
            ActionButton(YakouUiText.Get("ui.yakou.action.summon", YakouUiText.Method("Necromancy")), _opponentBattle).onClick.Invoke();
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == material)
                .OnPointerClick(null);
            responseBar.ConfirmButton.onClick.Invoke();
            int slot = (int)summon["AvailableSlots"][0];
            Assert.IsTrue(opponentUi.Bind("YakouFieldSlot" + (slot + 1), out Button necromancySlot));
            necromancySlot.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && b.Yakou.State["PendingSelection"] != null);
            yield return RecordMotionFrames("necromancy-ownership", 1.05f, CheckMotionCardOwnership(_opponentBattle, motionLayer));
            Assert.AreEqual(0, (int)b.Yakou.State["PendingSelection"]["MinCount"]);
            Assert.IsEmpty(responseBar.Draft.Selected);
            Assert.IsTrue(responseBar.ConfirmButton.interactable, "Optional salvage lets the player submit an empty choice");
            int target = (int)b.Yakou.State["PendingSelection"]["Candidates"][0];
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == target)
                .OnPointerClick(null);
            b.DisconnectNetwork();
            b.ReconnectNetwork();
            yield return Until(() => b.Yakou.Bound && b.Yakou.State?["PendingSelection"] != null);
            Assert.IsNull(a.Yakou.State["PendingSelection"]);
            responseBar.GetComponentsInChildren<CardWidget>(true)
                .First(widget => widget.gameObject.activeInHierarchy && widget.Card?.Id == target)
                .OnPointerClick(null);
            responseBar.ConfirmButton.onClick.Invoke();
            yield return Until(() => !b.Yakou.Busy && b.Yakou.State["PendingSelection"] == null);
            Assert.IsTrue(((JArray)b.Yakou.State["Players"][1]["Hand"]).Any(item => (int)item["Id"] == target));
            _battle.SetActive(false);
            _opponentBattle.SetActive(false);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/BattleScene.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            var battleScene = SceneManager.GetSceneByPath("Assets/Scenes/BattleScene.unity");
            Assert.IsTrue(battleScene.IsValid());
            var sceneBattle = battleScene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<BattlePresenter>(true)).FirstOrDefault();
            Assert.IsNotNull(sceneBattle);
            var sceneYakou = sceneBattle.GetComponent<YakouBattlePresenter>();
            Assert.IsNotNull(sceneYakou);
            Assert.IsFalse(sceneBattle.enabled);
            yield return null;
            Assert.IsTrue(sceneYakou.Bind("YourHandImage", out CardZoneView sceneHand));
            Assert.IsTrue(sceneHand.Widgets.All(widget => widget.ArtworkImage.sprite ==
                Resources.Load<Sprite>("YakouCardSprite/CardSprite_" + widget.Card.DefinitionId)));
            Assert.IsTrue(sceneYakou.Bind("OpponentHandImage", out CardZoneView sceneEnemyHand));
            Assert.IsTrue(sceneEnemyHand.Widgets.TrueForAll(widget => widget.Hidden && widget.Card == null));
            Assert.IsTrue(sceneYakou.Bind("OwnFieldImage", out CardZoneView sceneField));
            var sceneCard = sceneField.Widgets.FirstOrDefault();
            if (sceneCard != null)
            {
                sceneCard.OnPointerClick(null);
                Assert.IsTrue(sceneYakou.Bind("CardInspectorImage", out CardDetailView sceneDetail));
                Assert.IsTrue(sceneDetail.Bind("ArtworkImage", out AspectFillImage sceneDetailArt));
                Assert.AreSame(sceneCard.ArtworkImage.sprite, sceneDetailArt.sprite);
            }
            yield return Capture("06-authored-battle-scene");
            yield return SceneManager.UnloadSceneAsync(battleScene);
            b.Yakou.Leave();
            yield return Until(() => a.Yakou.MatchId == null && b.Yakou.MatchId == null);
        }

        [UnityTest]
        public IEnumerator AuthoredRaidChainDimsFizzledLinkAndCleansUp()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Battle/BattleScreen.prefab");
            Assert.IsTrue(prefab.Bind("YakouChainResolution", out YakouChainResolutionView template));
            _battle = Object.Instantiate(template.gameObject);
            var view = _battle.GetComponent<YakouChainResolutionView>();
            JObject Link(int id, int definition, string result) => new JObject
            {
                ["Result"] = result,
                ["Card"] = new JObject
                {
                    ["Id"] = id,
                    ["DefinitionId"] = definition,
                    ["CardType"] = 1,
                    ["Attack"] = 0,
                    ["Hp"] = 0,
                    ["MaxHp"] = 0,
                },
            };

            view.Play(new JArray(Link(1, 3018, "Resolved"), Link(2, 4017, "Fizzled")));
            Assert.IsTrue(view.Bind("ChainSlot1", out CanvasGroup fizzled));
            Assert.IsTrue(view.Bind("ChainSlot2", out CanvasGroup resolved));
            yield return Until(() => !resolved.gameObject.activeSelf && fizzled.gameObject.activeSelf);
            yield return Until(() => Mathf.Approximately(fizzled.alpha, .3f));
            yield return Until(() => !_battle.activeSelf);
        }

        private Button ActionButton(string text, GameObject root = null)
        {
            foreach (var button in (root != null ? root : _battle).GetComponentsInChildren<Button>(true))
            {
                var label = button.GetComponentInChildren<TMP_Text>();
                if (button != (root != null ? root : _battle).GetComponent<BattlePresenter>().EndTurn &&
                    button.gameObject.activeInHierarchy && label != null && label.text == text)
                {
                    return button;
                }
            }
            Assert.Fail("Missing battle action: " + text);
            return null;
        }

        private static void AssertLegacyResourcesHidden(GameObject screen)
        {
            Assert.IsTrue(screen.transform.Bind("EnemyYokaiPanelImage", out RectTransform enemy));
            Assert.IsTrue(screen.transform.Bind("SpecialCosts", out BattleSpecialCostsView own));
            Assert.IsFalse(enemy.gameObject.activeSelf);
            Assert.IsFalse(own.gameObject.activeSelf);
        }

        private static void AssertSlotClearance(YakouBattlePresenter presenter, CardDetailView dock)
        {
            Assert.IsTrue(presenter.Bind("YakouFieldSlot1", out Button firstSlot));
            var dockRect = (RectTransform)dock.transform;
            var slotRect = (RectTransform)firstSlot.transform;
            Assert.AreEqual(373f, dockRect.rect.width, .01f);
            Assert.AreEqual(643f, dockRect.rect.height, .01f);
            Assert.GreaterOrEqual(dock.Rules.fontSize, 21f);
            var right = dockRect.TransformPoint(new Vector3(dockRect.rect.xMax, 0));
            var left = slotRect.TransformPoint(new Vector3(slotRect.rect.xMin, 0));
            var canvas = dock.GetComponentInParent<Canvas>();
            Assert.GreaterOrEqual((left.x - right.x) / canvas.scaleFactor, 20f,
                "The dock needs at least 20 reference-canvas pixels of clearance from the first slot");
        }

        private static Action CheckMotionCardOwnership(GameObject battle, RectTransform flight,
            Action<CardWidget[]> inspect = null)
        {
            var presenter = battle.GetComponent<YakouBattlePresenter>();
            var zones = new[] { "YourHandImage", "OwnFieldImage", "OpponentFieldImage" }.Select(name =>
            {
                Assert.IsTrue(presenter.Bind(name, out CardZoneView zone));
                return zone;
            }).ToArray();
            return () =>
            {
                var visible = zones.SelectMany(zone => zone.Widgets).Concat(flight.GetComponentsInChildren<CardWidget>())
                    .Where(card => card.gameObject.activeInHierarchy && card.Card != null &&
                        card.GetComponent<CanvasGroup>().alpha > .001f).ToArray();
                foreach (var group in visible.GroupBy(card => card.Card.Id))
                {
                    Assert.AreEqual(1, group.Count(), $"Instance {group.Key} has multiple visible card renderers");
                }
                inspect?.Invoke(visible);
            };
        }

        private static IEnumerator RecordMotionFrames(string name, float seconds, Action inspect = null)
        {
            string output = Environment.GetEnvironmentVariable("PROJECTC_YAKOU_MOTION_FRAMES");
            string clipFilter = Environment.GetEnvironmentVariable("PROJECTC_CAPTURE_MOTION_ONLY");
            bool capture = !string.IsNullOrEmpty(output) && !Application.isBatchMode &&
                (string.IsNullOrEmpty(clipFilter) || clipFilter.Split(',').Contains(name));
            if (!capture && inspect == null)
            {
                yield break;
            }
            const int framesPerSecond = 30;
            string folder = capture ? Path.Combine(output, name) : null;
            if (capture)
            {
                Directory.CreateDirectory(folder);
            }
            bool recordAudio = capture && Environment.GetEnvironmentVariable("PROJECTC_CAPTURE_AUDIO") == "1"
                && AudioRenderer.Start();
            int previousCaptureRate = Time.captureFramerate;
            if (recordAudio)
            {
                // AudioRenderer steps its DSP clock from captureFramerate, so PCM
                // sample counts line up with the rendered 30 Hz image sequence.
                Time.captureFramerate = framesPerSecond;
            }
            var audio = recordAudio ? new MemoryStream() : null;
            int channels = AudioSettings.GetConfiguration().speakerMode switch
            {
                AudioSpeakerMode.Mono => 1,
                AudioSpeakerMode.Quad => 4,
                AudioSpeakerMode.Surround => 5,
                AudioSpeakerMode.Mode5point1 => 6,
                AudioSpeakerMode.Mode7point1 => 8,
                _ => 2,
            };
            int rate = AudioSettings.outputSampleRate;
            float start = Time.realtimeSinceStartup;
            int inspected = 0;
            try
            {
                for (int index = 0; index < Mathf.CeilToInt(seconds * framesPerSecond); ++index)
                {
                    if (capture)
                    {
                        yield return new WaitForEndOfFrame();
                        if (recordAudio)
                        {
                            using var samples = new Unity.Collections.NativeArray<float>(
                                AudioRenderer.GetSampleCountForCaptureFrame() * channels, Unity.Collections.Allocator.Temp);
                            AudioRenderer.Render(samples);
                            for (int sample = 0; sample < samples.Length; ++sample)
                            {
                                short pcm = (short)Mathf.RoundToInt(Mathf.Clamp(samples[sample], -1, 1) * short.MaxValue);
                                audio.WriteByte((byte)pcm);
                                audio.WriteByte((byte)(pcm >> 8));
                            }
                        }
                        var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes(Path.Combine(folder, $"{index:000}.jpg"), screenshot.EncodeToJPG(85));
                        Object.Destroy(screenshot);
                    }
                    inspect?.Invoke();
                    ++inspected;
                    float next = start + (float)(index + 1) / framesPerSecond;
                    while (!recordAudio && Time.realtimeSinceStartup < next)
                    {
                        yield return null;
                        inspect?.Invoke();
                        ++inspected;
                    }
                }
            }
            finally
            {
                if (recordAudio)
                {
                    AudioRenderer.Stop();
                    Time.captureFramerate = previousCaptureRate;
                    using var wav = new BinaryWriter(File.Create(Path.Combine(folder, "GameAudio.wav")));
                    wav.Write(new[] { 'R', 'I', 'F', 'F' });
                    wav.Write((int)(audio.Length + 36));
                    wav.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                    wav.Write(16);
                    wav.Write((short)1);
                    wav.Write((short)channels);
                    wav.Write(rate);
                    wav.Write(rate * channels * 2);
                    wav.Write((short)(channels * 2));
                    wav.Write((short)16);
                    wav.Write(new[] { 'd', 'a', 't', 'a' });
                    wav.Write((int)audio.Length);
                    audio.Position = 0;
                    audio.CopyTo(wav.BaseStream);
                    audio.Dispose();
                }
            }
            if (inspect != null)
            {
                UnityEngine.Debug.Log($"Motion ownership {name}: {inspected} samples");
            }
        }

        private static IEnumerator Capture(string name)
        {
            string directory = Environment.GetEnvironmentVariable("PROJECTC_YAKOU_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory) || Application.isBatchMode)
            {
                yield break;
            }
            yield return new WaitForEndOfFrame();
            var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, name + ".png"), screenshot.EncodeToPNG());
            Object.Destroy(screenshot);
        }

        private static IEnumerator Send(MultiplayerDebugScreen client, JObject command)
        {
            long sequence = client.Yakou.Sequence;
            client.Yakou.Command(command);
            yield return Until(() => !client.Yakou.Busy);
            Assert.AreEqual(sequence + 1, client.Yakou.Sequence, client.Yakou.Error);
        }

        private static IEnumerator Until(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!condition())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "Yakou network condition timed out at line " + line);
                yield return null;
            }
        }
    }
}
#endif
