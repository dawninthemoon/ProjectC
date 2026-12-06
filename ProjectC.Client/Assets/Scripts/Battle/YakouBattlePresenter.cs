using System;
using System.Collections.Generic;
using System.Linq;
using Game.Utils;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    // The legacy CardView is used only as input to shared card rendering. Rules,
    // choices and phase transitions remain in the server's Yakou snapshot.
    public sealed partial class YakouBattlePresenter : MonoBehaviour
    {
        private YakouSessionClient _session;
        private CardZoneView _hand, _ownField, _enemyField, _enemyHand, _ownGrave, _enemyGrave;
        private PlayerPanelView _ownPlayer, _enemyPlayer;
        private CardDetailView _detail;
        private CardGalleryView _gallery;
        private CardSelectionBar _responseBar;
        private YakouChainResolutionView _chainResolution;
        private DefenseAssignmentView _defense;
        private readonly Dictionary<string, JObject> _responseChoices = new Dictionary<string, JObject>();
        private string _responseRequestId;
        private string[] _browseSelection = Array.Empty<string>();
        private float _browseScroll;
        private bool _browsingResponse;
        private ContextActionView _actions;
        private BattlePresenter _screen;
        private BattleLogView _log;
        private BattleTurnHudView _turnHud;
        private BattleReferenceHud _referenceHud;
        private TurnFrameGlow _turnFrame;
        private TMP_Text _feedback;
        private TMP_Text _turnNumberBadge;
        private JObject _sampledClockState;
        private double _clockReceivedAt;

        private string _feedbackMessage;
        private int _hoveredInspection;
        private bool _transientInspection;
        private long _closeInspectionAfter = -1;
        private RectTransform _turnArrow;
        private TMP_Text _ownDeckCount, _enemyDeckCount, _ownGraveCount, _enemyGraveCount, _ownExileCount, _enemyExileCount;
        private JObject _state;
        private JObject _summonChoice;
        private string _choiceMode;
        private int _manifestSource;
        private int _pendingSecondary;
        private Button[] _fieldSlotButtons;
        private CardWidget _slotGhost;
        private int _hoveredSlot = -1;
        private readonly Color _slotReady = new Color(1, .88f, .66f, .78f);
#if UNITY_EDITOR
        private bool _previewIdleSlots;
#endif
        private readonly HashSet<int> _materials = new HashSet<int>();
        private int _selected;
        private string _responseType, _responseSelection;
        private JObject _responseOption;
        private int _responseCard, _responseTarget, _responseReplacement, _responseSecondary;
        private int _pendingTarget;
        private readonly HashSet<int> _pendingTargets = new HashSet<int>();
        private readonly HashSet<int> _responseCosts = new HashSet<int>();
        private RectTransform _lineRoot;
        private DefenseBezierGraphic _lineTemplate;
        private readonly Dictionary<int, DefenseBezierGraphic> _defenseLines = new Dictionary<int, DefenseBezierGraphic>();
        private long _sequence = -1;
        private long _loggedSequence = -1;
        private JObject _previousPublicState;
        private const int YakouFieldSlotCount = 5;
        private const int PaidMapSpellDefinitionId = 3012;

        private void Awake()
        {
            _screen = GetComponent<BattlePresenter>();
            _session = ClientApp.Instance.Network.Yakou;
            ClientAudio.Shared.SetMusic(MusicCue.Battle);
            _turnHud = GetComponentInChildren<BattleTurnHudView>(true);
            _referenceHud = GetComponent<BattleReferenceHud>();
            _referenceHud?.BindActions(BeginRaidFromHud, ManifestFromHud);
            _turnFrame = GetComponentInChildren<TurnFrameGlow>(true);
            var legacyLog = GetComponentInChildren<BattleLogView>(true);
            if (legacyLog != null)
            {
                _log = legacyLog;
                _log.InitializeYakou(_screen, () => _session.Seat);
                _log.enabled = true;
            }
            if (!this.Bind("YourHandImage", out _hand) || !this.Bind("OwnFieldImage", out _ownField)
                || !this.Bind("OpponentFieldImage", out _enemyField) || !this.Bind("OpponentHandImage", out _enemyHand)
                || !this.Bind("YourGraveyardImage", out _ownGrave) || !this.Bind("OpponentGraveyardImage", out _enemyGrave)
                || !this.Bind("OwnPlayerImage", out _ownPlayer) || !this.Bind("EnemyPlayerImage", out _enemyPlayer)
                || !this.Bind("CardInspectorImage", out _detail) || !this.Bind("ContextActionImage", out _actions)
                || !this.Bind("CardGalleryImage", out _gallery)
                || !this.Bind("DefenseAssignment", out _defense)
                || !this.Bind("YakouDefenseLines", out _lineRoot)
                || !this.Bind("YakouDefenseLineTemplate", out _lineTemplate)
                || !this.Bind("YakouChainResolution", out _chainResolution)
                || !this.Bind("YakouActionGuide", out _feedback)
                || !this.Bind("TurnArrowImage", out _turnArrow)
                || !this.Bind("TimerText", out _turnNumberBadge)
                || !this.Bind("OwnDeckCountText", out _ownDeckCount) || !this.Bind("EnemyDeckCountText", out _enemyDeckCount)
                || !this.Bind("OwnGraveCountText", out _ownGraveCount) || !this.Bind("EnemyGraveCountText", out _enemyGraveCount)
                || !this.Bind("OwnExileCountText", out _ownExileCount) || !this.Bind("EnemyExileCountText", out _enemyExileCount)
                || _screen.EndTurn == null)
            {
                throw new InvalidOperationException("Yakou battle requires the existing battle card, player and action views.");
            }
            _actions.gameObject.SetActive(false);
            _chainResolution.UseDetail(_detail);
            _gallery.InitializeYakou(_hand.CardPrefab, _detail, InspectGalleryCard,
                RestoreResponseSelection, ResponseVisibilityChanged);
            _responseBar = _gallery.SelectionBar;
            _fieldSlotButtons = new Button[YakouFieldSlotCount];
            for (int index = 0; index < _fieldSlotButtons.Length; ++index)
            {
                if (!_ownField.Bind("YakouFieldSlot" + (index + 1), out _fieldSlotButtons[index]))
                {
                    throw new InvalidOperationException("BattleScreen requires five authored Yakou field slot buttons.");
                }
                int slot = index;
                var hover = _fieldSlotButtons[index].GetComponent<BattleSlotHover>();
                if (hover == null)
                {
                    throw new InvalidOperationException("Yakou field slots require authored pointer bindings.");
                }
                hover.Changed = entered => SetSlotHover(slot, entered);
                _fieldSlotButtons[index].onClick.AddListener(() => ChooseFieldSlot(slot));
                _fieldSlotButtons[index].gameObject.SetActive(false);
            }
            _screen.PhaseLabel.enableAutoSizing = true;
            if (_referenceHud == null)
            {
                _screen.PhaseLabel.fontSizeMin = 13;
                _screen.PhaseLabel.fontSizeMax = 26;
            }
            if (this.Bind("OwnCaptionText", out TMP_Text ownCaption))
            {
                ownCaption.text = YakouUiText.Get("ui_battle_my_graveyard");
            }
            if (this.Bind("EnemyCaptionText", out TMP_Text enemyCaption))
            {
                enemyCaption.text = YakouUiText.Get("ui_battle_opponent_graveyard");
            }
            if (_screen.ResultLeave != null)
            {
                _screen.ResultLeave.GetComponentInChildren<TMP_Text>().text = YakouUiText.Get("ui.yakou.action.return_lobby");
            }
            // GameCore's resource bar expects a maximum absent from Yakou snapshots.
            GetComponentInChildren<BattleHudView>(true).UseResourceCrestsOnly();
            _screen.Effects?.ResetFeedback();
            _detail.Show(null);
            _screen.EndTurn.onClick.AddListener(PrimaryActions);
            if (_screen.LogToggle != null && _log != null)
            {
                _screen.LogToggle.onClick.AddListener(_log.Toggle);
            }
            if (this.Bind("OwnExileBrowseButton", out Button ownExile))
            {
                ownExile.onClick.AddListener(() => ShowExile(true, ownExile.transform.position));
            }
            if (this.Bind("EnemyExileBrowseButton", out Button enemyExile))
            {
                enemyExile.onClick.AddListener(() => ShowExile(false, enemyExile.transform.position));
            }
            if (this.Bind("OwnGraveBrowseButton", out Button ownGrave))
            {
                ownGrave.onClick.AddListener(() => BrowseResponseZone(true, false));
            }
            if (this.Bind("EnemyGraveBrowseButton", out Button enemyGrave))
            {
                enemyGrave.onClick.AddListener(() => BrowseResponseZone(false, false));
            }
            if (_screen.ResultLeave != null)
            {
                _screen.ResultLeave.onClick.AddListener(() => _session.Leave());
            }
            if (_screen.Resync != null)
            {
                _screen.Resync.onClick.AddListener(Resync);
            }
            if (_screen.LobbyToggle != null)
            {
                _screen.LobbyToggle.onClick.AddListener(() => ClientApp.Instance.Navigate("LobbyScene"));
            }
            _session.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (_chainResolution != null)
            {
                StopBattleMotion();
                ClearInspection();
                HideFieldSlots();
            }
        }

        private void OnDestroy()
        {
            if (_session != null)
            {
                _session.Changed -= Refresh;
            }
        }

        private string _phaseLanguage;

        private void LocalizePhase(string phase)
        {
            _phaseLanguage = CardPresentation.Library.Localization.Language;
            _screen.PhaseLabel.text = YakouUiText.Phase(phase);
        }

        private void LateUpdate()
        {
            if (_state != null && _phaseLanguage != CardPresentation.Library.Localization.Language)
            {
                LocalizePhase((string)_state["Phase"]);
            }
            RenderTurnClock();
            RenderPrimaryAvailability();
            foreach (var line in _defenseLines.Values)
            {
                line.gameObject.SetActive(false);
            }
            if (_defense.IsOpen)
            {
                return;
            }
            if (_state == null || (_state["Attacks"] is not JArray attacks))
            {
                return;
            }
            foreach (var attack in attacks)
            {
                int attacker = (int)attack["AttackerId"];
                int blocker = (int)attack["BlockerId"];
                var attacking = _ownField.Widgets.Concat(_enemyField.Widgets).FirstOrDefault(widget => widget.Card?.Id == attacker);
                var defending = _ownField.Widgets.Concat(_enemyField.Widgets).FirstOrDefault(widget => widget.Card?.Id == blocker);
                if (attacking == null || defending == null)
                {
                    continue;
                }
                if (!_defenseLines.TryGetValue(attacker, out var line))
                {
                    line = Instantiate(_lineTemplate, _lineRoot);
                    line.name = "YakouDefenseLink" + attacker;
                    _defenseLines.Add(attacker, line);
                }
                line.gameObject.SetActive(true);
                line.SetEndpoints(attacking.WorldCenter, defending.WorldCenter);
            }
        }

        internal static CardView Card(JToken item)
        {
            if (item == null || item.Type == JTokenType.Null)
            {
                return null;
            }
            return new CardView
            {
                Yakou = true,
                Id = (int)item["Id"],
                DefinitionId = (int)item["DefinitionId"],
                CardType = (int?)item["CardType"] ?? 0,
                Attack = (int?)item["Attack"] ?? 0,
                Hp = (int?)item["Hp"] ?? 0,
                MaxHp = (int?)item["MaxHp"] ?? 0,
                YakouCountdown = (int?)item["AttackCounter"] ?? -1,
            };
        }

        private static CardView[] Cards(JToken value)
        {
            return (value as JArray ?? new JArray()).Select(Card).Where(card => card != null).ToArray();
        }

        private void RenderTurnClock()
        {
            if (_state == null)
            {
                return;
            }
            if (!ReferenceEquals(_sampledClockState, _state))
            {
                _sampledClockState = _state;
                _clockReceivedAt = Time.realtimeSinceStartupAsDouble;
            }
            var clock = _state["TurnClock"];
            int active = (int)_state["ActivePlayerId"];
            bool running = (bool?)clock?["Running"] == true && (int?)clock?["Owner"] == active;
            double remaining = running ? Math.Max(0, (double)clock["RemainingMs"] / 1000 -
                (Time.realtimeSinceStartupAsDouble - _clockReceivedAt)) : 0;
            _turnNumberBadge.text = running ? BattleTurnHudView.FormatTimer((int)Math.Ceiling(remaining)) : "--:--";
            _turnHud?.Render((int)_state["TurnNumber"], active, running, remaining, _session.Seat, true,
                (string)_state["Phase"] == "Finished", _state["PendingSelection"] != null,
                (double?)clock?["DurationMs"] / 1000 ?? 0);
        }

        private void RenderZoneCounts(JObject snapshot)
        {
            if (snapshot?["Players"] is not JArray players)
            {
                return;
            }
            foreach (var player in players)
            {
                bool own = (int)player["PlayerId"] == _session.Seat;
                (own ? _ownDeckCount : _enemyDeckCount).text = (string)player["DeckCount"];
                (own ? _ownGraveCount : _enemyGraveCount).text = ((JArray)player["Graveyard"]).Count.ToString();
            }
        }

        private void Refresh()
        {
            if (string.IsNullOrEmpty(_session.MatchId))
            {
                StopBattleMotion();
                ClientApp.Instance.Navigate("LobbyScene");
                return;
            }
            bool newSnapshot = _session.Sequence != _sequence;
            var before = _state;
            // Only broadcasts for accepted commands carry BattleEvents, including an empty array.
            var events = _session.State?["BattleEvents"] as JArray;
            bool continuous = newSnapshot && _session.Bound && before != null && events != null &&
                _session.Sequence == _sequence + 1 && isActiveAndEnabled;
            if (!_session.Bound || (newSnapshot && !continuous))
            {
                StopBattleMotion();
            }
            var motion = continuous ? events : null;
            var origins = motion != null ? CaptureMotionOrigins() : null;
            if (motion != null)
            {
                QueueFieldChanges(motion);
            }
            if (newSnapshot)
            {
                var next = _session.State;
                if (_state == null || next == null || _choiceMode != null || _transientInspection ||
                    _closeInspectionAfter == _sequence ||
                    (string)_state["Phase"] != (string)next["Phase"] ||
                    (int?)_state["PriorityPlayerId"] != (int?)next["PriorityPlayerId"] ||
                    (int?)_state["ActivePlayerId"] != (int?)next["ActivePlayerId"])
                {
                    ClearInspection();
                }
                _closeInspectionAfter = -1;
                _sequence = _session.Sequence;
                _summonChoice = null;
                _choiceMode = null;
                HideFieldSlots();
                _defense.Close();
                _materials.Clear();
                _responseType = null;
                _responseOption = null;
                _responseSelection = null;
                _responseCosts.Clear();
                _pendingTarget = 0;
                _pendingTargets.Clear();
                _feedbackMessage = null;
                _actions.gameObject.SetActive(false);
                _responseRequestId = null;
                _browsingResponse = false;
                _gallery.Close();
            }
            _state = _session.State;
            if (!_session.Bound)
            {
                ClearInspection();
                HideFieldSlots();
            }
            else if (!newSnapshot && !_session.Busy && !string.IsNullOrEmpty(_session.Error))
            {
                _closeInspectionAfter = -1;
            }
            if (newSnapshot && _session.Bound && _state != null &&
                (_selected != 0 || _hoveredInspection != 0))
            {
                RefreshInspectedCard();
            }
            if (!_session.Bound && _choiceMode != null &&
                _state?["PendingSelection"] == null)
            {
                CancelLocalChoice();
            }
            if (_state == null)
            {
                _previousPublicState = null;
                _loggedSequence = -1;
                _summonChoice = null;
                _choiceMode = null;
                HideFieldSlots();
                _defense.Close();
                _materials.Clear();
                _responseType = null;
                _responseOption = null;
                _responseSelection = null;
                _responseCosts.Clear();
                _pendingTarget = 0;
                _pendingTargets.Clear();
                _actions.gameObject.SetActive(false);
                _responseRequestId = null;
                _browsingResponse = false;
                _gallery.Close();
                foreach (var zone in new[] { _hand, _ownField, _enemyField, _enemyHand, _ownGrave, _enemyGrave })
                {
                    zone.Render(null, 0, false, 0, false, null, null, null);
                }
                _detail.Show(null);
                _ownPlayer.RenderResources(null);
                _enemyPlayer.RenderResources(null);
                ShowFeedback(!string.IsNullOrEmpty(_session.Error)
                    ? YakouUiText.Error(_session.Error) : YakouUiText.Get("ui.yakou.status.wait_snapshot"));
                _screen.EndTurn.interactable = false;
                _referenceHud?.SetActionAvailability(false, false);
                return;
            }
            if (_log != null && _session.Sequence != _loggedSequence)
            {
                _log.SetYakouTurn((int)_state["TurnNumber"]);
                if (_previousPublicState != null)
                {
                    LogPublicChanges(_previousPublicState, _state);
                }
                _previousPublicState = (JObject)_state.DeepClone();
                _loggedSequence = _session.Sequence;
            }
            var players = (JArray)_state["Players"];
            var own = players.First(player => (int)player["PlayerId"] == _session.Seat);
            var enemy = players.First(player => (int)player["PlayerId"] != _session.Seat);
            _hand.Render(Cards(own["Hand"]), 0, false, _selected, false, ClickCard, Hover, Unhover);
            _ownField.Render(Cards(own["FieldSlots"]), 0, false, _selected, false, ClickCard, Hover, Unhover);
            _enemyField.Render(Cards(enemy["FieldSlots"]), 0, false, _selected, false, ClickCard, Hover, Unhover);
            ArrangeField(_ownField, (JArray)own["FieldSlots"], "own");
            ArrangeField(_enemyField, (JArray)enemy["FieldSlots"], "enemy");
            _enemyHand.Render(null, (int)enemy["HandCount"], true, 0, false, null, null, null);
            _screen.Effects.BindMotionCards(FindMotionCard);
            _ownGrave.Render(Cards(own["Graveyard"]), 0, false, _selected, false, ClickCard, Hover, Unhover);
            _enemyGrave.Render(Cards(enemy["Graveyard"]), 0, false, _selected, false, ClickCard, Hover, Unhover);
            _ownPlayer.Render(new PlayerView { Life = (int)own["Life"] }, true, false);
            _enemyPlayer.Render(new PlayerView { Life = (int)enemy["Life"] }, false, false);
            RenderFieldChanges();
            _ownPlayer.RenderResources(own["Resources"] as JObject,
                own["Resources"] is JObject ? null : (int?)own["Ki"]);
            _enemyPlayer.RenderResources(enemy["Resources"] as JObject,
                enemy["Resources"] is JObject ? null : (int?)enemy["Ki"]);
            if (motion == null && !_screen.Effects.MotionPlaying)
            {
                RenderZoneCounts(_state);
            }
            _ownExileCount.text = ((JArray)own["Exile"]).Count.ToString();
            _enemyExileCount.text = ((JArray)enemy["Exile"]).Count.ToString();
            _screen.TurnLabel.text = ((int)_state["TurnNumber"]).ToString();
            RenderTurnClock();
            string phase = (string)_state["Phase"];
            LocalizePhase(phase);
            var stack = _state["ResponseStack"] as JArray;
            _screen.EndTurn.interactable = _session.Bound && !_session.Busy;
            _screen.EndTurn.GetComponentInChildren<TMP_Text>().text = YakouUiText.Get("ui.yakou.action.menu");
            bool finished = phase == "Finished";
            if (finished)
            {
                ClientAudio.Shared.PlayResult(_session.MatchId, 1, (int)_state["WinnerPlayerId"], _session.Seat);
            }
            int activeSeat = (int)_state["ActivePlayerId"];
            int prioritySeat = phase == "SpellResponse" || phase == "RaidResponse"
                ? (int)_state["PriorityPlayerId"] : phase == "Finished" ? 0 : activeSeat;
            bool waitingForDefenseOrResponse = phase == "AssignBlockers" ||
                ((phase == "SpellResponse" || phase == "RaidResponse") && prioritySeat != 0);
            _chainResolution.SetInputWindow(waitingForDefenseOrResponse);
            _referenceHud?.Render(_session.Seat, activeSeat, prioritySeat,
                ((JArray)own["Hand"]).Count, (int)enemy["HandCount"]);
            _turnFrame?.SetOpponentTurn((int)_state["ActivePlayerId"] != _session.Seat);
            if (_screen.ResultPanel != null)
            {
                _screen.ResultPanel.SetActive(finished);
                if (finished && _screen.ResultLabel != null)
                {
                    _screen.ResultLabel.text = YakouUiText.Get((int)_state["WinnerPlayerId"] == _session.Seat
                        ? "ui_battle_victory" : "ui_battle_defeat");
                }
                if (_screen.ResultRematch != null)
                {
                    _screen.ResultRematch.gameObject.SetActive(false);
                }
            }
            var selection = _state["PendingSelection"] as JObject;
            _feedbackMessage = null;
            if (selection != null && (string)selection["Status"] == "Unavailable")
            {
                _feedbackMessage = YakouUiText.Get("ui.yakou.status.unsupported_effect");
            }
            else if (!string.IsNullOrEmpty(_session.Error))
            {
                _feedbackMessage = YakouUiText.Error(_session.Error);
            }
            RenderFeedback();
            UpdateHints();
            RenderResponseSelection(stack);
            RenderPendingSelection();
            RenderDefenseAssignment();
#if UNITY_EDITOR
            RenderIdleFieldSlots();
#endif
            RenderHandVisibility();
            RenderPrimaryAvailability();
            RenderFeedback();
            if (motion != null)
            {
                PresentBattleMotion(motion, origins, before);
            }
        }

        private void ShowFeedback(string message)
        {
            _feedbackMessage = message;
            RenderFeedback();
        }

        private void RenderFeedback()
        {
            _feedback.text = _responseBar.Visible && string.IsNullOrEmpty(_session.Error)
                ? string.Empty : _feedbackMessage ?? ActionGuide();
        }

        private string ActionGuide()
        {
            if (_state == null || !_session.Bound || (string)_state["Phase"] == "Finished")
            {
                return string.Empty;
            }
            if (_choiceMode == "SummonSlot" || _choiceMode == "EffectSlot")
            {
                return BattleText.Get("ui.battle.guide.slot") +
                    CostSuffix(_summonChoice?["ResourceCosts"] as JObject);
            }
            return _defense.IsOpen ? BattleText.Get("ui.battle.guide.defend") : string.Empty;
        }

        private bool CanUsePrimary()
        {
            if (_state == null || !_session.Bound || _session.Busy || _browsingResponse)
            {
                return false;
            }
            if (_choiceMode == "SummonSlot" || _choiceMode == "EffectSlot" || _defense.IsOpen)
            {
                return true;
            }
            if (_choiceMode != null || _responseOption != null)
            {
                return false;
            }
            if (_responseType != null)
            {
                return true;
            }
            string phase = (string)_state["Phase"];
            bool ownTurn = (int)_state["ActivePlayerId"] == _session.Seat;
            int priority = (int)_state["PriorityPlayerId"];
            bool alphaPending = _state["CatalogVersion"] != null && (int?)_state["PendingEffectCount"] > 0;
            return phase == "Main" || phase == "TurnStart" ? ownTurn && !alphaPending
                : phase == "SpellResponse" || phase == "RaidResponse"
                    ? priority == _session.Seat || (phase == "RaidResponse" && priority == 0 && !ownTurn &&
                        (int?)_state["PendingDeferredCostCount"] == 0 && !alphaPending)
                    : false;
        }

        private void RenderPrimaryAvailability()
        {
            bool enabled = CanUsePrimary();
            _screen.EndTurn.interactable = enabled;
            RenderReferenceActions();
            _turnArrow.gameObject.SetActive(enabled);
            string phase = (string)_state?["Phase"];
            string label = _choiceMode == "SummonSlot" || _choiceMode == "EffectSlot" ? BattleText.Get("ui_battle_cancel")
                : _defense.IsOpen ? BattleText.Get("ui.defense.confirm")
                : enabled && CanBrowseResponse() && (int)_state["PriorityPlayerId"] == _session.Seat && _responseType == null
                    ? BattleText.Get("ui.selection.pass")
                : enabled && phase == "TurnStart" ? YakouUiText.Get("ui.yakou.action.start_turn")
                : enabled && phase == "RaidResponse" && (int)_state["PriorityPlayerId"] == 0
                    ? YakouUiText.Get("ui.yakou.action.resolve_raid")
                : enabled ? YakouUiText.Get("ui.yakou.action.menu")
                : BattleText.Get(InactivePrimaryLabel());
            _screen.EndTurn.GetComponentInChildren<TMP_Text>().text = label;
        }

        private void RenderReferenceActions()
        {
            if (_referenceHud != null)
            {
                bool mainActions = CanUseReferenceMainActions();
                _referenceHud.SetActionAvailability(mainActions, mainActions && CanManifestSelected());
            }
        }

        private bool CanUseReferenceMainActions()
        {
            return CanUsePrimary() && _choiceMode == null && _responseType == null
                && (string)_state["Phase"] == "Main";
        }

        private bool CanManifestSelected()
        {
            var own = ((JArray)_state["Players"]).First(player => (int)player["PlayerId"] == _session.Seat);
            return own["ManifestChoices"] is JArray choices
                && choices.Any(choice => (int)choice["CardId"] == _selected);
        }

        private void BeginRaidFromHud()
        {
            if (CanUseReferenceMainActions())
            {
                Send("BeginRaid", new JObject());
            }
        }

        private void ManifestFromHud()
        {
            if (CanUseReferenceMainActions() && CanManifestSelected())
            {
                ShowManifestChoices(_selected);
            }
        }

        private string InactivePrimaryLabel()
        {
            if (_choiceMode == "SummonCost" || _responseSelection == "cost")
            {
                return "ui.battle.guide.choose_cost";
            }
            if (_choiceMode == "Manifest")
            {
                return "ui.battle.guide.choose_form";
            }
            if (_choiceMode == "Effect" || _choiceMode == "EffectSecondary" || _responseSelection != null)
            {
                return "ui.battle.guide.choose_target";
            }
            if (_browsingResponse || (_state != null && CanBrowseResponse() &&
                (int)_state["PriorityPlayerId"] == _session.Seat))
            {
                return "ui.battle.guide.choose_response";
            }
            if (_state != null && _session.Bound && !_session.Busy)
            {
                string phase = (string)_state["Phase"];
                int actor = (phase == "SpellResponse" || phase == "RaidResponse")
                    ? (int)_state["PriorityPlayerId"] : (int)_state["ActivePlayerId"];
                if (actor != 0 && actor != _session.Seat)
                {
                    return "ui.battle.guide.wait_button";
                }
            }
            return "ui.battle.guide.processing";
        }

        private void RenderHandVisibility()
        {
            _hand.gameObject.SetActive(!_browsingResponse && !_responseBar.Visible);
        }

        private void InspectCard(CardView card)
        {
            _hoveredInspection = 0;
            _selected = card?.Id ?? 0;
            _transientInspection = false;
            _detail.Show(card);
            RenderReferenceActions();
        }

        private void InspectGalleryCard(CardView card)
        {
            _hoveredInspection = 0;
            _transientInspection = true;
            _detail.Show(card);
        }

        private void ClearInspection()
        {
            InspectCard(null);
        }

        private void RefreshInspectedCard()
        {
            int id = _hoveredInspection != 0 ? _hoveredInspection : _selected;
            if (_state == null || id == 0 || !VisibleCards().TryGetValue(id, out var current))
            {
                ClearInspection();
                return;
            }
            _detail.Show(current);
        }

        private void Hover(CardWidget widget)
        {
            if (_summonChoice != null)
            {
                return;
            }
            _hoveredInspection = widget.Card?.Id ?? 0;
            _detail.Show(widget.Card);
        }

        private bool CanBrowseResponse() => _state != null &&
            ((string)_state["Phase"] == "SpellResponse" || (string)_state["Phase"] == "RaidResponse") &&
            _state["PendingSelection"] == null;

        private bool CanBrowseSelection() => CanBrowseResponse() ||
            _state?["PendingSelection"]?["Status"]?.ToString() == "Ready" ||
            _summonChoice != null || _choiceMode == "Manifest";

        private Dictionary<int, CardView> VisibleCards()
        {
            var result = new Dictionary<int, CardView>();
            foreach (var player in (JArray)_state["Players"])
            {
                bool own = (int)player["PlayerId"] == _session.Seat;
                foreach (string zone in own
                    ? new[] { "Hand", "FieldSlots", "Graveyard", "Exile" }
                    : new[] { "FieldSlots", "Graveyard", "Exile" })
                {
                    foreach (var card in Cards(player[zone]))
                    {
                        result[card.Id] = card;
                    }
                }
            }
            return result;
        }

        private void RenderResponseSelection(JArray stack)
        {
            if (!CanBrowseResponse() || (int)_state["PriorityPlayerId"] != _session.Seat)
            {
                if (_gallery.gameObject.activeSelf && !_browsingResponse && _choiceMode == null)
                {
                    _gallery.Close();
                }
                _responseRequestId = null;
                RenderHandVisibility();
                return;
            }
            if (stack != null && stack.Count > 0 && _responseType == null &&
                (int)stack.Last["Controller"] != _session.Seat)
            {
                _transientInspection = true;
                _detail.Show(Card(stack.Last["Card"]));
            }
            if (_responseType != null || _browsingResponse)
            {
                return;
            }
            string requestId = _session.Sequence + ":" + (string)_state["Phase"];
            if (_responseRequestId != requestId)
            {
                _responseChoices.Clear();
                var cards = VisibleCards();
                var own = ((JArray)_state["Players"]).First(player =>
                    (int)player["PlayerId"] == _session.Seat);
                var hand = new HashSet<int>(Cards(own["Hand"]).Select(card => card.Id));
                var items = new List<CardSelectionItem>();
                foreach (var token in _state["ResponseOptions"] as JArray ?? new JArray())
                {
                    var option = (JObject)token;
                    int id = (int)option["CardId"];
                    if (!cards.TryGetValue(id, out var card))
                    {
                        continue;
                    }
                    string type = (string)option["Type"];
                    string key = id + ":" + type;
                    _responseChoices.Add(key, option);
                    items.Add(new CardSelectionItem
                    {
                        Key = key,
                        Card = card,
                        SourceKey = hand.Contains(id) ? "ui.selection.hand_source" : "ui.selection.field_source",
                        SourceDetailKey = type switch
                        {
                            "RespondWithRaidShield" => "ui.selection.short_shield",
                            "RespondWithRaidTactic" => "ui.selection.short_tactic",
                            "RespondWithNegation" => "ui.selection.short_negate",
                            _ => null,
                        },
                    });
                }
                _gallery.ShowYakouSelection(new CardSelectionRequest
                {
                    RequestId = requestId,
                    TitleKey = "ui.selection.response",
                    Items = items.ToArray(),
                    MinCount = 1,
                    MaxCount = 1,
                    AllowCancel = false,
                }, key =>
                {
                    _responseBar.Draft.Toggle(key);
                    _responseBar.SetSelected(_responseBar.Draft.Selected);
                }, () =>
                {
                    string key = _responseBar.Draft.Selected.Single();
                    BeginOfferedResponse(_responseChoices[key]);
                }, null);
                _responseRequestId = requestId;
            }
            RenderHandVisibility();
            _responseBar.SetSubmitting(_session.Busy);
            _screen.EndTurn.GetComponentInChildren<TMP_Text>().text = BattleText.Get("ui.selection.pass");
        }

        private void ResponseVisibilityChanged(bool hidden)
        {
            RenderHandVisibility();
            RenderPrimaryAvailability();
            RenderFeedback();
            if (!hidden && _responseType == null && _state?["ResponseStack"] is JArray stack &&
                stack.Count > 0)
            {
                _transientInspection = true;
                _detail.Show(Card(stack.Last["Card"]));
            }
        }

        private void BrowseResponseZone(bool own, bool exile)
        {
            if (!CanBrowseSelection() || !_responseBar.gameObject.activeInHierarchy ||
                !_responseBar.Hidden || _session.Busy)
            {
                return;
            }
            var player = ((JArray)_state["Players"]).First(item =>
                ((int)item["PlayerId"] == _session.Seat) == own);
            _browseSelection = _responseBar.Draft.Selected.ToArray();
            _browseScroll = _responseBar.Scroll.horizontalNormalizedPosition;
            _browsingResponse = true;
            _hand.gameObject.SetActive(false);
            _gallery.ShowYakouPublicZones(BattleText.Get(exile ? "ui.gallery.exile" : "ui.gallery.grave"),
                Cards(player[exile ? "Exile" : "Graveyard"]));
        }

        private void RestoreResponseSelection()
        {
            if (!_browsingResponse)
            {
                return;
            }
            _browsingResponse = false;
            _responseRequestId = null;
            _transientInspection = false;
            RefreshInspectedCard();
            RenderHandVisibility();
            if (_state != null && !_session.Busy &&
                (_choiceMode != null || (int)_state["PriorityPlayerId"] == _session.Seat))
            {
                if (_choiceMode == "SummonCost")
                {
                    ShowSummonCost();
                }
                else if (_choiceMode == "Manifest")
                {
                    ShowManifestChoices(_manifestSource);
                }
                else if (_choiceMode == "Effect" || _choiceMode == "EffectSecondary")
                {
                    ShowPendingSelection();
                }
                else if (_responseType != null)
                {
                    ShowResponsePart();
                }
                else
                {
                    RenderResponseSelection(_state["ResponseStack"] as JArray);
                }
                _responseBar.SetSelected(_browseSelection);
                _responseBar.Scroll.horizontalNormalizedPosition = _browseScroll;
                if (!_responseBar.Hidden)
                {
                    _responseBar.ToggleVisibility();
                }
            }
        }

        private void LogPublicChanges(JObject before, JObject after)
        {
            if ((string)before["Phase"] != (string)after["Phase"] ||
                (int)before["ActivePlayerId"] != (int)after["ActivePlayerId"])
            {
                _log.Add(YakouUiText.Get("ui.yakou.log.phase", YakouUiText.Phase((string)after["Phase"]),
                    YakouUiText.Player((int)after["ActivePlayerId"], _session.Seat)));

            }
            var oldPlayers = (JArray)before["Players"];
            foreach (var player in (JArray)after["Players"])
            {
                int id = (int)player["PlayerId"];
                var old = oldPlayers.First(item => (int)item["PlayerId"] == id);
                if ((int)old["Life"] != (int)player["Life"])
                {
                    _log.Add(YakouUiText.Get("ui.yakou.log.life", YakouUiText.Player(id, _session.Seat),
                        (int)old["Life"], (int)player["Life"]));
                }
                var oldField = Cards(old["FieldSlots"]).ToDictionary(card => card.Id);
                var newField = Cards(player["FieldSlots"]).ToDictionary(card => card.Id);
                foreach (var card in newField.Values)
                {
                    if (!oldField.TryGetValue(card.Id, out var previous))
                    {
                        _log.Add(YakouUiText.Get("ui.yakou.log.field_enter", CardPresentation.Name(card)));
                    }
                    else if (previous.Hp != card.Hp || previous.Attack != card.Attack)
                    {
                        _log.Add(YakouUiText.Get("ui.yakou.log.stats", CardPresentation.Name(card),
                            previous.Attack, card.Attack, previous.Hp, card.Hp));
                    }
                }
                foreach (var card in oldField.Values.Where(card => !newField.ContainsKey(card.Id)))
                {
                    _log.Add(YakouUiText.Get("ui.yakou.log.field_leave", CardPresentation.Name(card)));
                }
            }
            var oldStack = before["ResponseStack"] as JArray ?? new JArray();
            var newStack = after["ResponseStack"] as JArray ?? new JArray();
            if (newStack.Count > oldStack.Count)
            {
                foreach (var link in newStack.Skip(oldStack.Count))
                {
                    _log.Add(YakouUiText.Get("ui.yakou.log.response_added", CardPresentation.Name(Card(link["Card"]))));
                }
            }
            else if (oldStack.Count > 0 && newStack.Count == 0)
            {
                _log.Add(YakouUiText.Get("ui.yakou.log.response_resolved"));
            }
        }

        private void ShowExile(bool own, Vector3 position)
        {
            if (_state == null)
            {
                return;
            }
            if (CanBrowseSelection())
            {
                if (_responseBar.Hidden)
                {
                    BrowseResponseZone(own, true);
                }
                return;
            }
            var player = ((JArray)_state["Players"]).First(item => ((int)item["PlayerId"] == _session.Seat) == own);
            var options = new List<KeyValuePair<string, Action>>();
            foreach (var entry in (JArray)player["Exile"])
            {
                var card = Card(entry);
                options.Add(Option(CardPresentation.Name(card), () => SelectCard(card, position)));
            }
            _actions.ShowChoices(position, options);
        }

        private void ArrangeField(CardZoneView view, JArray slots, string side)
        {
            var positions = new List<int>();
            for (int index = 0; index < slots.Count; ++index)
            {
                if (this.Bind(side + "ReferenceSlot" + (index + 1), out RectTransform placeholder))
                {
                    placeholder.gameObject.SetActive(slots[index].Type == JTokenType.Null);
                }
                if (slots[index].Type != JTokenType.Null)
                {
                    positions.Add(index);
                }
            }
            view.Layout.ArrangeSlots(view.Widgets, positions, slots.Count);
        }
        private void Unhover()
        {
            if (_hoveredInspection != 0)
            {
                _hoveredInspection = 0;
                RefreshInspectedCard();
            }
        }

        private void ClickCard(CardWidget widget)
        {
            SelectCard(widget.Card, widget.WorldCenter);
        }

        private void SelectCard(CardView card, Vector3 position)
        {
            if (!_session.Bound || _session.Busy || _state == null)
            {
                return;
            }
            int id = card.Id;
            if (_choiceMode == "SummonSlot" || _choiceMode == "EffectSlot")
            {
                return;
            }
            InspectCard(card);
            if (CanBrowseResponse())
            {
                return;
            }
            foreach (var zone in new[] { _hand, _ownField, _enemyField, _ownGrave, _enemyGrave })
            {
                foreach (var visible in zone.Widgets)
                {
                    int visibleId = visible.Card?.Id ?? 0;
                    visible.SetSelected(visibleId == id || _materials.Contains(visibleId) || _responseCosts.Contains(visibleId));
                }
            }
            var pending = _state["PendingSelection"] as JObject;
            if (pending != null && (string)pending["Status"] == "Ready")
            {
                var activeCandidates = pending[_choiceMode == "EffectSecondary"
                    ? "SecondaryCandidates" : "Candidates"] as JArray ?? new JArray();
                if (activeCandidates.Values<int>().Contains(id))
                {
                    if (_choiceMode == "EffectSecondary")
                    {
                        _pendingSecondary = id;
                    }
                    else if ((int?)pending["MaxCount"] > 1 &&
                        (pending["SecondaryCandidates"] as JArray ?? new JArray()).Count == 0)
                    {
                        if (!_pendingTargets.Add(id))
                        {
                            _pendingTargets.Remove(id);
                        }
                        if (_pendingTargets.Count > (int)pending["MaxCount"])
                        {
                            _pendingTargets.Remove(id);
                        }
                    }
                    else
                    {
                        _pendingTarget = id;
                    }
                    _actions.gameObject.SetActive(false);
                    ShowFeedback(null);
                    UpdateHints();
                    if ((_choiceMode == "Effect" || _choiceMode == "EffectSecondary") &&
                        _responseBar.gameObject.activeInHierarchy)
                    {
                        _responseBar.SetSelected(_choiceMode != "EffectSecondary" &&
                            (int?)pending["MaxCount"] > 1 &&
                            (pending["SecondaryCandidates"] as JArray ?? new JArray()).Count == 0
                            ? _pendingTargets.Select(value => value.ToString())
                            : new[] { id.ToString() });
                    }
                }
                return;
            }
            if (_choiceMode == "Manifest" || _choiceMode == "EffectSecondary")
            {
                return;
            }
            if (_responseType != null && _responseSelection != null)
            {
                string candidateField = _responseSelection == "cost" ? "CostCandidates"
                    : _responseSelection == "replacement" ? "ReplacementCandidates"
                    : _responseSelection == "secondary" ? "SecondaryTargetCandidates" : "TargetCandidates";
                if (_responseOption != null && !((_responseOption[candidateField] as JArray) ?? new JArray()).Values<int>().Contains(id))
                {
                    return;
                }
                if (_responseSelection == "cost")
                {
                    if (_responseCosts.Contains(id))
                    {
                        _responseCosts.Remove(id);
                    }
                    else
                    {
                        // Do not let the UI submit more payment cards than
                        // the server-authorized response requires. Redraw has
                        // its own choice flow and is not limited here.
                        int? required = (int?)_responseOption?["CostCount"];
                        if (required.HasValue && _responseCosts.Count >= required.Value)
                        {
                            ShowFeedback(YakouUiText.Get("ui.yakou.feedback.response_ready"));
                            return;
                        }
                        _responseCosts.Add(id);
                    }
                }
                else if (_responseSelection == "target")
                {
                    _responseTarget = id;
                }
                else if (_responseSelection == "replacement")
                {
                    _responseReplacement = id;
                }
                else if (_responseSelection == "secondary")
                {
                    _responseSecondary = id;
                }
                ShowFeedback(YakouUiText.Get("ui.yakou.feedback.response_ready"));
                UpdateHints();
                return;
            }
            if (_summonChoice != null)
            {
                if (((JArray)_summonChoice["Candidates"]).Values<int>().Contains(id))
                {
                    if (!_materials.Add(id))
                    {
                        _materials.Remove(id);
                    }
                    UpdateHints();
                    if (_choiceMode == "SummonCost")
                    {
                        _responseBar.SetSelected(_materials.Select(value => value.ToString()));
                        RenderFeedback();
                    }
                }
                return;
            }
            if ((string)_state["Phase"] == "AssignBlockers" && (int)_state["ActivePlayerId"] != _session.Seat)
            {
                return;
            }
            var options = new List<KeyValuePair<string, Action>>();
            var own = ((JArray)_state["Players"]).First(player => (int)player["PlayerId"] == _session.Seat);
            bool ownMain = (string)_state["Phase"] == "Main"
                && (int)_state["ActivePlayerId"] == _session.Seat
                && _state["PendingSelection"] == null;
            foreach (var entry in own["SummonChoices"] as JArray ?? new JArray())
            {
                if ((int)entry["CardId"] == id)
                {
                    var choice = (JObject)entry;
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.summon",
                        YakouUiText.Method((string)choice["Method"])) +
                        CostSuffix(choice["ResourceCosts"] as JObject), () =>
                    {
                        _summonChoice = choice;
                        _materials.Clear();
                        if ((int)choice["RequiredCount"] > 0)
                        {
                            ShowSummonCost();
                        }
                        else
                        {
                            ShowFieldSlots("SummonSlot", (JArray)choice["AvailableSlots"]);
                        }
                        UpdateHints();
                    }));
                }
            }
            if (ownMain && card.CardType == 1 && (own["Hand"] as JArray).Any(item => (int)item["Id"] == id))
            {
                var typed = (own["MainSpellOptions"] as JArray ?? new JArray())
                    .FirstOrDefault(item => (int)item["CardId"] == id) as JObject;
                var definition = CardPresentation.LibraryFor(card).Find(card.DefinitionId);
                bool typedCard = definition?.Data?["SummonCostJson"]?["Activation"]?["Costs"] is JArray;
                var paid = (own["PaidSpellOptions"] as JArray ?? new JArray())
                    .FirstOrDefault(item => (int)item["CardId"] == id) as JObject;
                if (typed != null)
                {
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.cast_spell") +
                        CostSuffix(typed["ResourceCosts"] as JObject), () =>
                    {
                        var offered = (JObject)typed.DeepClone();
                        offered["Type"] = "BeginSpellResponse";
                        offered["TargetCandidates"] = offered["TargetCandidates"] ?? new JArray();
                        offered["ReplacementCandidates"] = new JArray();
                        BeginOfferedResponse(offered);
                    }));
                }
                else if (!typedCard && paid != null)
                {
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.paid_spell_cost"), () =>
                    {
                        BeginResponse("BeginSpellResponse", id);
                        _responseOption = new JObject
                        {
                            ["CostCandidates"] = paid["CostCandidates"].DeepClone(),
                            ["CostCount"] = (int)paid["CostCount"],
                            ["TargetCandidates"] = new JArray(),
                            ["ReplacementCandidates"] = new JArray(),
                        };
                        SelectResponsePart("cost");
                    }));
                }
                else if (!typedCard && card.DefinitionId != PaidMapSpellDefinitionId)
                {
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.cast_spell"), () => Send("BeginSpellResponse", new JObject { ["CardId"] = id, ["TargetId"] = 0 })));
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.cast_spell_target"), () => BeginResponse("BeginSpellResponse", id)));
                }
            }
            if ((card.CardType == 1 && (own["Hand"] as JArray).Any(item => (int)item["Id"] == id)) ||
                OwnFieldContains(id))
            {
                foreach (var response in _state["ResponseOptions"] as JArray ?? new JArray())
                {
                    if ((int)response["CardId"] == id)
                    {
                        var offered = (JObject)response;
                        string type = (string)offered["Type"];
                        string label = YakouUiText.Get(type == "RespondWithRaidShield" ? "ui.yakou.action.response_shield"
                            : type == "RespondWithRaidTactic" ? "ui.yakou.action.response_tactic"
                            : type == "RespondWithPiercing" || type == "RespondWithEffectProtection"
                                ? "ui.yakou.action.play_response"
                            : "ui.yakou.action.response_negate");
                        options.Add(Option(label + CostSuffix(offered["ResourceCosts"] as JObject),
                            () => BeginOfferedResponse(offered)));
                    }
                }
            }
            if (ownMain && OwnFieldContains(id))
            {
                var forms = (own["ManifestChoices"] as JArray ?? new JArray())
                    .Where(choice => (int)choice["CardId"] == id).ToArray();
                if (forms.Length > 0)
                {
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.manifest",
                        CardPresentation.LibraryFor(card).Find((int)forms[0]["DefinitionId"])?.Name),
                        () => ShowManifestChoices(id)));
                }
                if ((int?)own["Ki"] > 0)
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.postpone"), () => Send("Postpone", new JObject { ["CardId"] = id })));
            }
            _actions.ShowChoices(position, options);
        }

        private bool OwnFieldContains(int id)
        {
            var own = ((JArray)_state["Players"]).First(player => (int)player["PlayerId"] == _session.Seat);
            return (own["FieldSlots"] as JArray).Any(card => card.Type != JTokenType.Null && (int)card["Id"] == id);
        }

        private void ShowSummonCost()
        {
            if (_summonChoice == null)
            {
                return;
            }
            int required = (int)_summonChoice["RequiredCount"];
            var visible = VisibleCards();
            var items = ((JArray)_summonChoice["Candidates"]).Values<int>()
                .Where(visible.ContainsKey).Select(id => new CardSelectionItem
                {
                    Key = id.ToString(), Card = visible[id],
                    SourceKey = (string)_summonChoice["SourceZone"] == "FriendlyGraveyard"
                        ? "ui.selection.own_grave"
                        : (string)_summonChoice["SourceZone"] == "FriendlyField"
                            ? "ui.selection.field_source" : "ui.selection.hand_source",
                }).ToArray();
            _choiceMode = "SummonCost";
            _actions.gameObject.SetActive(false);
            _gallery.ShowYakouSelection(new CardSelectionRequest
            {
                RequestId = _session.Sequence + ":summon:" + _summonChoice["CardId"] + ":" + _summonChoice["Method"],
                TitleKey = "ui.selection.cost_exact", TitleArguments = new object[] { required },
                Items = items, MinCount = required, MaxCount = required,
            }, key =>
            {
                _responseBar.Draft.Toggle(key);
                _responseBar.SetSelected(_responseBar.Draft.Selected);
                _materials.Clear();
                foreach (string selected in _responseBar.Draft.Selected)
                {
                    _materials.Add(int.Parse(selected));
                }
                UpdateHints();
                RenderFeedback();
            }, () =>
            {
                _materials.Clear();
                foreach (string selected in _responseBar.Draft.Selected)
                {
                    _materials.Add(int.Parse(selected));
                }
                ShowFieldSlots("SummonSlot", (JArray)_summonChoice["AvailableSlots"]);
            }, CancelLocalChoice);
            _responseBar.SetSelected(_materials.Select(id => id.ToString()));
            RenderHandVisibility();
            _screen.EndTurn.interactable = false;
            ShowFeedback(null);
        }

        private void ShowManifestChoices(int sourceId)
        {
            var own = ((JArray)_state["Players"]).First(player => (int)player["PlayerId"] == _session.Seat);
            var source = Cards(own["FieldSlots"]).FirstOrDefault(card => card.Id == sourceId);
            if (source == null)
            {
                return;
            }
            var library = CardPresentation.LibraryFor(source);
            var options = (own["ManifestChoices"] as JArray ?? new JArray())
                .Where(choice => (int)choice["CardId"] == sourceId).ToArray();
            _manifestSource = sourceId;
            _choiceMode = "Manifest";
            var items = options.Select(option =>
            {
                int definitionId = (int)option["DefinitionId"];
                var definition = library.Find(definitionId);
                return new CardSelectionItem
                {
                    Key = definitionId.ToString(),
                    Card = new CardView { Yakou = true, Id = -definitionId, DefinitionId = definitionId,
                        CardType = 0, Attack = definition.Attack, Hp = definition.MaxHp,
                        MaxHp = definition.MaxHp },
                    SourceLabel = option["KiCost"] != null
                        ? BattleText.Get("ui.card.yokai_cost", (int)option["KiCost"])
                        : YakouUiText.ResourceCosts(option["ResourceCosts"] as JObject),
                };
            }).ToArray();
            _gallery.ShowYakouSelection(new CardSelectionRequest
            {
                RequestId = _session.Sequence + ":manifest:" + sourceId,
                TitleKey = "ui.selection.targets_exact", TitleArguments = new object[] { 1 },
                Items = items, MinCount = 1, MaxCount = 1,
            }, key =>
            {
                _responseBar.Draft.Toggle(key);
                _responseBar.SetSelected(_responseBar.Draft.Selected);
            }, () => Send("Manifest", new JObject
            {
                ["CardId"] = sourceId,
                ["DefinitionId"] = int.Parse(_responseBar.Draft.Selected.Single()),
            }), CancelLocalChoice);
            RenderHandVisibility();
            _screen.EndTurn.interactable = false;
        }

        private void RenderPendingSelection()
        {
            var pending = _state?["PendingSelection"] as JObject;
            if (pending == null || (string)pending["Status"] != "Ready" || _browsingResponse ||
                _choiceMode == "EffectSlot" ||
                ((_choiceMode == "Effect" || _choiceMode == "EffectSecondary") && _gallery.gameObject.activeSelf))
            {
                return;
            }
            ShowPendingSelection();
        }

        private void ShowPendingSelection()
        {
            var pending = _state?["PendingSelection"] as JObject;
            if (pending == null || (string)pending["Status"] != "Ready")
            {
                return;
            }
            bool secondary = _choiceMode == "EffectSecondary";
            var candidates = pending[secondary ? "SecondaryCandidates" : "Candidates"] as JArray ?? new JArray();
            var visible = VisibleCards();
            foreach (var card in pending["CandidateCards"] as JArray ?? new JArray())
            {
                var view = Card(card);
                visible[view.Id] = view;
            }
            int minimum = secondary ? 1 : (int)pending["MinCount"];
            int maximum = secondary || (pending["SecondaryCandidates"] as JArray ?? new JArray()).Count > 0
                ? 1 : (int)pending["MaxCount"];
            var items = candidates.Values<int>().Where(visible.ContainsKey).Select(id => new CardSelectionItem
            {
                Key = id.ToString(), Card = visible[id],
                SourceKey = (string)pending["SourceZone"] == "FriendlyGraveyard"
                    ? "ui.selection.own_grave" : null,
            }).ToArray();
            _choiceMode = secondary ? "EffectSecondary" : "Effect";
            _gallery.ShowYakouSelection(new CardSelectionRequest
            {
                RequestId = _session.Sequence + ":effect:" + (secondary ? "secondary" : "primary"),
                TitleKey = minimum == maximum ? "ui.selection.targets_exact" : "ui.selection.targets",
                TitleArguments = minimum == maximum ? new object[] { minimum } : new object[] { minimum, maximum },
                Items = items, MinCount = minimum, MaxCount = maximum,
                AllowCancel = false,
            }, key =>
            {
                _responseBar.Draft.Toggle(key);
                _responseBar.SetSelected(_responseBar.Draft.Selected);
                _pendingTargets.Clear();
                foreach (string selected in _responseBar.Draft.Selected)
                {
                    _pendingTargets.Add(int.Parse(selected));
                }
                if (maximum == 1)
                {
                    if (secondary)
                    {
                        _pendingSecondary = _pendingTargets.SingleOrDefault();
                    }
                    else
                    {
                        _pendingTarget = _pendingTargets.SingleOrDefault();
                    }
                }
                UpdateHints();
                RenderFeedback();
            }, () =>
            {
                var selected = _responseBar.Draft.Selected.Select(int.Parse).ToArray();
                if (secondary)
                {
                    Send("ChooseEffect", new JObject
                    {
                        ["TargetIds"] = new JArray(_pendingTarget, selected.Single()),
                    });
                }
                else if ((pending["SecondaryCandidates"] as JArray ?? new JArray()).Count > 0)
                {
                    _pendingTarget = selected.Single();
                    _choiceMode = "EffectSecondary";
                    ShowPendingSelection();
                }
                else if ((pending["AvailableSlots"] as JArray ?? new JArray()).Count > 0)
                {
                    _pendingTarget = selected.Single();
                    ShowFieldSlots("EffectSlot", (JArray)pending["AvailableSlots"]);
                }
                else
                {
                    Send("ChooseEffect", maximum > 1
                        ? new JObject { ["TargetIds"] = new JArray(selected.OrderBy(id => id)) }
                        : new JObject { ["TargetId"] = selected.Length == 0 ? 0 : selected[0] });
                }
            }, null);
            _responseBar.SetSelected(secondary
                ? new[] { _pendingSecondary.ToString() }
                : maximum > 1 ? _pendingTargets.Select(id => id.ToString())
                    : new[] { _pendingTarget.ToString() });
            RenderHandVisibility();
            _screen.EndTurn.interactable = false;
        }

        private void ShowFieldSlots(string mode, JArray available)
        {
            _choiceMode = mode;
            _hand.Layout.UseReducedSelectionLift = true;
            _actions.gameObject.SetActive(false);
            _gallery.Close();
            int sourceId = mode == "SummonSlot" ? (int)_summonChoice["CardId"] : _pendingTarget;
            if (VisibleCards().TryGetValue(sourceId, out var source))
            {
                InspectCard(source);
            }
            RenderHandVisibility();
            var allowed = new HashSet<int>(available.Values<int>());
            for (int index = 0; index < _fieldSlotButtons.Length; ++index)
            {
                SetSlotAppearance(index, allowed.Contains(index), true);
            }
            RenderPrimaryAvailability();
            ShowFeedback(null);
        }

        private void ChooseFieldSlot(int slot)
        {
            if (_session.Busy || _state == null)
            {
                return;
            }
            if (_choiceMode == "SummonSlot" && _summonChoice != null &&
                ((JArray)_summonChoice["AvailableSlots"]).Values<int>().Contains(slot))
            {
                ClearSlotGhost();
                Send("Summon", new JObject
                {
                    ["CardId"] = (int)_summonChoice["CardId"], ["Method"] = (string)_summonChoice["Method"],
                    ["Materials"] = new JArray(_materials.OrderBy(id => id)), ["Slot"] = slot,
                });
            }
            else if (_choiceMode == "EffectSlot" &&
                (_state["PendingSelection"]?["AvailableSlots"] as JArray)?.Values<int>().Contains(slot) == true)
            {
                ClearSlotGhost();
                Send("ChooseEffect", new JObject { ["TargetId"] = _pendingTarget, ["Slot"] = slot });
            }
        }

        private void SetSlotAppearance(int index, bool visible, bool selectable)
        {
            var button = _fieldSlotButtons[index];
            var frame = button.GetComponent<SelectionFrameGraphic>();
            if (visible)
            {
                _ownField.Layout.GetSlot(index, YakouFieldSlotCount, out Vector2 point, out _);
                var rect = (RectTransform)button.transform;
                rect.anchoredPosition = point;
                rect.sizeDelta = _ownField.Layout.CardSize * _ownField.Layout.CardScale;
                _ownField.Layout.ApplyFieldProjection(button, index, YakouFieldSlotCount);
            }
            var outline = button.GetComponentInChildren<Image>(true);
            if (outline != null)
            {
                outline.color = selectable ? Color.white : Color.clear;
            }
            frame.Border = outline != null ? Color.clear
                : selectable ? _slotReady : new Color(_slotReady.r, _slotReady.g, _slotReady.b, .20f);
            frame.raycastTarget = selectable;
            frame.SetVerticesDirty();
            button.interactable = selectable;
            button.gameObject.SetActive(visible);
        }

        private void SetSlotHover(int slot, bool entered)
        {
            if (_hoveredSlot == slot)
            {
                ClearSlotGhost();
            }
            if (!entered || !_session.Bound || _session.Busy || !_fieldSlotButtons[slot].interactable)
            {
                return;
            }
            ClearSlotGhost();
            int id = _choiceMode == "SummonSlot" ? (int?)_summonChoice?["CardId"] ?? 0
                : _choiceMode == "EffectSlot" ? _pendingTarget : 0;
            if (id == 0 || !VisibleCards().TryGetValue(id, out var card))
            {
                return;
            }
            _hoveredSlot = slot;
            var frame = _fieldSlotButtons[slot].GetComponent<SelectionFrameGraphic>();
            if (_fieldSlotButtons[slot].GetComponentInChildren<Image>(true) == null)
            {
                frame.Border = new Color(1, .96f, .81f, 1);
            }
            frame.BorderWidth = 3;
            frame.SetVerticesDirty();
            if (_slotGhost == null)
            {
                _slotGhost = Instantiate(_ownField.CardPrefab, _ownField.Content);
                _slotGhost.name = "YakouSummonGhost";
            }
            _slotGhost.gameObject.SetActive(true);
            _slotGhost.Bind(card, false, false, false, false);
            _slotGhost.SetInFlight(true);
            _slotGhost.SetActionPermissions(false, false, false);
            var opacity = _slotGhost.GetComponent<CanvasGroup>();
            opacity.alpha = .5f;
            opacity.blocksRaycasts = false;
            var rect = (RectTransform)_slotGhost.transform;
            var slotRect = (RectTransform)_fieldSlotButtons[slot].transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = slotRect.anchoredPosition;
            rect.sizeDelta = _ownField.Layout.CardSize;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * _ownField.Layout.CardScale;
            _ownField.Layout.ApplyFieldProjection(_slotGhost, slot, YakouFieldSlotCount);
        }

        private void ClearSlotGhost()
        {
            if (_hoveredSlot >= 0)
            {
                var frame = _fieldSlotButtons[_hoveredSlot].GetComponent<SelectionFrameGraphic>();
                frame.Border = _fieldSlotButtons[_hoveredSlot].GetComponentInChildren<Image>(true) == null
                    ? _slotReady : Color.clear;
                frame.BorderWidth = 2;
                frame.SetVerticesDirty();
            }
            _hoveredSlot = -1;
            if (_slotGhost != null)
            {
                _slotGhost.gameObject.SetActive(false);
            }
        }

        private void HideFieldSlots()
        {
            _hand.Layout.UseReducedSelectionLift = false;
            if (_fieldSlotButtons == null)
            {
                return;
            }
            ClearSlotGhost();
            for (int index = 0; index < _fieldSlotButtons.Length; ++index)
            {
                if (_fieldSlotButtons[index] != null)
                {
                    SetSlotAppearance(index, false, false);
                }
            }
        }

#if UNITY_EDITOR
        public void PreviewIdleFieldSlots(bool visible)
        {
            _previewIdleSlots = visible;
            RenderIdleFieldSlots();
        }

        private void RenderIdleFieldSlots()
        {
            if (_choiceMode != null || !_session.Bound || _state == null)
            {
                return;
            }
            var own = ((JArray)_state["Players"]).First(player => (int)player["PlayerId"] == _session.Seat);
            var slots = (JArray)own["FieldSlots"];
            for (int index = 0; index < _fieldSlotButtons.Length; ++index)
            {
                SetSlotAppearance(index, _previewIdleSlots && slots[index].Type == JTokenType.Null, false);
            }
        }
#endif

        private void CancelLocalChoice()
        {
            _choiceMode = null;
            _summonChoice = null;
            _materials.Clear();
            ClearInspection();
            HideFieldSlots();
            _gallery.Close();
            RenderHandVisibility();
            RenderPrimaryAvailability();
            ShowFeedback(null);
            UpdateHints();
        }

        private void RenderDefenseAssignment()
        {
            if (!_session.Bound || (string)_state["Phase"] != "AssignBlockers" ||
                (int)_state["ActivePlayerId"] == _session.Seat)
            {
                if (_defense.IsOpen)
                {
                    _defense.Close();
                }
                return;
            }
            var offered = _state["DefenseOptions"] as JObject;
            if (offered == null)
            {
                throw new InvalidOperationException("Defending player requires server DefenseOptions.");
            }
            if (!_defense.IsOpen)
            {
                var request = new DefenseAssignmentRequest
                {
                    AllowedPairs = (offered["AllowedPairs"] as JArray ?? new JArray())
                        .Select(pair => new DefenseAssignmentPair
                        {
                            AttackerId = (int)pair["AttackerId"], DefenderId = (int)pair["DefenderId"],
                        }).ToArray(),
                    Assignments = ((JArray)_state["Attacks"])
                        .Where(attack => (int)attack["BlockerId"] > 0)
                        .Select(attack => new DefenseAssignmentPair
                        {
                            AttackerId = (int)attack["AttackerId"], DefenderId = (int)attack["BlockerId"],
                        }).ToArray(),
                    DefenderLimits = (offered["DefenderLimits"] as JObject ?? new JObject())
                        .Properties().ToDictionary(entry => int.Parse(entry.Name), entry => (int)entry.Value),
                };
                var enemy = ((JArray)_state["Players"]).First(player =>
                    (int)player["PlayerId"] != _session.Seat);
                foreach (var card in enemy["FieldSlots"] as JArray ?? new JArray())
                {
                    if (card.Type != JTokenType.Null && (int?)card["AttackCounter"] >= 0)
                    {
                        request.AttackCounters[(int)card["Id"]] = (int)card["AttackCounter"];
                    }
                }
                _defense.ShowYakou(_screen, request, InspectCard);
            }
            _defense.SetSubmitting(_session.Busy);
            _screen.EndTurn.GetComponentInChildren<TMP_Text>().text = BattleText.Get("ui.defense.confirm");
        }

        private void PrimaryActions()
        {
            if (!CanUsePrimary())
            {
                return;
            }
            if (_defense.IsOpen && (string)_state["Phase"] == "AssignBlockers")
            {
                Send("AssignBlockers", new JObject
                {
                    ["Blockers"] = new JArray(_defense.Draft.Export().Select(pair => new JObject
                    {
                        ["Attacker"] = pair.AttackerId, ["Blocker"] = pair.DefenderId,
                    })),
                });
                return;
            }
            if (_choiceMode == "EffectSlot")
            {
                HideFieldSlots();
                _choiceMode = "Effect";
                ShowPendingSelection();
                return;
            }
            if (_choiceMode == "SummonSlot")
            {
                CancelLocalChoice();
                return;
            }
            if (_browsingResponse)
            {
                return;
            }
            if (_responseType != null && _responseOption != null)
            {
                return;
            }
            if (_responseType == null && CanBrowseResponse() &&
                (int)_state["PriorityPlayerId"] == _session.Seat)
            {
                string pass = (string)_state["Phase"] == "SpellResponse"
                    ? "PassSpellResponse" : "PassRaidResponse";
                Send(pass, new JObject());
                return;
            }
            var options = new List<KeyValuePair<string, Action>>();
            if (_responseType != null)
            {
                if ((_responseType == "BeginSpellResponse" && _responseOption == null) ||
                    (_responseOption != null && (_responseOption["TargetCandidates"] as JArray ?? new JArray()).Count > 0))
                {
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.response_target"), () => SelectResponsePart("target")));
                }
                if ((_responseOption?["SecondaryTargetCandidates"] as JArray ?? new JArray()).Count > 0)
                    options.Add(Option(YakouUiText.Get("ui.alpha02.secondary_target"), () => SelectResponsePart("secondary")));
                if (_responseOption != null && ((JArray)_responseOption["ReplacementCandidates"]).Count > 0)
                {
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.replacement_blocker"), () => SelectResponsePart("replacement")));
                }
                if (_responseType == "Redraw" || (_responseOption != null && (int)_responseOption["CostCount"] > 0))
                {
                    string required = _responseOption != null ? ((int)_responseOption["CostCount"]).ToString() : "?";
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.response_cost", _responseCosts.Count, required),
                        () => SelectResponsePart("cost")));
                }
                options.Add(Option(_responseType == "ActivateMainSpell" || _responseType == "Redraw" ||
                    (_responseType == "BeginSpellResponse" && _responseOption != null &&
                     (int)_responseOption["CostCount"] > 0)
                    ? YakouUiText.Get("ui_battle_confirm_selection") : YakouUiText.Get("ui.yakou.action.play_response"), SubmitResponse));
                options.Add(Option(YakouUiText.Get("ui_battle_cancel_selection"), () =>
                {
                    _responseType = null;
                    _responseCosts.Clear();
                    _actions.gameObject.SetActive(false);
                }));
                _actions.ShowChoices(_screen.EndTurn.transform.position, options);
                return;
            }
            string phase = (string)_state["Phase"];
            int active = (int)_state["ActivePlayerId"];
            int priority = (int)_state["PriorityPlayerId"];
            bool alphaPending = _state["CatalogVersion"] != null && (int?)_state["PendingEffectCount"] > 0;
            if (phase == "TurnStart" && active == _session.Seat && !alphaPending)
            {
                options.Add(Option(YakouUiText.Get("ui.yakou.action.start_turn"), () => Send("StartTurn", new JObject())));
            }
            if (phase == "Main" && active == _session.Seat && !alphaPending)
            {
                options.Add(Option(YakouUiText.Get("ui.yakou.action.begin_raid"), () => Send("BeginRaid", new JObject())));
                var own = ((JArray)_state["Players"]).First(p => (int)p["PlayerId"] == _session.Seat);
                if ((int?)own["Ki"] > 0)
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.redraw"), () =>
                {
                    BeginResponse("Redraw", 0);
                    SelectResponsePart("cost");
                }));
            }
            if (phase == "RaidResponse" && priority == _session.Seat)
            {
                options.Add(Option(YakouUiText.Get("ui.yakou.action.pass_raid_response"), () => Send("PassRaidResponse", new JObject())));
            }
            if (phase == "RaidResponse" && priority == 0 &&
                (int?)_state["PendingDeferredCostCount"] == 0 && active != _session.Seat && !alphaPending)
            {
                options.Add(Option(YakouUiText.Get("ui.yakou.action.resolve_raid"), () => Send("ResolveRaid", new JObject())));
            }
            if (phase == "SpellResponse" && priority == _session.Seat)
            {
                options.Add(Option(YakouUiText.Get("ui.yakou.action.pass_spell_response"), () => Send("PassSpellResponse", new JObject())));
            }
            var pending = _state["PendingSelection"] as JObject;
            if (pending != null && (string)pending["Status"] == "Ready")
            {
                bool multiple = (int?)pending["MaxCount"] > 1;
                if ((int?)pending["MaxCount"] == 0)
                {
                    options.Add(Option(YakouUiText.Get("ui_battle_confirm_selection"),
                        () => Send("ChooseEffect", new JObject { ["TargetId"] = 0 })));
                }
                bool ready = multiple ? _pendingTargets.Count >= (int)pending["MinCount"] &&
                    _pendingTargets.Count <= (int)pending["MaxCount"] : _pendingTarget != 0;
                if (ready)
                {
                    var slots = pending["AvailableSlots"] as JArray;
                    if (slots != null && slots.Count > 0)
                    {
                        foreach (int slot in slots.Values<int>())
                        {
                            int selectedSlot = slot;
                            options.Add(Option(YakouUiText.Get("ui.yakou.action.field_slot", slot + 1),
                                () => Send("ChooseEffect", new JObject
                                {
                                    ["TargetId"] = _pendingTarget,
                                    ["Slot"] = selectedSlot,
                                })));
                        }
                    }
                    else
                    {
                        options.Add(Option(YakouUiText.Get("ui_battle_confirm_selection"), () => Send("ChooseEffect",
                            multiple ? new JObject { ["TargetIds"] = new JArray(_pendingTargets.OrderBy(id => id)) }
                                     : new JObject { ["TargetId"] = _pendingTarget })));
                    }
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.reselect_effect"), () =>
                    {
                        _pendingTarget = 0;
                        _pendingTargets.Clear();
                        _actions.gameObject.SetActive(false);
                        UpdateHints();
                    }));
                }
                foreach (var card in pending["CandidateCards"] as JArray ?? new JArray())
                {
                    var visible = Card(card);
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.choose_candidate", CardPresentation.Name(visible)),
                        () => SelectCard(visible, _screen.EndTurn.transform.position)));
                }
                if ((int?)pending["MinCount"] == 0 && (int?)pending["MaxCount"] != 0)
                {
                    options.Add(Option(YakouUiText.Get("ui.yakou.action.decline_optional_effect"), () => Send("ChooseEffect", new JObject { ["TargetId"] = 0 })));
                }
            }
            options.Add(Option(YakouUiText.Get("ui.yakou.action.leave_room"), () => _session.Leave()));
            _actions.ShowChoices(_screen.EndTurn.transform.position, options);
        }

        private static KeyValuePair<string, Action> Option(string name, Action action) =>
            new KeyValuePair<string, Action>(name, action);

        private static string CostSuffix(JObject costs)
        {
            string text = YakouUiText.ResourceCosts(costs);
            return string.IsNullOrEmpty(text) ? "" : " · " + text;
        }

        private void BeginResponse(string type, int card)
        {
            _responseType = type;
            _responseOption = null;
            _responseCard = card;
            _responseTarget = 0;
            _responseReplacement = 0;
            _responseSecondary = 0;
            _responseSelection = "target";
            _responseCosts.Clear();
            _actions.gameObject.SetActive(false);
            ShowFeedback(YakouUiText.Get("ui.yakou.feedback.begin_response"));
        }

        private void BeginOfferedResponse(JObject offered)
        {
            BeginResponse((string)offered["Type"], (int)offered["CardId"]);
            _responseOption = (JObject)offered.DeepClone();
            _responseSelection = ((JArray)offered["TargetCandidates"]).Count > 0 ? "target" : "cost";
            ShowFeedback(YakouUiText.Get("ui.yakou.feedback.begin_response") +
                CostSuffix(offered["ResourceCosts"] as JObject));
            UpdateHints();
            AdvanceResponsePart();
        }

        private void AdvanceResponsePart()
        {
            if (_responseOption == null)
            {
                return;
            }
            if ((_responseOption["TargetCandidates"] as JArray ?? new JArray()).Count > 0 && _responseTarget == 0)
            {
                _responseSelection = "target";
            }
            else if ((_responseOption["SecondaryTargetCandidates"] as JArray ?? new JArray()).Count > 0 &&
                _responseSecondary == 0)
            {
                _responseSelection = "secondary";
            }
            else if ((_responseOption["ReplacementCandidates"] as JArray ?? new JArray()).Count > 0 &&
                _responseReplacement == 0)
            {
                _responseSelection = "replacement";
            }
            else if (_responseCosts.Count < ((int?)_responseOption["CostCount"] ?? 0))
            {
                _responseSelection = "cost";
            }
            else
            {
                SubmitResponse();
                return;
            }
            ShowResponsePart();
        }

        private void ShowResponsePart()
        {
            if (_responseOption == null)
            {
                return;
            }
            string field = _responseSelection == "cost" ? "CostCandidates" :
                _responseSelection == "secondary" ? "SecondaryTargetCandidates" :
                _responseSelection == "replacement" ? "ReplacementCandidates" : "TargetCandidates";
            var cards = VisibleCards();
            var candidates = _responseOption[field] as JArray ?? new JArray();
            var items = candidates.Values<int>().Where(cards.ContainsKey).Select(id => new CardSelectionItem
            {
                Key = id.ToString(),
                Card = cards[id],
            }).ToArray();
            int required = _responseSelection == "cost" ? (int?)_responseOption["CostCount"] ?? 0 : 1;
            var request = new CardSelectionRequest
            {
                RequestId = _session.Sequence + ":" + _responseCard + ":" + _responseSelection,
                TitleKey = _responseSelection == "cost" ? "ui.selection.cost_exact" : "ui.selection.targets_exact",
                TitleArguments = new object[] { required },
                Items = items,
                MinCount = required,
                MaxCount = required,
                AllowCancel = true,
            };
            _gallery.ShowYakouSelection(request, key =>
            {
                _responseBar.Draft.Toggle(key);
                _responseBar.SetSelected(_responseBar.Draft.Selected);
            }, () =>
            {
                var selected = _responseBar.Draft.Selected.Select(int.Parse).ToArray();
                if (_responseSelection == "cost")
                {
                    _responseCosts.Clear();
                    foreach (int id in selected)
                    {
                        _responseCosts.Add(id);
                    }
                }
                else if (_responseSelection == "target")
                {
                    _responseTarget = selected.Single();
                }
                else if (_responseSelection == "secondary")
                {
                    _responseSecondary = selected.Single();
                }
                else
                {
                    _responseReplacement = selected.Single();
                }
                AdvanceResponsePart();
            }, () =>
            {
                _responseType = null;
                _responseOption = null;
                _responseSelection = null;
                _responseCosts.Clear();
                _responseRequestId = null;
                _screen.EndTurn.interactable = true;
                RenderResponseSelection(_state["ResponseStack"] as JArray);
            });
            IEnumerable<string> previous = _responseSelection == "cost" ? _responseCosts.Select(id => id.ToString()) :
                new[] { (_responseSelection == "secondary" ? _responseSecondary :
                    _responseSelection == "replacement" ? _responseReplacement : _responseTarget).ToString() };
            _responseBar.SetSelected(previous);
            RenderHandVisibility();
            _screen.EndTurn.interactable = false;
        }

        private void UpdateHints()
        {
            if (_state == null)
            {
                return;
            }
            JArray candidates = null;
            var pending = _state["PendingSelection"] as JObject;
            if (pending != null && (string)pending["Status"] == "Ready")
            {
                candidates = pending[_choiceMode == "EffectSecondary"
                    ? "SecondaryCandidates" : "Candidates"] as JArray;
            }
            else if (_summonChoice != null)
            {
                candidates = _summonChoice["Candidates"] as JArray;
            }
            else if (_responseOption != null && _responseSelection != null)
            {
                string field = _responseSelection == "cost" ? "CostCandidates"
                    : _responseSelection == "replacement" ? "ReplacementCandidates"
                    : _responseSelection == "secondary" ? "SecondaryTargetCandidates" : "TargetCandidates";
                candidates = _responseOption[field] as JArray;
            }
            var valid = new HashSet<int>((candidates ?? new JArray()).Values<int>());
            var responseCards = new HashSet<int>((_state["ResponseOptions"] as JArray ?? new JArray())
                .Select(option => (int)option["CardId"]));
            foreach (var zone in new[] { _hand, _ownField, _enemyField, _ownGrave, _enemyGrave })
            {
                foreach (var widget in zone.Widgets)
                {
                    int id = widget.Card?.Id ?? 0;
                    bool chosen = id != 0 && (id == (int?)_summonChoice?["CardId"] || id == _pendingTarget ||
                        (candidates == null && id == _selected) || _pendingTargets.Contains(id) ||
                        _materials.Contains(id) || _responseCosts.Contains(id) ||
                        (_responseOption != null &&
                            (id == _responseTarget || id == _responseReplacement || id == _responseSecondary)));
                    widget.SetSelected(chosen);
                    widget.SetHint(candidates == null ? (responseCards.Contains(id) ? TargetHint.Available : TargetHint.None)
                        : chosen ? TargetHint.Focused : valid.Contains(id)
                            ? (zone == _enemyField ? TargetHint.Hostile : TargetHint.Available)
                            : TargetHint.Unavailable);
                }
            }
        }

        private void SelectResponsePart(string part)
        {
            _responseSelection = part;
            _actions.gameObject.SetActive(false);
            UpdateHints();
            if (_responseOption != null)
            {
                ShowResponsePart();
            }
        }

        private void SubmitResponse()
        {
            if (_responseOption?["ResourceCosts"] is JObject)
            {
                bool targetsReady = (_responseOption["TargetCandidates"] as JArray ?? new JArray()).Count == 0 || _responseTarget != 0;
                bool secondaryReady = (_responseOption["SecondaryTargetCandidates"] as JArray ?? new JArray()).Count == 0 || _responseSecondary != 0;
                if (!targetsReady || !secondaryReady || _responseCosts.Count != ((int?)_responseOption["CostCount"] ?? 0))
                {
                    ShowFeedback(YakouUiText.Get("ui_battle_select_target"));
                    return;
                }
            }
            var fields = new JObject();
            if (_responseType != "Redraw")
            {
                fields["CardId"] = _responseCard;
            }
            if (_responseType == "BeginSpellResponse")
            {
                fields["TargetId"] = _responseTarget;
                if (_responseSecondary != 0) fields["SecondaryTargetId"] = _responseSecondary;
            }
            if (_responseType == "Redraw")
            {
                fields["Cards"] = new JArray(_responseCosts);
            }
            if (_responseType == "RespondWithRaidShield" || _responseType == "RespondWithRaidTactic" ||
                _responseType == "RespondWithEffectProtection")
            {
                fields["TargetId"] = _responseTarget;
            }
            if (_responseType == "RespondWithRaidTactic")
            {
                fields["ReplacementBlocker"] = _responseReplacement;
            }
            if (_responseType == "RespondWithPiercing" ||
                _responseType == "RespondWithEffectProtection")
            {
                fields["CostId"] = _responseCosts.Count == 1 ? _responseCosts.First() : 0;
            }
            if (_responseType == "RespondWithRaidTactic" || _responseType == "RespondWithNegation" ||
                _responseType == "ActivateMainSpell" || _responseType == "BeginSpellResponse")
            {
                fields["Costs"] = new JArray(_responseCosts);
            }
            Send(_responseType, fields);
        }

        private void Send(string type, JObject fields)
        {
            fields["Type"] = type;
            try
            {
                if (type == "Summon" || type == "Manifest" || type == "ChooseEffect" ||
                    type == "BeginSpellResponse" || type.StartsWith("RespondWith", StringComparison.Ordinal))
                {
                    _closeInspectionAfter = _sequence;
                }
                _session.Command(fields);
                _actions.gameObject.SetActive(false);
            }
            catch (Exception error)
            {
                _closeInspectionAfter = -1;
                ShowFeedback(YakouUiText.Error(error.Message));
            }
        }

        private void Resync()
        {
            if (_session.Bound)
            {
                StopBattleMotion();
                _session.RequestSnapshot();
            }
        }
    }
}
