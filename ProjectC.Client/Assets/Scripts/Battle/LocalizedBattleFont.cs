using TMPro;
using UnityEngine;

namespace ProjectC.Client
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextMeshProUGUI))]
    public sealed class LocalizedBattleFont : MonoBehaviour
    {
        [SerializeField] private BattleFontPalette _palette;
        [SerializeField] private BattleFontRole _role = BattleFontRole.Hud;
        [SerializeField] private bool _keepAuthoredRole;
        [SerializeField] private bool _useAuthoredColor;
        [SerializeField, Range(0, .35f)] private float _faceDilation;
        [SerializeField] private float _authoredMaxSize;
        [SerializeField] private bool _useAuthoredWeight;
        [SerializeField] private Color _authoredColor = Color.white;
        [SerializeField] private bool _useKoreanGlyphFallback;
        [SerializeField, Range(0, 1)] private float _outlineWidth;
        private TMP_Text _label;
        private Material _outlineMaterial;
        private Material _outlineSource;
        private string _language;
        private static BattleFontPalette _defaultPalette;
        public BattleFontRole Role => _role;
        public bool UseKoreanGlyphFallback
        {
            get => _useKoreanGlyphFallback;
            set => _useKoreanGlyphFallback = value;
        }

        public static void SetRole(TMP_Text label, BattleFontRole role)
        {
            if (label == null)
            {
                return;
            }
            var view = label.GetComponent<LocalizedBattleFont>() ?? label.gameObject.AddComponent<LocalizedBattleFont>();
            view.Configure(view._keepAuthoredRole ? view._role : role, view._palette != null ? view._palette : DefaultPalette());
        }

        public void Configure(BattleFontRole role, BattleFontPalette palette)
        {
            _palette = palette;
            _role = role;
            _language = null;
            Apply(Application.isPlaying ? CardPresentation.Library.Localization.Language : "korean");
        }

        private static BattleFontPalette DefaultPalette()
        {
            if (_defaultPalette == null)
            {
                _defaultPalette = Resources.Load<BattleFontPalette>("UI/BattleFontPalette");
            }
            return _defaultPalette;
        }

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                Apply(CardPresentation.Library.Localization.Language);
            }
        }

        private void LateUpdate()
        {
            string language = CardPresentation.Library.Localization.Language;
            if (_language != EffectiveLanguage(language))
            {
                Apply(language);
            }
        }

        public void Apply(string language)
        {
            _palette = _palette != null ? _palette : DefaultPalette();
            if (_palette == null)
            {
                Debug.LogError("Battle UI requires Resources/UI/BattleFontPalette.", this);
                enabled = false;
                return;
            }
            _label = _label != null ? _label : GetComponent<TMP_Text>();
            string effectiveLanguage = EffectiveLanguage(language);
            var font = _palette.Resolve(_role, effectiveLanguage);
            if (font == null)
            {
                Debug.LogError("Battle font palette is missing font for " + _role + ".", this);
                enabled = false;
                return;
            }
            _label.font = font;
            _label.fontSharedMaterial = ResolveMaterial(font.material);
            if (_useAuthoredColor)
            {
                // Light parchment needs dark ink even when a caller reapplies its font role.
                _label.color = _authoredColor;
            }
            // The supplied files already contain their intended medium/semibold/bold weight.
            if (!_useAuthoredWeight)
            {
                _label.fontStyle &= ~FontStyles.Bold;
            }
            if (_authoredMaxSize > 0 && _label.enableAutoSizing)
            {
                float ratio = _role == BattleFontRole.Heading
                    ? effectiveLanguage == "japanese" ? .94f : effectiveLanguage == "english" ? .86f : 1.06f
                    : 1;
                _label.fontSizeMax = _authoredMaxSize * ratio;
            }
            _label.UpdateMeshPadding();
            _language = effectiveLanguage;
        }

        private Material ResolveMaterial(Material source)
        {
            if (_outlineWidth <= 0 && _faceDilation <= 0)
            {
                return source;
            }
            if (_outlineSource != source || _outlineMaterial == null)
            {
                if (_outlineMaterial != null)
                {
                    Destroy(_outlineMaterial);
                }
                _outlineSource = source;
                _outlineMaterial = new Material(source);
                _outlineMaterial.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(17, 16, 25, 255));
                _outlineMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, _outlineWidth);
                _outlineMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, _faceDilation);
                _outlineMaterial.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0);
                _outlineMaterial.EnableKeyword(ShaderUtilities.Keyword_Outline);
            }
            return _outlineMaterial;
        }

        private void OnDestroy()
        {
            if (_outlineMaterial != null)
            {
                Destroy(_outlineMaterial);
            }
        }

        private string EffectiveLanguage(string language)
        {
            if (!_useKoreanGlyphFallback || language != "japanese")
            {
                return language;
            }
            // Some catalog entries only have Korean copy; keep their glyphs readable in the inspector.
            string content = (_label != null ? _label : GetComponent<TMP_Text>()).text;
            foreach (char character in content)
            {
                if ((character >= '\uAC00' && character <= '\uD7A3')
                    || (character >= '\u3130' && character <= '\u318F'))
                {
                    return "korean";
                }
            }
            return language;
        }
    }
}
