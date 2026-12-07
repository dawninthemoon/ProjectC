using System;
using Game.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class YakouSlimTurnView : MonoBehaviour
    {
        internal const float Duration = 1.050f;
        [SerializeField] private Sprite _ownBand, _enemyBand;
        private RawImage _backdrop;
        private Image _band;
        private TMP_Text _title;
        private RenderTexture _screen;

        internal void Show(string key, bool own)
        {
            if (_band == null && (!this.Bind("SlimBackdrop", out _backdrop)
                || !this.Bind("SlimBand", out _band) || !_band.Bind("SlimTitle", out _title)))
            {
                throw new InvalidOperationException("Slim turn cut-in requires its backdrop, band and title.");
            }
            if (!Application.isBatchMode)
            {
                if (_screen == null || _screen.width != Screen.width || _screen.height != Screen.height)
                {
                    ReleaseCapture();
                    _screen = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                }
                ScreenCapture.CaptureScreenshotIntoRenderTexture(_screen);
                _backdrop.texture = _screen;
            }
            _band.sprite = own ? _ownBand : _enemyBand;
            string language = CardPresentation.Library.Localization.Language;
            _title.text = Title(key, language);
            _title.color = own ? new Color32(20, 18, 27, 255) : new Color32(255, 253, 248, 255);
            gameObject.SetActive(true);
            Sample(0);
        }

        private static string Title(string key, string language)
        {
            var (korean, japanese, english) = key switch
            {
                "your_turn" => (BattleText.Get("ui_battle_your_turn"), BattleText.Get("ui_battle_your_turn"), "YOUR TURN"),
                "enemy_turn" => (BattleText.Get("ui_battle_opponent_turn"), BattleText.Get("ui_battle_opponent_turn"), "ENEMY TURN"),
                "raid" => ("습격", "襲撃", "ASSAULT"),
                "defense" => ("방어", "防御", "DEFENSE"),
                "manifest" => ("현현", "顕現", "MANIFEST"),
                "response" => ("응전", "応戦", "RESPONSE"),
                "chain_resolution" => ("체인 해결", "チェーン解決", "CHAIN RESOLUTION"),
                _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown battle cut-in title."),
            };
            return language == "japanese" ? japanese : language == "english" ? english : korean;
        }

        internal void Sample(float elapsed)
        {
            float enter = 1 - Mathf.Pow(1 - Mathf.InverseLerp(.075f, .235f, elapsed), 3);
            float exit = Mathf.Pow(Mathf.InverseLerp(.865f, 1.005f, elapsed), 3);
            float fadeIn = 1 - Mathf.Pow(1 - Mathf.InverseLerp(0, .15f, elapsed), 3);
            float fadeOut = Mathf.Pow(Mathf.InverseLerp(.930f, Duration, elapsed), 3);
            _backdrop.color = new Color(1, 1, 1, fadeIn * (1 - fadeOut));
            _band.enabled = elapsed >= .075f && elapsed < 1.005f;
            _title.enabled = _band.enabled;
            _band.rectTransform.anchoredPosition = new Vector2((enter - 1 + exit) * 1920, 0);
        }

        internal void Hide()
        {
            gameObject.SetActive(false);
            ReleaseCapture();
        }

        private void ReleaseCapture()
        {
            if (_screen != null)
            {
                _backdrop.texture = null;
                _screen.Release();
                Destroy(_screen);
                _screen = null;
            }
        }

        private void OnDisable() => ReleaseCapture();
    }
}
