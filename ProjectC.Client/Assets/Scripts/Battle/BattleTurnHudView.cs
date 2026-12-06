using System;
using Game.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class BattleTurnHudView : MonoBehaviour
    {
        private Image _ring;
        private TMP_Text _status;
        private TMP_Text _turnCaption;
        [SerializeField] private bool _showCenterStatus;
        private TMP_Text _centerStatus, _centerTurn;
        private Shadow _statusGlow;
        private bool _bound;
        private int _turn = -1, _activePlayer = -1;
        private double _observedDuration;
        private const int SecondsPerMinute = 60;

        public static string FormatTimer(int seconds) => $"{seconds / SecondsPerMinute:00}:{seconds % SecondsPerMinute:00}";

        public float FillAmount => _ring.fillAmount;

        public void ResetTimer()
        {
            _turn = -1;
            _activePlayer = -1;
            _observedDuration = 0;
        }

        private void Awake()
        {
            Initialize();
        }

        private void Initialize()
        {
            if (_bound)
            {
                return;
            }
            if (!this.Bind("TimerTicksOnImage", out _ring) || !this.Bind("TurnOwnerText", out _status))
            {
                throw new InvalidOperationException("Turn HUD requires TimerTicksOnImage and TurnOwnerText.");
            }
            this.Bind("ReferenceTurnCaption", out _turnCaption);
            _statusGlow = _status.GetComponent<Shadow>();
            if (_showCenterStatus)
            {
                var presenter = GetComponentInParent<BattlePresenter>();
                if (presenter == null || !presenter.Bind("CenterTurnOwnerText", out _centerStatus)
                    || !presenter.Bind("CenterTurnNumberText", out _centerTurn))
                {
                    throw new InvalidOperationException("Centered turn presentation requires both live labels.");
                }
            }
            _bound = true;
        }

        public void Render(int turn, int activePlayer, bool running, double remaining,
            int ownPlayer = 0, bool started = true, bool finished = false, bool choosing = false,
            double duration = 0)
        {
            Initialize();
            remaining = Math.Max(0, remaining);
            if (_turn != turn || _activePlayer != activePlayer || !running)
            {
                _observedDuration = remaining;
                _turn = turn;
                _activePlayer = activePlayer;
            }
            // The protocol supplies a deadline, not a configured duration. Start from the first observed
            // remaining time after a turn change/reconnect and accept later server clock corrections.
            _observedDuration = Math.Max(_observedDuration, remaining);
            double full = duration > 0 ? duration : _observedDuration;
            _ring.fillAmount = running && full > 0 ? Mathf.Clamp01((float)(remaining / full)) : 0;
            _ring.color = duration <= 0 ? Color.white : activePlayer == ownPlayer
                ? new Color32(255, 224, 0, 255) : new Color32(237, 0, 152, 255);
            if (_turnCaption != null)
            {
                _turnCaption.text = "TURN";
            }

            bool ownTurn = activePlayer != 0 && activePlayer == ownPlayer;
            _status.text = BattleText.Get(finished ? "ui.turn.finished" : !started ? "ui.turn.waiting"
                : choosing ? "ui.turn.choose" : ownTurn ? "ui.turn.yours" : "ui.turn.theirs");
            if (_showCenterStatus)
            {
                _centerStatus.gameObject.SetActive(started && !finished);
                _centerTurn.gameObject.SetActive(started && !finished);
                _centerStatus.text = _status.text;
                _centerTurn.text = BattleText.Get("ui_battle_turn") + " " + turn;
            }
            _status.color = choosing ? new Color(1, .78f, .4f)
                : ownTurn ? new Color(1, .94f, .72f) : new Color(.65f, .79f, 1);
            if (_statusGlow != null)
            {
                _statusGlow.effectColor = ownTurn ? new Color(.05f, .8f, .65f, .8f) : new Color(.16f, .25f, .6f, .7f);
            }
        }
    }
}
