#if UNITY_EDITOR
using System;
using System.Collections;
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
            yield return RecordMotionFrames("alpha02-summon", .83f);
            yield return Until(() => effects.ActiveSummons == 0);
            Assert.AreEqual(1, summoned.GetComponent<CanvasGroup>().alpha);
            Assert.IsEmpty(motionLayer.GetComponentsInChildren<CardWidget>());
            AssertLegacyResourcesHidden(_battle);
            yield return Capture("alpha02-local-summoned-field");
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
            Assert.AreEqual("HandSpellFrame", spellFrame.sprite.name);
            Assert.IsTrue(selectedCard.Bind("CardFrameImage", out Image monsterFrame));
            Assert.AreEqual("HandCardFrame", monsterFrame.sprite.name);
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
            Assert.IsTrue(field.Widgets[0].Title.gameObject.activeInHierarchy);
            Assert.IsTrue(yakou.Bind("YakouActionGuide", out TMP_Text battleStatus));
            Assert.AreEqual(YakouUiText.Phase("Main"), screen.PhaseLabel.text);
            Assert.AreEqual(((int)a.Yakou.State["TurnNumber"]).ToString(), screen.TurnLabel.text);
            Assert.IsTrue(yakou.Bind("TimerText", out TMP_Text turnBadge));
            Assert.AreEqual(screen.TurnLabel.text, turnBadge.text);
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
            _battle.SetActive(false);
            yield return Capture("alpha01-defense-assignment");
            yield return RecordMotionFrames("polish-defense", 5f);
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
            yield return RecordMotionFrames("polish-choose-response", 5f);
            _battle.SetActive(true);
            long browseSequence = b.Yakou.Sequence;
            responseBar.ToggleVisibility();
            Assert.IsTrue(responseBar.Hidden);
            Assert.IsTrue(opponentUi.Bind("OwnGraveBrowseButton", out Button browseGrave));
            browseGrave.onClick.Invoke();
            Assert.IsTrue(opponentUi.Bind("CardGalleryImage", out CardGalleryView responseGallery));
            Assert.IsTrue(responseGallery.gameObject.activeSelf && !responseGallery.Choosing);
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
            yield return RecordMotionFrames("blocked-raid", 5f);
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
            yield return Send(a, new JObject { ["Type"] = "PassSpellResponse" });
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
            Assert.AreEqual(720f, dockRect.rect.width, .01f);
            Assert.That(dockRect.rect.height, Is.InRange(368f, 414f));
            Assert.GreaterOrEqual(dock.Rules.fontSize, 32f);
            var right = dockRect.TransformPoint(new Vector3(dockRect.rect.xMax, 0));
            var left = slotRect.TransformPoint(new Vector3(slotRect.rect.xMin, 0));
            var canvas = dock.GetComponentInParent<Canvas>();
            Assert.GreaterOrEqual((left.x - right.x) / canvas.scaleFactor, 20f,
                "The dock needs at least 20 reference-canvas pixels of clearance from the first slot");
        }

        private static IEnumerator RecordMotionFrames(string name, float seconds)
        {
            string output = Environment.GetEnvironmentVariable("PROJECTC_YAKOU_MOTION_FRAMES");
            if (string.IsNullOrEmpty(output) || Application.isBatchMode)
            {
                yield break;
            }
            const int framesPerSecond = 30;
            string folder = Path.Combine(output, name);
            Directory.CreateDirectory(folder);
            float start = Time.realtimeSinceStartup;
            for (int index = 0; index < Mathf.CeilToInt(seconds * framesPerSecond); ++index)
            {
                yield return new WaitForEndOfFrame();
                var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(folder, $"{index:000}.jpg"), screenshot.EncodeToJPG(85));
                Object.Destroy(screenshot);
                float next = start + (float)(index + 1) / framesPerSecond;
                while (Time.realtimeSinceStartup < next)
                {
                    yield return null;
                }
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
